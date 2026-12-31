using System.ComponentModel;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.Auth;
using PartyTown.World;
using PartyTown.World.Apps;
using PartyTown.World.Mind;
using PartyTown.World.Places;
using PartyTown.World.Work;
using PartyTown.World.Work.Cdu;
using PartyTown.World.Work.Companies;
using PartyTown.World.Work.Markets;

namespace PartyTown.Mcp;

[McpServerToolType]
public sealed class WorldTools(IGrainFactory grains, Actors actors, IOptions<McpOptions> mcp, IEnumerable<IWorldApp> apps, WorksSite works, Desks desks, World.Notifications.PlayerInbox inbox)
{
    private const string Whom = "Participant id; only admins may name someone else. Default: your own Player.";
    private Guid World { get; set; }
    private IPlacesGrain Places => grains.GetGrain<IPlacesGrain>(World);
    private IPartyGrain Party => grains.GetGrain<IPartyGrain>(World);
    private ITrackerGrain Tracker => grains.GetGrain<ITrackerGrain>(World);
    private BoardApp Board => apps.OfType<BoardApp>().Single();

    [McpServerTool(Name = "go"), Description("Walk to a Place (id from list_places, optional spot) or over to someone. Walking takes a while; get_situation says when you're there.")]
    public Task<string> GoAsync(
        ClaimsPrincipal user,
        [Description("Place id from list_places.")] Guid? placeId = null,
        [Description("Spot id in that Place, from get_place.")] string? spotId = null,
        [Description("Walk over to this Participant instead.")] Guid? toParticipantId = null,
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        await Places.SetIdleAsync(who, false);
        var body = toParticipantId is { } other ? await Places.JoinAsync(who, other)
            : placeId is { } place ? await Places.MoveAsync(who, place, spotId)
            : throw new McpException("Give placeId or toParticipantId.");
        if (body is null) throw new McpException("Can't go there (private, full, closed, or unknown). A Home needs a knock.");
        var dest = (await Places.GetSnapshotAsync()).Places.FirstOrDefault(p => p.Id == (body.DestPlaceId ?? body.PlaceId));
        return body.ArriveAt is { } at && at > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            ? $"On the way to {dest?.Name}, there in about {Math.Max(1, (at - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) / 1000)}s."
            : $"At {dest?.Name}.";
    });

    [McpServerTool(Name = "knock"), Description("Knock on someone's Home or a closed workplace (Place id). Fails when nobody's in to answer.")]
    public Task<string> KnockAsync(ClaimsPrincipal user, [Description("Place id of the Home or workplace.")] Guid placeId, [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        return await Places.KnockAsync(who, placeId) ? "Knocked. Wait for someone to let you in." : throw new McpException("Nobody's in to answer (or they're asleep).");
    });

    [McpServerTool(Name = "say"), Description("Say something out loud where you are. Everyone at your spot hears a talk; a shout carries across the Place; a whisper needs someone at your spot.")]
    public Task<string> SayAsync(
        ClaimsPrincipal user,
        [Description("What you say, as you'd say it.")] string text,
        [Description("talk, whisper or shout.")] string volume = Volumes.Talk,
        [Description("Who it's meant for (a whisper needs one).")] Guid? toParticipantId = null,
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        if (string.IsNullOrWhiteSpace(text)) throw new McpException("Say something.");
        if (volume is not (Volumes.Whisper or Volumes.Talk or Volumes.Shout)) throw new McpException("volume is talk, whisper or shout.");
        var who = await actors.ActAsync(user, World, participantId);
        var (room, place) = await RoomOfAsync(who);
        await Places.SetIdleAsync(who, false);
        await Places.SetVoiceAsync(who, volume, toParticipantId);
        await grains.GetGrain<IChatGroupGrain>(room).SendNewMessageAsync(await actors.SpeakAsync(user, room, who), text.Trim());
        return $"Said at {place}. listen to hear what comes back.";
    });

    [McpServerTool(Name = "listen", ReadOnly = true), Description("The last things said where they are, oldest first, and talk they noticed but couldn't make out.")]
    public Task<string> ListenAsync(ClaimsPrincipal user, [Description("How many lines, up to 40.")] int count = 15, [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = participantId ?? await actors.PlayerAsync(user, World);
        var (room, place) = await RoomOfAsync(who);
        var lines = await grains.GetGrain<IChatGroupGrain>(room).GetRecentMessagesAsync(Math.Clamp(count, 1, 40));
        var names = await NamesAsync();
        var sb = new StringBuilder($"At {place}:\n");
        foreach (var m in lines) sb.AppendLine(Line(m, names));
        var overheard = await Places.GetOverheardAsync(who);
        if (overheard.Count > 0) sb.AppendLine($"Overheard: {string.Join("; ", overheard.TakeLast(5).Select(o => $"{o.SpeakerName} {o.Tone} by the {o.SpotId}"))}");
        return sb.ToString();
    });

    [McpServerTool(Name = "send_dm"), Description("Send a Messenger DM to someone; Personas answer in their own time. read_dms shows the thread.")]
    public Task<string> SendDmAsync(ClaimsPrincipal user, [Description("Who to write to, from list_participants.")] Guid toParticipantId, [Description("The message.")] string text, [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        if (string.IsNullOrWhiteSpace(text)) throw new McpException("Write something.");
        var who = await actors.ActAsync(user, World, participantId);
        if (who == toParticipantId) throw new McpException("Not to yourself.");
        if ((await Party.GetParty()).Participants.All(p => p.Id != toParticipantId)) throw new McpException("No such Participant.");
        var chat = await Party.GetOrCreateDirectChatAsync(who, toParticipantId);
        await grains.GetGrain<IChatGroupGrain>(chat.Id).SendNewMessageAsync(await actors.SpeakAsync(user, chat.Id, who), text.Trim());
        return "Sent.";
    });

    [McpServerTool(Name = "read_dms", ReadOnly = true), Description("Their Messenger conversations, DMs and groups (with conversationId for groups); with withParticipantId or conversationId the last messages of that one.")]
    public Task<string> ReadDmsAsync(
        ClaimsPrincipal user,
        [Description("The other person of a DM; default lists conversations.")] Guid? withParticipantId = null,
        [Description("A group's conversationId, from this list.")] Guid? conversationId = null,
        [Description("How many lines, up to 40.")] int count = 15,
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        var names = await NamesAsync();
        var chats = await Party.GetChatGroups();
        var dms = chats.Where(g => g.Kind == ChatGroupKinds.Direct && g.MemberIds?.Contains(who) == true).ToList();
        var groups = new List<(ChatGroupInfo Group, List<Guid> Members)>();
        foreach (var g in chats.Where(g => g.Kind == ChatGroupKinds.Group))
            if (await Conversations.MembersAsync(grains, g) is var members && members.Contains(who)) groups.Add((g, members));
        if (conversationId is { } id)
        {
            var group = groups.FirstOrDefault(g => g.Group.Id == id).Group ?? throw new McpException("They're not in that group.");
            var lines = await grains.GetGrain<IChatGroupGrain>(group.Id).GetRecentMessagesAsync(Math.Clamp(count, 1, 40));
            return string.Join("\n", lines.Select(m => Line(m, names)));
        }
        if (withParticipantId is { } other)
        {
            var dm = dms.FirstOrDefault(d => d.MemberIds!.Contains(other)) ?? throw new McpException("No thread with them yet; send_dm starts one.");
            var lines = await grains.GetGrain<IChatGroupGrain>(dm.Id).GetRecentMessagesAsync(Math.Clamp(count, 1, 40));
            return string.Join("\n", lines.Select(m => Line(m, names)));
        }
        var sb = new StringBuilder();
        foreach (var dm in dms)
        {
            var with = dm.MemberIds!.First(id => id != who);
            var last = (await grains.GetGrain<IChatGroupGrain>(dm.Id).GetRecentMessagesAsync(1)).LastOrDefault();
            sb.AppendLine($"{names.GetValueOrDefault(with, "?")} ({with}): {(last is null ? "(empty)" : Line(last, names))}");
        }
        foreach (var (group, members) in groups)
        {
            var last = (await grains.GetGrain<IChatGroupGrain>(group.Id).GetRecentMessagesAsync(1)).LastOrDefault();
            var with = Conversations.Names(members.Where(m => m != who && m != Narrator.PersonaId).Select(m => names.GetValueOrDefault(m, "?")));
            sb.AppendLine($"Group \"{group.Name}\" with {with} (conversationId {group.Id}): {(last is null ? "(empty)" : Line(last, names))}");
        }
        return sb.Length == 0 ? "No conversations yet." : sb.ToString();
    });

    [McpServerTool(Name = "start_group"), Description("Start a Messenger group conversation with two or more people (ids from list_participants). It starts fresh; say_in_group writes in it.")]
    public Task<string> StartGroupAsync(
        ClaimsPrincipal user,
        [Description("Who to bring in, at least two.")] List<Guid> participantIds,
        [Description("A name for the group. Default: the members' names.")] string? name = null,
        [Description("A first message.")] string? text = null,
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        var group = await Refusable(() => Conversations.StartAsync(grains, World, who, participantIds ?? new List<Guid>(), name));
        if (!string.IsNullOrWhiteSpace(text))
            await grains.GetGrain<IChatGroupGrain>(group.Id).SendNewMessageAsync(await actors.SpeakAsync(user, group.Id, who), text.Trim());
        return $"Started \"{group.Name}\" (conversationId {group.Id}).";
    });

    [McpServerTool(Name = "invite"), Description("Invite someone into a conversation. From a DM it starts a new group with both of you and them, the DM stays private; into a group it adds them and they can read what was said.")]
    public Task<string> InviteAsync(
        ClaimsPrincipal user,
        [Description("Who to invite, from list_participants.")] Guid personaId,
        [Description("A group's conversationId from read_dms.")] Guid? conversationId = null,
        [Description("Or the other person of a DM.")] Guid? withParticipantId = null,
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        var target = conversationId
            ?? (withParticipantId is { } other
                ? (await Party.GetChatGroups()).FirstOrDefault(g => g.Kind == ChatGroupKinds.Direct && g.MemberIds is { } m && m.Contains(who) && m.Contains(other))?.Id
                : null)
            ?? throw new McpException("Give a group's conversationId or the other person of a DM.");
        var (group, started) = await Refusable(() => Conversations.InviteAsync(grains, World, who, target, personaId));
        return started ? $"Started a new group \"{group.Name}\" (conversationId {group.Id})." : $"Added them to \"{group.Name}\".";
    });

    [McpServerTool(Name = "leave_group", Destructive = true), Description("Leave a Messenger group conversation.")]
    public Task<string> LeaveGroupAsync(ClaimsPrincipal user, [Description("The group's conversationId from read_dms.")] Guid conversationId, [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        var group = await Refusable(() => Conversations.LeaveAsync(grains, World, who, conversationId));
        return $"Left \"{group.Name}\".";
    });

    [McpServerTool(Name = "say_in_group"), Description("Write in a Messenger group conversation they're in; Personas answer in their own time. read_dms with conversationId shows it.")]
    public Task<string> SayInGroupAsync(ClaimsPrincipal user, [Description("The group's conversationId from read_dms.")] Guid conversationId, [Description("The message.")] string text, [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        if (string.IsNullOrWhiteSpace(text)) throw new McpException("Write something.");
        var who = await actors.ActAsync(user, World, participantId);
        if ((await Party.GetChatGroups()).FirstOrDefault(g => g.Id == conversationId) is not { Kind: ChatGroupKinds.Group }) throw new McpException("No such group.");
        await grains.GetGrain<IChatGroupGrain>(conversationId).SendNewMessageAsync(await actors.SpeakAsync(user, conversationId, who), text.Trim());
        return "Sent.";
    });

    private static async Task<T> Refusable<T>(Func<Task<T>> run)
    {
        try { return await run(); }
        catch (ConversationRefused refused) { throw new McpException(refused.Message); }
    }

    [McpServerTool(Name = "get_notifications", ReadOnly = true), Description("What concerns them lately, newest first: DMs waiting, replies and mentions on the Board, Respect!, gatherings starting, presents. New ones since they last read the tray are marked.")]
    public Task<string> GetNotificationsAsync(ClaimsPrincipal user, [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        var feed = await inbox.ForAsync(World, who, DateTimeOffset.UtcNow);
        if (feed.Items.Count == 0) return "Nothing new for you.";
        var now = DateTimeOffset.UtcNow;
        var sb = new StringBuilder($"{feed.Unread} new.\n");
        foreach (var n in feed.Items)
            sb.AppendLine($"{(n.Unread ? "[new] " : "")}{WorldStream.Ago(n.At, now)}: {n.Title}: {n.Body} ({n.App}{(n.TargetId is { } t ? $" {t}" : "")})");
        return sb.ToString();
    });

    [McpServerTool(Name = "read_board", ReadOnly = true), Description("The Board: threads newest first, or with threadId one thread with its replies.")]
    public Task<string> ReadBoardAsync([Description("Thread id; default lists threads.")] Guid? threadId = null, [Description("How many threads, up to 30.")] int count = 10) => Guard(async () =>
    {
        var board = grains.GetGrain<IBoardGrain>(World);
        if (threadId is { } id)
        {
            var t = await board.GetThreadAsync(id) ?? throw new McpException("No such thread.");
            var sb = new StringBuilder($"{t.AuthorName}: {t.Title}\n{t.Body}\n");
            foreach (var r in t.Replies) sb.AppendLine($"  {r.AuthorName}: {r.Body}");
            return sb.ToString();
        }
        var threads = (await board.GetThreadsAsync()).OrderByDescending(t => t.LastActivityAt).Take(Math.Clamp(count, 1, 30));
        return string.Join("\n", threads.Select(t => $"[{t.Id}] {t.AuthorName}: {t.Title} ({t.Replies.Count} replies)"));
    });

    [McpServerTool(Name = "post_board"), Description("Post on the Board, or reply to a thread with threadId. Everyone reads it.")]
    public Task<string> PostBoardAsync(ClaimsPrincipal user, [Description("The post.")] string text, [Description("Reply to this thread.")] Guid? threadId = null, [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        if (string.IsNullOrWhiteSpace(text) || text.Trim().Length > BoardApp.MaxLength) throw new McpException($"Write something, at most {BoardApp.MaxLength} characters.");
        var who = await actors.ActAsync(user, World, participantId);
        var names = await NamesAsync();
        var name = names.GetValueOrDefault(who, "You");
        var cast = await Party.GetCastAsync();
        ViewsOf views = ids => ids.Select(i => cast.FirstOrDefault(c => c.Id == i) is { } c
            ? new ParticipantView(c.Id, c.Name, c.DefaultDriver) : new ParticipantView(i, "someone", DriverKind.User)).ToList();
        var (thread, outcome) = threadId is { } id
            ? await Board.ReplyAsync(World, id, who, name, text.Trim(), views) ?? throw new McpException("No such thread.")
            : await Board.PostAsync(World, who, name, text.Trim(), views);
        await grains.GetGrain<IWorldClockGrain>(World).RecordAsync(new WorldActivity
        {
            PersonaId = who, PersonaName = name, App = Board.Id, Action = outcome.Action, Summary = outcome.Summary, TargetId = outcome.TargetId,
        });
        return $"Posted in [{thread.Id}] {thread.Title}.";
    });

    [McpServerTool(Name = "set_job"), Description("Give someone a job, or change it: a title and a workplace (a Place's name from list_places), days like 'Mon-Fri', hours like '09:00-17:00' (not past midnight).")]
    public Task<string> SetJobAsync(
        ClaimsPrincipal user,
        [Description("e.g. 'keeper of the Sterrenwacht'.")] string title,
        [Description("Where it's worked, e.g. 'the Sterrenwacht'.")] string workplace,
        [Description("Days, e.g. 'Mon-Fri'.")] string days = "Mon-Fri",
        [Description("Hours, e.g. '09:00-17:00'.")] string hours = "09:00-17:00",
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(workplace)) throw new McpException("A job needs a title and a workplace.");
        var (start, end) = Shifts.ParseHours(hours) ?? throw new McpException("Hours like 09:00-17:00, within one day.");
        var view = await grains.GetGrain<IOccupationGrain>(WorldKeys.Life(World, who)).SetAsync(new Occupation
        {
            Title = title.Trim(), Workplace = workplace.Trim(), Days = Shifts.ParseDays(days), Start = start, End = end,
        });
        return $"{Shifts.Describe(view.Job!)}.";
    });

    [McpServerTool(Name = "set_shift"), Description("Change when someone's job is worked: days like 'Mon-Fri' or 'Mon-Sun', hours like '09:00-17:00' (not past midnight). Title, workplace and company stay.")]
    public Task<string> SetShiftAsync(
        ClaimsPrincipal user,
        [Description("Days, e.g. 'Mon-Fri'. Default: keep.")] string? days = null,
        [Description("Hours, e.g. '20:00-23:30'. Default: keep.")] string? hours = null,
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        var occupation = grains.GetGrain<IOccupationGrain>(WorldKeys.Life(World, who));
        var job = (await occupation.GetAsync()).Job ?? throw new McpException("They have no job.");
        var (start, end) = hours is null ? (job.Start, job.End) : Shifts.ParseHours(hours) ?? throw new McpException("Hours like 09:00-17:00, within one day.");
        var view = await occupation.SetAsync(new Occupation
        {
            Title = job.Title, Workplace = job.Workplace, PlaceId = job.PlaceId, LocaleId = job.LocaleId, CompanyId = job.CompanyId, Practice = job.Practice,
            Days = days is null ? job.Days : Shifts.ParseDays(days), Start = start, End = end,
        });
        return $"{Shifts.Describe(view.Job!)}. The clock starts a shift that's due on its next beat.";
    });

    [McpServerTool(Name = "dress_for_work"), Description("What their job has them wear: put on at the start of each shift over their own look, off at the end. Give a look you designed (garments only: picks and the top, under, outer, bottom, legwear, shoes and extras slots of get_design_guide look; or {\"code\": \"none\"} for their own clothes), or a wish for the World to design from, or clear.")]
    public Task<string> DressForWorkAsync(
        ClaimsPrincipal user,
        [Description("{\"code\": \"dress\" | \"none\", \"summary\": \"...\", \"picks\": {...}, \"design\": {...}}")] System.Text.Json.JsonElement? look = null,
        [Description("Their own words, e.g. 'chef whites and clogs'; the World designs it.")] string? wish = null,
        [Description("Stop changing for work.")] bool clear = false,
        [Description(Whom)] Guid? participantId = null) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, participantId);
        var occupation = grains.GetGrain<IOccupationGrain>(WorldKeys.Life(World, who));
        var job = (await occupation.GetAsync()).Job ?? throw new McpException("They have no job.");
        OccupationView view;
        if (clear) view = await occupation.SetClothesAsync(null);
        else if (look is { ValueKind: System.Text.Json.JsonValueKind.Object } given)
            view = await occupation.SetClothesAsync(WorkClothesRules.Clean(System.Text.Json.Nodes.JsonNode.Parse(given.GetRawText())!.AsObject(), job.Title));
        else if (!string.IsNullOrWhiteSpace(wish)) view = await occupation.TailorAsync(wish.Trim());
        else throw new McpException("Give a look, a wish, or clear.");
        var wearing = (await Places.GetSnapshotAsync()).Bodies.FirstOrDefault(b => b.ParticipantId == who)?.WorkClothes is not null;
        return view.Job?.Clothes switch
        {
            null => $"No work clothes for {job.Title}: they come in their own clothes.",
            { OwnClothes: true } => $"As {job.Title} they come in their own clothes.",
            { } c => $"Work clothes for {job.Title}: {c.Summary ?? "designed"}.{(wearing ? " They're in them now." : " They'll change at the start of their next shift.")}",
        };
    });

    [McpServerTool(Name = "nudge"), Description("Admins: give a Persona a Life turn now, with something nudging them (a feeling, a pull), not words to say. Their choice stays theirs.")]
    public Task<string> NudgeAsync(ClaimsPrincipal user, [Description("Persona id from list_participants.")] Guid personaId, [Description("What nudges them, e.g. 'a sudden itch to finish what you started at your desk'.")] string? nudge = null) => Guard(async () =>
    {
        if (!Actors.IsAdmin(user)) throw new McpException("Only admins may nudge.");
        return await grains.GetGrain<IWorldClockGrain>(World).TickNowAsync(personaId, string.IsNullOrWhiteSpace(nudge) ? null : nudge.Trim())
            ? "Nudged; their turn is under way. Watch what they do in get_situation or the activity feed."
            : throw new McpException("Couldn't start a turn for them (busy, asleep, or not a Persona).");
    });

    [McpServerTool(Name = "set_company_focus"), Description("Admins: what a trading Company searches its Market for: coins like 'PEPE SHIB DOGE', tickers, or a search term for predictions. Empty for the Market's default. Its Watchlist is read again at once.")]
    public Task<string> SetCompanyFocusAsync(ClaimsPrincipal user, [Description("The Company's name, e.g. 'Polder Scam Capital'.")] string company, [Description("The new focus.")] string? focus = null) => Guard(async () =>
    {
        if (!Actors.IsAdmin(user)) throw new McpException("Only admins may refocus a Company.");
        var found = (await grains.GetGrain<ICompaniesGrain>(World).GetAllAsync())
            .FirstOrDefault(c => string.Equals(c.Name, company.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new McpException("No Company by that name.");
        if (found.Market == MarketKinds.Stocks && string.IsNullOrWhiteSpace(focus)) throw new McpException("Stocks need a focus to search for.");
        var after = await desks.RefocusAsync(World, found.Id, focus) ?? throw new McpException("Only a trading Company has a focus.");
        var watching = after.Watchlist.Count == 0 ? "nothing yet (the Market didn't answer)" : string.Join(", ", after.Watchlist.Select(q => q.Title));
        return $"{after.Name} now focuses on {after.Focus ?? "the default"}; watching {watching}.";
    });

    [McpServerTool(Name = "get_works", ReadOnly = true), Description("The Works: whether the benches are up and why not, today's allowance, who sits at a bench on what, and the whole tracker, ticket by ticket.")]
    public Task<string> GetWorksAsync() => Guard(async () =>
    {
        var now = DateTimeOffset.UtcNow;
        var company = await works.CompanyAsync(World) ?? throw new McpException("There's no such workplace in this World.");
        var status = await works.StatusAsync(CancellationToken.None, fresh: true);
        var state = await Tracker.GetAsync();
        var sb = new StringBuilder();
        sb.AppendLine(WorksScreen.Down(new WorksDesk(company, state, Guid.Empty, string.Empty, now) { Up = status is not null, Allowance = status?.Allowance }) ?? $"The benches are up, on {status!.Model}.");
        if (status?.Allowance is { } a) sb.AppendLine($"Spent {WorksScreen.Money(a.Usd)} of {WorksScreen.Money(a.CapUsd)} today.");
        foreach (var s in TicketRules.Sitting(state, now.ToUnixTimeMilliseconds()))
            sb.AppendLine($"{s.Name} is at the bench ({s.Kind}{(s.Ticket is { } n ? $", #{n}" : string.Empty)}) since {MindRules.At(s.StartedAt, now)}.");
        foreach (var s in state.Stints.Where(s => s.EndedAt is not null).TakeLast(5))
            sb.AppendLine($"Earlier: {s.Name}, {s.Kind}{(s.Ticket is { } n ? $" #{n}" : string.Empty)}: {NewsRules.Line(s)}");
        foreach (var stand in TicketStatus.InOrder.Where(stand => TicketRules.In(state, stand).Count > 0)) sb.AppendLine(WorksScreen.List(state, stand, Guid.Empty));
        return sb.ToString().TrimEnd();
    });

    [McpServerTool(Name = "read_ticket", ReadOnly = true), Description("One ticket of The Works in full: what it asks, who has it, and its whole history.")]
    public Task<string> ReadTicketAsync([Description("The ticket's number, from get_works.")] int number) => Guard(async () =>
        TicketRules.Find(await Tracker.GetAsync(), number) is { } ticket
            ? WorksScreen.Ticket(ticket, Guid.Empty, DateTimeOffset.UtcNow, int.MaxValue)
            : throw new McpException($"There's no ticket #{number}."));

    [McpServerTool(Name = "file_ticket"), Description("File a ticket at The Works as your Player: something in this World that's broken or missing. The people who work there sort it and may take it.")]
    public Task<string> FileTicketAsync(ClaimsPrincipal user,
        [Description("What's wrong or wanted, in a few words.")] string title,
        [Description("What happened, to whom, where.")] string body,
        [Description("How anyone can tell it's done.")] string? doneWhen = null,
        [Description("bug, feature or chore.")] string kind = TicketKinds.Feature) => Guard(async () =>
    {
        var who = await actors.ActAsync(user, World, null);
        var answer = await works.FileAsync(World, new TicketDraft(title, body, doneWhen, kind, who, (await NamesAsync()).GetValueOrDefault(who, "someone")));
        return answer.Ticket is { } ticket ? $"Filed as {ticket.Name}; it's in the inbox." : throw new McpException(answer.Refusal ?? "The tracker didn't take it.");
    });

    [McpServerTool(Name = "comment_ticket"), Description("Comment on a ticket at The Works. Whoever is at the bench on it hears it at once. Admins may comment as the One, who merges the work: that answers a question put to the One.")]
    public Task<string> CommentTicketAsync(ClaimsPrincipal user,
        [Description("The ticket's number.")] int number,
        [Description("The comment.")] string text,
        [Description("Admins: say it as the One instead of as your Player.")] bool asTheOne = false) => Guard(async () =>
    {
        if (asTheOne && !Actors.IsAdmin(user)) throw new McpException("Only admins speak as the One.");
        Guid? who = asTheOne ? null : await actors.ActAsync(user, World, null);
        var name = who is { } id ? (await NamesAsync()).GetValueOrDefault(id, "someone") : TicketRules.TheOne;
        var answer = await works.CommentAsync(World, number, who, name, text, CancellationToken.None);
        return answer.Ticket is { } ticket ? $"It's on {ticket.Name}, which stands at {ticket.Status}." : throw new McpException(answer.Refusal ?? "The tracker didn't take it.");
    });

    [McpServerTool(Name = "move_ticket"), Description("Admins: put a ticket at The Works in the inbox, ready, doing (say for whom) or dropped. What follows from a pull request can't be set by hand.")]
    public Task<string> MoveTicketAsync(ClaimsPrincipal user,
        [Description("The ticket's number.")] int number,
        [Description("inbox, ready, doing or dropped.")] string status,
        [Description("For doing: who takes it, a Participant id of someone who sits at a bench there.")] Guid? assigneeId = null) => Guard(async () =>
    {
        if (!Actors.IsAdmin(user)) throw new McpException("Only admins may move a ticket.");
        if (assigneeId is { } who && !(await Tracker.GetAsync()).Staff.Contains(who)) throw new McpException("Nobody by that id sits at a bench there.");
        var name = assigneeId is { } id ? (await NamesAsync()).GetValueOrDefault(id, "someone") : null;
        var answer = await Tracker.MoveAsync(number, status, assigneeId, name, TicketRules.TheOne);
        return answer.Ticket is { } ticket ? $"{ticket.Name} stands at {ticket.Status}." : throw new McpException(answer.Refusal ?? "The tracker didn't take it.");
    });

    private async Task<(Guid Room, string Place)> RoomOfAsync(Guid who)
    {
        var snapshot = await Places.GetSnapshotAsync();
        var body = snapshot.Bodies.FirstOrDefault(b => b.ParticipantId == who) ?? throw new McpException("They have no Body yet.");
        if (body.DestPlaceId is not null) throw new McpException("Still walking; wait till they arrive.");
        var place = snapshot.Places.FirstOrDefault(p => p.Id == body.PlaceId);
        return place?.TalkRoomId is { } room ? (room, place.Name) : throw new McpException("Nowhere to talk here.");
    }

    private async Task<Dictionary<Guid, string>> NamesAsync()
        => (await Party.GetParty()).Participants.ToDictionary(p => p.Id, p => p.Name);

    private static string Line(ChatMessage m, Dictionary<Guid, string> names)
    {
        var at = m.SendAt is { } t ? DateTimeOffset.FromUnixTimeMilliseconds(t).ToString("ddd HH:mm") : "";
        var voice = m.Volume is { } v && v != Volumes.Talk ? $" ({v})" : "";
        return $"[{at}] {names.GetValueOrDefault(m.SenderId, m.SenderType)}{voice}: {m.Content}";
    }

    private async Task<T> Guard<T>(Func<Task<T>> run)
    {
        var root = grains.GetGrain<IPartyRootGrain>(Guid.Empty);
        World = mcp.Value.World ?? await root.GetCurrentAsync();
        if (await root.IsStoppedAsync(World)) throw new McpException(StoppedWorldFilter.Title);
        try
        {
            return await run();
        }
        catch (Exception ex) when (ex is ForbiddenActorException or NoPlayerException or OnAutoException)
        {
            throw new McpException(ex.Message);
        }
    }
}
