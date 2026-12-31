using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.World.Apps;
using PartyTown.World.Mind;
using PartyTown.World.Places;
using PartyTown.World.Self;
using PartyTown.World.Work.Companies;

namespace PartyTown.World.Work.Cdu;

public sealed record BenchArgs(
    int? Number, string? Status, string? Text, string? Title, string? Body, [property: JsonPropertyName("done_when")] string? DoneWhen, string? Kind,
    string? Decision, string? Reason, string? Needs, int? Ticket);

public sealed record BenchAnswer(string Text, bool Refused = false)
{
    public static BenchAnswer Of(TicketAnswer answer, Func<Ticket, string> said)
        => answer.Ticket is { } ticket ? new BenchAnswer(said(ticket)) : new BenchAnswer(answer.Refusal ?? "The tracker didn't take it.", true);
}

public sealed class WorksSite(
    IGrainFactory grains, ICdu cdu, Desks desks, WorldMemory memory, IMemoryRepository stances, Minds minds, IConfiguration config, ILogger<WorksSite> logger,
    TimeProvider? time = null)
{
    private const int HealthWindow = 300;
    private const int ChannelShown = 8;
    private const int ChannelRead = 20;
    private static readonly TimeSpan StatusFresh = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan KeepEvery = TimeSpan.FromMinutes(1);
    private const int ChannelMax = 1200;
    private static readonly TimeSpan QuietWait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(3);

    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _kept = new();
    private readonly ConcurrentDictionary<Guid, long> _lines = new();
    private readonly ConcurrentDictionary<(Guid World, Guid Stint), long> _relayed = new();
    private readonly string? _running = config["KAMAL_VERSION"]?.Split('_')[0];
    private CduStatus? _status;
    private DateTimeOffset _statusAt;

    public bool Enabled => cdu.Enabled;

    private DateTimeOffset Now => (time ?? TimeProvider.System).GetUtcNow();

    private ITrackerGrain Tracker(Guid partyId) => grains.GetGrain<ITrackerGrain>(partyId);

    public async Task<Company?> CompanyAsync(Guid partyId)
        => (await grains.GetGrain<ICompaniesGrain>(partyId).GetAllAsync()).FirstOrDefault(c => CompanyKinds.IsCdu(c.Kind));

    public async Task<Company?> FoundAsync(Guid partyId, string name, string mandate)
    {
        var workplace = await desks.OfficeAsync(partyId, name);
        return await grains.GetGrain<ICompaniesGrain>(partyId).FoundAsync(new Company
        {
            Id = Guid.NewGuid(), Name = name, Mandate = mandate, Kind = CompanyKinds.Cdu, Market = string.Empty,
            Workplace = workplace, FoundedAt = Now.ToUnixTimeMilliseconds(),
        });
    }

    public async Task<CduStatus?> StatusAsync(CancellationToken ct, bool fresh = false)
    {
        if (!cdu.Enabled) return null;
        if (!fresh && _status is not null && DateTimeOffset.UtcNow - _statusAt < StatusFresh) return _status;
        try
        {
            _status = await cdu.StatusAsync(ct);
            _statusAt = DateTimeOffset.UtcNow;
            return _status;
        }
        catch (CduException ex)
        {
            logger.LogDebug(ex, "The benches aren't answering");
            _status = null;
            return null;
        }
    }

    public async Task<WorksDesk> DeskAsync(Guid partyId, Company company, CastMember self, DateTimeOffset now, CancellationToken ct, bool fresh = false)
    {
        var state = await Tracker(partyId).GetAsync();
        var status = await StatusAsync(ct, fresh);
        var view = await grains.GetGrain<IOccupationGrain>(WorldKeys.Life(partyId, self.Id)).GetAsync();
        var desk = new WorksDesk(company, state, self.Id, self.Name, now)
        {
            Up = status is not null, Allowance = status?.Allowance,
            Colleagues = await ColleaguesAsync(partyId, company.Id, self.Id),
            Signals = WorksScreen.Signals(await grains.GetGrain<IWorldClockGrain>(partyId).GetActivitiesAsync(HealthWindow, null), now),
            AtWork = view is { OnShift: true, Job: { } job } && (job.PlaceId ?? job.LocaleId) is { } where && await grains.GetGrain<IPlacesGrain>(partyId).GetPlaceOfAsync(self.Id) == where,
            MinutesLeft = view.Job is { } shift ? shift.End - Shifts.Minute(now.ToLocalTime()) : 0,
        };
        return state.ChannelId is { } channel ? await WithChannelAsync(partyId, desk, channel) : desk;
    }

    private async Task<WorksDesk> WithChannelAsync(Guid partyId, WorksDesk desk, Guid channel)
    {
        var names = await NamesAsync(partyId);
        var recent = await grains.GetGrain<IChatGroupGrain>(channel).GetRecentMessagesAsync(ChannelRead);
        var since = recent.AsEnumerable().Reverse().TakeWhile(m => m.SenderId != desk.Self).Where(m => m.SenderId != Narrator.PersonaId).ToList();
        var first = desk.SelfName.Split(' ')[0];
        return desk with
        {
            Channel = recent.TakeLast(ChannelShown).Select(m => ChannelLine(m, desk.Self, names, desk.Now)).ToList(),
            Unread = since.Count > 0,
            HeardAt = recent.LastOrDefault(m => m.SenderId != desk.Self && m.SenderId != Narrator.PersonaId)?.SendAt ?? 0,
            Named = since.Any(m => m.Content?.Contains(first, StringComparison.OrdinalIgnoreCase) == true),
            Settled = since.Count > 0 && (await grains.GetGrain<IConversationThermostatGrain>(channel).GetReadAsync()).Stale,
        };
    }

    private static string ChannelLine(ChatMessage m, Guid self, IReadOnlyDictionary<Guid, string> names, DateTimeOffset now)
        => m.SenderId == Narrator.PersonaId ? $"{MindRules.At(m.SendAt ?? 0, now)} {WorldStream.Clip(m.Content, 300)}"
            : $"{MindRules.At(m.SendAt ?? 0, now)} {(m.SenderId == self ? "you" : names.GetValueOrDefault(m.SenderId, "someone"))}: {WorldStream.Clip(m.Content, 300)}";

    public async Task<List<(string Name, bool OnShift)>> ColleaguesAsync(Guid partyId, Guid companyId, Guid self)
    {
        var others = new List<(string, bool)>();
        foreach (var person in (await desks.StaffAsync(partyId, companyId)).Where(p => p.Id != self))
            others.Add((person.Name, (await grains.GetGrain<IOccupationGrain>(WorldKeys.Life(partyId, person.Id)).GetAsync()).OnShift));
        return others;
    }

    public async Task<string> ChannelFactsAsync(Guid partyId, Guid roomId, Guid self, string name, DateTimeOffset now, CancellationToken ct)
    {
        if (!Enabled || await CompanyAsync(partyId) is not { } company) return string.Empty;
        var state = await Tracker(partyId).GetAsync();
        if (state.ChannelId != roomId) return string.Empty;
        var status = await StatusAsync(ct);
        return WorksScreen.InTheChannel(new WorksDesk(company, state, self, name, now) { Up = status is not null, Allowance = status?.Allowance });
    }

    public async Task<string> DayFactsAsync(Guid partyId, Company company, Guid self) => WorksScreen.DayFacts(company, await Tracker(partyId).GetAsync(), self, Now.ToUnixTimeMilliseconds());

    public async Task<ActOutcome> SitAsync(Guid partyId, WorksDesk desk, CastMember self, string kind, int? number, string intent, CancellationToken ct)
    {
        var (company, tracker) = (desk.Company, Tracker(partyId));
        var stint = new Stint
        {
            Id = Guid.NewGuid(), Who = self.Id, Name = self.Name, Kind = kind, Ticket = number, StartedAt = Now.ToUnixTimeMilliseconds(), Minutes = Bench.Minutes(desk.MinutesLeft),
        };
        var taken = await tracker.SitAsync(stint);
        if (taken.Refusal is { } refusal) return new ActOutcome("hold", $"went to sit down at the bench at {company.Name} and didn't: {refusal}", company.Id);

        var doing = kind switch
        {
            StintKinds.Build => $"work on {taken.Ticket!.Name}",
            StintKinds.Review => $"review {taken.Ticket!.Assignee}'s work on {taken.Ticket.Name}",
            StintKinds.Look => "look something up for the others",
            _ => "sort out what came in",
        };
        CduOrder order;
        try { order = await OrderAsync(partyId, desk, self, stint, taken.Ticket, intent); }
        catch (Exception)
        {
            await tracker.RefusedAsync(stint.Id);
            throw;
        }
        try
        {
            await cdu.SitAsync(order, ct);
        }
        catch (CduException ex) when (ex.Refused)
        {
            logger.LogInformation("The bench refused {Who} for {Kind} {Ticket}: {Why}", self.Name, kind, number, ex.Message);
            await tracker.RefusedAsync(stint.Id);
            _status = null;
            return new ActOutcome("hold", $"sat down at the bench at {company.Name} to {doing}, and it wouldn't start: {WorldStream.Clip(ex.Message, 160)}", company.Id);
        }
        catch (CduException ex)
        {
            logger.LogWarning("Whether stint {Stint} of {Who} began is unknown: {Why}", stint.Id, self.Name, ex.Message);
            return new ActOutcome("sit", $"sat down at the bench at {company.Name} to {doing}; it hasn't answered yet", company.Id);
        }
        await grains.GetGrain<IPlacesGrain>(partyId).SetActivityAsync(self.Id, "working at the bench", TimeSpan.FromMinutes(stint.Minutes));
        return new ActOutcome("sit", $"sat down at the bench at {company.Name} to {doing}", company.Id);
    }

    private async Task<CduOrder> OrderAsync(Guid partyId, WorksDesk desk, CastMember self, Stint stint, Ticket? ticket, string intent)
    {
        var reviewers = (await desks.StaffAsync(partyId, desk.Company.Id)).Where(p => p.Id != self.Id && p.Driver == DriverKind.LLM).Select(p => p.Name).ToList();
        return new CduOrder(
            stint.Id.ToString(), partyId.ToString(), stint.Kind, new CduEngineer(self.Id.ToString(), self.Name), WorldLlm.Identity(self),
            ticket is { } t ? new CduTicket(t.Number, t.Title, t.Issue, t.Branch, t.Pr) : null,
            WorksScreen.Brief(desk with { State = await Tracker(partyId).GetAsync() }, stint.Kind, ticket, intent, stint.Minutes),
            reviewers, stint.Minutes, Bench.Budget(stint.Kind, desk.Allowance));
    }

    public Task StopAsync(Guid stint, CancellationToken ct) => cdu.StopAsync(stint, ct);

    public async Task<TicketAnswer> FileAsync(Guid partyId, TicketDraft draft)
    {
        var answer = await Tracker(partyId).FileAsync(draft);
        if (answer.Ticket is not { } ticket || await CompanyAsync(partyId) is not { } company) return answer;
        var state = await Tracker(partyId).GetAsync();
        if (draft.ReporterId is not { } by || !state.Staff.Contains(by))
            await TellAsync(partyId, company, new Told("filed", ticket.Number) { Channel = $"{ticket.Reporter} filed {ticket.Name}. Nobody has looked at it yet." });
        return answer;
    }

    public async Task<TicketAnswer> CommentAsync(Guid partyId, int number, Guid? byId, string by, string text, CancellationToken ct)
    {
        var tracker = Tracker(partyId);
        var answer = await tracker.CommentAsync(number, byId, by, text);
        if (answer.Ticket is not { } ticket) return answer;
        foreach (var stint in (await tracker.SittingAsync()).Where(s => s.Ticket == number && s.Who != byId))
            await SteerAsync(stint, by, $"(a comment on ticket #{number}) {text.Trim()}", ct);
        if (ticket.AssigneeId is { } assignee && assignee != byId) await grains.GetGrain<IWorldClockGrain>(partyId).NotifyAsync(new List<Guid> { assignee });
        return answer;
    }

    public async Task<bool> WatchAsync(Guid partyId, CancellationToken ct)
    {
        if (await CompanyAsync(partyId) is not { } company) return false;
        await KeepAsync(partyId, company, ct);
        var tracker = Tracker(partyId);
        var state = await tracker.GetAsync();
        var sitting = TicketRules.Sitting(state, Now.ToUnixTimeMilliseconds());
        await RelayAsync(partyId, state, sitting, ct);

        var feed = await cdu.FeedAsync(partyId, state.News, _lines.GetValueOrDefault(partyId, -1), sitting.Count > 0 ? BusyWait : QuietWait, _running, ct);
        if (feed.Last.News < state.News)
        {
            logger.LogWarning("The benches start their news over at {Last}; the tracker was at {News}", feed.Last.News, state.News);
            await tracker.StartOverAsync();
            return true;
        }
        _lines[partyId] = feed.Last.Lines;
        var lines = feed.Lines.Select(l => Guid.TryParse(l.Str("stint"), out var stint) ? new BenchLine(l.N, l.At, stint, l.Kind, l.Text) : null).OfType<BenchLine>().ToList();
        if (lines.Count > 0) await tracker.ShowAsync(lines);
        if (feed.Last.News == state.News) return true;

        var heard = await tracker.HeardAsync(feed.News.Select(Read).OfType<News>().ToList(), feed.Last.News);
        foreach (var call in feed.News.Where(e => e.Kind == NewsKinds.Call && e.N > heard.After)) _ = AnswerAsync(partyId, call, ct);
        if (heard.Told.Count > 0) _status = null;
        foreach (var word in heard.Told) await TellAsync(partyId, company, word);
        return true;
    }

    private News? Read(CduEntry entry)
    {
        try { return News.Of(entry); }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            logger.LogError(ex, "News {N} ({Kind}) from the benches can't be read; it's skipped", entry.N, entry.Kind);
            return null;
        }
    }

    private async Task KeepAsync(Guid partyId, Company company, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (_kept.TryGetValue(partyId, out var last) && now - last < KeepEvery) return;
        var tracker = Tracker(partyId);
        var staff = await desks.StaffAsync(partyId, company.Id);
        foreach (var newcomer in await tracker.StaffAsync(staff.Where(s => s.Driver == DriverKind.LLM).Select(s => s.Id).ToList()))
        {
            await KnowAsync(partyId, company, newcomer, ct);
            await tracker.BriefedAsync(newcomer);
        }
        await KeepChannelAsync(partyId, company, staff.Select(s => s.Id).ToList());
        _kept[partyId] = now;
    }

    private async Task KnowAsync(Guid partyId, Company company, Guid who, CancellationToken ct)
    {
        foreach (var (concept, reasoning) in WorksScreen.Secret(company))
        {
            var name = MemoryExtractor.NormaliseConceptName(concept);
            await stances.AppendStanceAsync(partyId, who, new StanceTargetSpec(StanceTargetKind.Concept, null, name, concept), 0.5, reasoning, null, ct);
        }
    }

    private async Task KeepChannelAsync(Guid partyId, Company company, List<Guid> staff)
    {
        if (staff.Count == 0) return;
        var party = grains.GetGrain<IPartyGrain>(partyId);
        var state = await Tracker(partyId).GetAsync();
        var channel = (await party.GetChatGroups()).FirstOrDefault(g => g.Id == state.ChannelId);
        if (channel is null)
        {
            var opened = await party.CreateChatGroup(WorldStream.Clip($"{company.Name}, the team", Conversations.MaxName), staff, null, company.Id);
            await Tracker(partyId).ChannelAsync(opened.Id);
        }
        else if (!staff.ToHashSet().SetEquals(channel.MemberIds ?? new List<Guid>()))
            await party.SetGroupMembersAsync(channel.Id, staff);
    }

    private async Task RelayAsync(Guid partyId, TrackerState state, List<Stint> sitting, CancellationToken ct)
    {
        foreach (var over in _relayed.Keys.Where(k => k.World == partyId && sitting.All(s => s.Id != k.Stint)).ToList()) _relayed.TryRemove(over, out _);
        if (sitting.Count == 0 || state.ChannelId is not { } channel) return;
        var now = Now.ToUnixTimeMilliseconds();
        var recent = await grains.GetGrain<IChatGroupGrain>(channel).GetRecentMessagesAsync(ChannelRead);
        var names = await NamesAsync(partyId);
        foreach (var stint in sitting)
        {
            var from = _relayed.GetOrAdd((partyId, stint.Id), now);
            foreach (var m in recent.Where(m => m.SendAt > from).OrderBy(m => m.SendAt))
            {
                _relayed[(partyId, stint.Id)] = m.SendAt!.Value;
                if (Reaches(m, stint)) await SteerAsync(stint, m.SenderId == Narrator.PersonaId ? "The tracker" : names.GetValueOrDefault(m.SenderId, "Someone"), m.Content!, ct);
            }
        }
    }

    public static bool Reaches(ChatMessage m, Stint stint)
        => m.SenderId != stint.Who && (m.SenderId != Narrator.PersonaId || (stint.Ticket is { } n && Regex.IsMatch(m.Content ?? string.Empty, $@"#{n}\b")));

    private async Task SteerAsync(Stint stint, string from, string text, CancellationToken ct)
    {
        try { await cdu.SayAsync(stint.Id, from, text, ct); }
        catch (CduException ex) { logger.LogInformation("A word from {From} didn't reach {Who} at the bench: {Why}", from, stint.Name, ex.Message); }
    }

    private async Task AnswerAsync(Guid partyId, CduEntry call, CancellationToken ct)
    {
        var tool = call.Str("tool") ?? string.Empty;
        if (call.Str("id") is not { } id || !Guid.TryParse(call.Str("stint"), out var stintId)) return;
        if (call.Long("expiresAt") is { } until && until <= Now.ToUnixTimeMilliseconds())
        {
            logger.LogInformation("A {Tool} from the bench came too late to answer", tool);
            return;
        }
        BenchAnswer answer;
        try
        {
            var state = await Tracker(partyId).GetAsync();
            answer = state.Stints.LastOrDefault(s => s.Id == stintId) is { } stint
                ? await DoAsync(partyId, state, stint, tool, call.Read<BenchArgs>("args") ?? new BenchArgs(null, null, null, null, null, null, null, null, null, null, null))
                : new BenchAnswer("The tracker doesn't know this bench.", true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "{Tool} from the bench failed", tool);
            answer = new BenchAnswer("Something broke on the tracker's side. Whether it was recorded is unknown: look before you do it again.", true);
        }
        try { await cdu.AnswerAsync(id, answer.Text, answer.Refused, ct); }
        catch (Exception ex) { logger.LogInformation("The answer to {Tool} didn't reach the bench: {Why}", tool, ex.Message); }
    }

    private async Task<BenchAnswer> DoAsync(Guid partyId, TrackerState state, Stint stint, string tool, BenchArgs args)
    {
        var tracker = Tracker(partyId);
        var now = Now;
        var number = args.Number ?? stint.Ticket ?? 0;
        switch (tool)
        {
            case "ticket_show":
                return TicketRules.Find(state, number) is { } shown ? new BenchAnswer(WorksScreen.Ticket(shown, stint.Who, now, 40)) : new BenchAnswer($"There's no ticket #{number}.", true);
            case "ticket_list":
                return new BenchAnswer(WorksScreen.List(state, args.Status, stint.Who));
            case "ticket_comment":
                return BenchAnswer.Of(await tracker.CommentAsync(number, stint.Who, stint.Name, args.Text ?? string.Empty), t => $"It's on #{t.Number}.");
            case "ticket_file":
                return BenchAnswer.Of(
                    await tracker.FileAsync(new TicketDraft(args.Title ?? string.Empty, args.Body ?? string.Empty, args.DoneWhen, args.Kind ?? TicketKinds.Feature, stint.Who, stint.Name, Ready: true)),
                    t => $"Filed as #{t.Number}, ready to take.");
            case "ticket_sort" when stint.Kind == StintKinds.Sort:
                return args.Decision is not ("ready" or "drop") ? new BenchAnswer("The decision is ready or drop.", true) : BenchAnswer.Of(
                    await tracker.SortAsync(number, new TicketSort(args.Decision == "ready", args.Title, args.Body, args.DoneWhen, args.Kind, args.Reason ?? string.Empty), stint.Who, stint.Name),
                    t => $"#{t.Number} is {t.Status}.");
            case "put_down" when stint.Ticket is { } mine:
                var put = await tracker.PutDownAsync(mine, stint.Who, stint.Name, args.Reason ?? string.Empty, args.Needs ?? TicketNeeds.Nothing, args.Ticket);
                if (put.Ticket is { } down && args.Needs == TicketNeeds.Colleague) await NoticeAsync(partyId, $"{stint.Name} put {down.Name} down and could use a colleague: {WorldStream.Clip(args.Reason ?? string.Empty, 300)}");
                return BenchAnswer.Of(put, t => t.WaitsFor is { } first ? $"#{t.Number} waits until #{first} has landed, with your reason on it." : $"#{t.Number} is {t.Status} again, with your reason on it.");
            case "team_read":
                return new BenchAnswer(await ReadChannelAsync(partyId, state, stint.Who, now));
            case "team_say":
                var line = Regex.Replace(args.Text ?? string.Empty, $@"^\s*{Regex.Escape(stint.Name)}\s*:", string.Empty).Trim();
                if (state.ChannelId is not { } channel || line.Length == 0) return new BenchAnswer("There's nothing to say, or nowhere to say it.", true);
                return await grains.GetGrain<IPersonaGrain>(stint.Who).SayAsync(channel, WorldStream.Clip(line, ChannelMax))
                    ? new BenchAnswer("It's in the channel.")
                    : new BenchAnswer("You're not in the team channel.", true);
            default:
                return new BenchAnswer($"There's no {tool} here.", true);
        }
    }

    private async Task<string> ReadChannelAsync(Guid partyId, TrackerState state, Guid self, DateTimeOffset now)
    {
        if (state.ChannelId is not { } channel) return "There's no team channel yet.";
        var recent = await grains.GetGrain<IChatGroupGrain>(channel).GetRecentMessagesAsync(ChannelRead);
        var names = await NamesAsync(partyId);
        return recent.Count == 0 ? "Nobody has said anything yet." : string.Join("\n", recent.Select(m => ChannelLine(m, self, names, now)));
    }

    private async Task TellAsync(Guid partyId, Company company, Told word)
    {
        try
        {
            if (word.Kind == NewsKinds.Trouble) logger.LogError(new CduException(word.Channel ?? "no reason given"), "The benches at {Company} are down", company.Name);
            var clock = grains.GetGrain<IWorldClockGrain>(partyId);
            if (word is { Who: { } who, Deed: { } deed }) await DidAsync(partyId, company, who, word.Kind, deed);
            if (word.Channel is { } line)
            {
                await clock.RecordAsync(new WorldActivity { PersonaName = "the tracker", App = WorksScreen.AppId, Action = word.Kind, Summary = line, TargetId = company.Id });
                await NoticeAsync(partyId, line);
                await clock.NotifyAsync((await Tracker(partyId).GetAsync()).Staff);
            }
            foreach (var id in word.Lifted) await MoveMoodAsync(partyId, id, 0.7, word.Channel);
            foreach (var id in word.Sunk) await MoveMoodAsync(partyId, id, 0.3, word.Channel);
            if (word is { ToId: { } to, ToThem: { } news })
                await minds.NoteAsync(partyId, to, MindEntries.World(news, Now.ToUnixTimeMilliseconds(), $"works-{word.Ticket}-{word.Kind}"));
            if (word is { Channel: { } landed } && word.Lifted.Count + word.Sunk.Count > 0) await RememberAsync(partyId, company, word.Lifted.Concat(word.Sunk).ToList(), landed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Telling the World about {Kind} on ticket {Ticket} failed", word.Kind, word.Ticket);
        }
    }

    private async Task DidAsync(Guid partyId, Company company, Guid who, string kind, string deed)
    {
        var did = new WorldActivity
        {
            PersonaId = who, PersonaName = (await NamesAsync(partyId)).GetValueOrDefault(who, "someone"), App = WorksScreen.AppId, Action = kind, Summary = deed, TargetId = company.Id,
        };
        await grains.GetGrain<IWorldClockGrain>(partyId).RecordAsync(did);
        await minds.NoteAsync(partyId, who, MindEntries.Deed(did));
        await grains.GetGrain<IPlacesGrain>(partyId).SetActivityAsync(who, null, null);
    }

    private async Task NoticeAsync(Guid partyId, string line)
    {
        if ((await Tracker(partyId).GetAsync()).ChannelId is { } channel) await grains.GetGrain<IChatGroupGrain>(channel).NoticeAsync($"Tracker: {line}");
    }

    private async Task RememberAsync(Guid partyId, Company company, List<Guid> who, string text)
    {
        var present = (await desks.StaffAsync(partyId, company.Id)).Where(s => who.Contains(s.Id)).ToList();
        if (present.Count == 0) return;
        var moment = new List<MomentLine> { new(Narrator.PersonaId, $"[At work] {text}", Now.ToUnixTimeMilliseconds()) };
        _ = memory.CaptureAsync(new Moment(partyId, MomentSources.Work, company.Id, moment, moment.Count - 1, present), CancellationToken.None);
    }

    private async Task MoveMoodAsync(Guid partyId, Guid who, double to, string? why)
    {
        try { await grains.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, who)).ShiftValenceAsync(to, WorldStream.Clip(why ?? "work", 80)); }
        catch (Exception ex) { logger.LogDebug(ex, "Mood from work failed for {Who}", who); }
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(Guid partyId)
        => (await grains.GetGrain<IPartyGrain>(partyId).GetParty()).Participants.ToDictionary(p => p.Id, p => p.Name);
}

public sealed class CduWatch(IGrainFactory grains, WorksSite site, ILogger<CduWatch> logger) : BackgroundService
{
    private static readonly TimeSpan Look = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(15);
    private readonly ConcurrentDictionary<Guid, bool> _quiet = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!site.Enabled) return;
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        var rounds = new Dictionary<Guid, Task>();
        using var timer = new PeriodicTimer(Look);
        do
        {
            try
            {
                foreach (var world in (await grains.GetGrain<IPartyRootGrain>(Guid.Empty).GetWorldsAsync()).Where(w => !w.Stopped))
                    if (!rounds.TryGetValue(world.Id, out var round) || round.IsCompleted) rounds[world.Id] = RoundAsync(world.Id, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Looking for Worlds with benches failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RoundAsync(Guid partyId, CancellationToken ct)
    {
        try
        {
            if (!await site.WatchAsync(partyId, ct)) await Task.Delay(Idle, ct);
            else if (_quiet.TryRemove(partyId, out _)) logger.LogInformation("The benches answer again in {Party}", partyId);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
        catch (Exception ex)
        {
            if (_quiet.TryAdd(partyId, true)) logger.LogWarning(ex, "The benches can't be followed in {Party}; trying on", partyId);
            await Task.Delay(Idle, ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
