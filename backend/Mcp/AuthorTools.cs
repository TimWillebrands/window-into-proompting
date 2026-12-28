using System.ComponentModel;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using PartyTown.Controllers;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.Auth;
using PartyTown.World;
using PartyTown.World.Mind;
using PartyTown.World.Desk;
using PartyTown.World.Relations;
using PartyTown.World.Self;

namespace PartyTown.Mcp;

[McpServerToolType]
public sealed class AuthorTools(IGrainFactory grains, IOptions<McpOptions> mcp)
{
    private Guid World { get; set; }
    private const string Whom = "Participant id from list_participants.";
    private const int MaxName = 60;

    private const string BentKeys = "normie, empath, psycho, schizo, narcissist or autist";

    private const string LeaningsHow = "How far they lean each of the six ways, 0 to 100, as 'autist 90, empath 45'; what you leave out is 0. The highest is their Bent, a runner-up of 30 or more their Tack; under 40 the Bent is slight, from 85 full-on. Use this or bent and tack, not both.";

    private const string KnotHow = " Written to them, second person, one or two sentences, from their own facts. 'none' lets the World read it off the sheet again.";

    [McpServerTool(Name = "get_persona", ReadOnly = true), Description("Someone's sheet as authored: name, bio, aura and system prompt. The World reads a distilled version of the prompt. With their Leanings (how far they lean each of six ways), the Bent (what gets to them) and Tack (a second way they taught themselves) those give, authored or read off the sheet, and the standpoint System One weighs with; the Persona never reads those. And what they carry: the Knot (sore: what isn't settled and hurts; cover: what they do instead; want: what's under it) and their Lens (how they see things), authored or read off the sheet.")]
    public Task<PersonaSheet> GetPersonaAsync([Description(Whom)] Guid participantId) => Guard(async () =>
        await SheetAsync(await PersonaAsync(participantId)));

    private async Task<PersonaSheet> SheetAsync(Persona persona)
        => PersonaSheet.Of(persona, await PersonaBent.OfAsync(grains, persona), await PersonaCarries.OfAsync(grains, persona));

    private static bool IsNone(string text) => text.Trim().ToLowerInvariant() is "" or "none" or "unset" or "read";

    private static Knot? EditKnot(Knot? authored, Knot? read, string? sore, string? cover, string? want)
    {
        if (sore is null && cover is null && want is null) return authored;
        if (sore is not null && IsNone(sore)) return null;
        var basis = authored ?? read ?? new Knot();
        var knot = Knot.Clean(basis with
        {
            Sore = sore ?? basis.Sore,
            Cover = cover is null ? basis.Cover : IsNone(cover) ? string.Empty : cover,
            Want = want is null ? basis.Want : IsNone(want) ? string.Empty : want,
        });
        return knot ?? throw new McpException("A Knot starts with its sore place: give sore too.");
    }

    private static string? EditLens(string? authored, string? lens)
        => lens is null ? authored : IsNone(lens) ? null : Knot.CleanLens(lens);

    private IPersonaCarriedGrain CarriedOf(Guid participantId) => grains.GetGrain<IPersonaCarriedGrain>(WorldKeys.Life(World, participantId));

    [McpServerTool(Name = "get_carried", ReadOnly = true), Description("Admins: what someone carries in this World: their Give (0 to 1, how far the Knot has loosened: the higher, the likelier they let it show), how often it pressed and was shown or covered, and each thing they haven't said to someone, in their own words, with its id.")]
    public Task<string> GetCarriedAsync(ClaimsPrincipal user, [Description(Whom)] Guid participantId) => Guard(async () =>
    {
        RequireAdmin(user);
        var persona = await PersonaAsync(participantId);
        var carried = await CarriedOf(participantId).GetAsync();
        var names = (await grains.GetGrain<IPartyGrain>(World).GetCastAsync()).ToDictionary(c => c.Id, c => c.Name);
        var now = DateTimeOffset.UtcNow;
        var lines = new List<string> { $"{persona.Name}: give {carried.Give:F2} · the sore place shown {carried.Shown}×, covered {carried.Covered}× · {CarriedRules.Worn(carried.Spent)}" };
        if (carried.Unsaid.Count == 0) lines.Add("Nothing unsaid.");
        lines.AddRange(carried.Unsaid.Select(u =>
            $"Not said to {names.GetValueOrDefault(u.TowardId, "someone gone")}, {CarriedRules.For(u.Since, now)}{(u.Kept ? ", authored" : string.Empty)}{(u.Covered > 0 ? $", kept back {u.Covered}×" : string.Empty)}: \"{u.Text}\" (id {u.Id})"));
        return string.Join("\n", lines);
    });

    [McpServerTool(Name = "hold_unsaid"), Description("Admins: give someone a thing they haven't said to one person in this World: a line in their own words, first person, as they'd think it. It presses when that person is there, colours what they say, and is gone once they say it. Authored ones don't fade.")]
    public Task<string> HoldUnsaidAsync(ClaimsPrincipal user,
        [Description(Whom)] Guid participantId,
        [Description("Who it isn't said to: a Participant id from list_participants.")] Guid towardId,
        [Description("The unsaid thing, first person, up to 220 characters.")] string text) => Guard(async () =>
    {
        RequireAdmin(user);
        var persona = await PersonaAsync(participantId);
        var cast = await grains.GetGrain<IPartyGrain>(World).GetCastAsync();
        if (towardId == participantId || towardId == Narrator.PersonaId || cast.FirstOrDefault(c => c.Id == towardId) is not { } toward)
            throw new McpException("It has to be toward someone else in this World.");
        var held = await CarriedOf(participantId).HoldAsync(towardId, text, kept: true)
            ?? throw new McpException("That's too short to carry.");
        return $"{persona.Name} now carries, toward {toward.Name}: \"{held.Text}\" (id {held.Id})";
    });

    [McpServerTool(Name = "drop_unsaid", Destructive = true), Description("Admins: take an unsaid thing off someone, as if it was said or let go (id from get_carried).")]
    public Task<string> DropUnsaidAsync(ClaimsPrincipal user, [Description(Whom)] Guid participantId, [Description("The id from get_carried.")] Guid unsaidId) => Guard(async () =>
    {
        RequireAdmin(user);
        await PersonaAsync(participantId);
        if (!await CarriedOf(participantId).DropAsync(unsaidId)) throw new McpException("They carry nothing by that id.");
        return "Gone.";
    });

    [McpServerTool(Name = "set_give"), Description("Admins: set someone's Give in this World, 0 to 1: how far their Knot has loosened. It starts at 0.2, moves a little when letting something show goes well and more when it goes badly, and drifts back over days to what you set here.")]
    public Task<string> SetGiveAsync(ClaimsPrincipal user, [Description(Whom)] Guid participantId, [Description("0 guarded, 1 open.")] double give) => Guard(async () =>
    {
        RequireAdmin(user);
        var persona = await PersonaAsync(participantId);
        await CarriedOf(participantId).SetGiveAsync(give);
        return $"{persona.Name}'s give is {Math.Clamp(give, 0, 1):F2}.";
    });

    private static Bent ParseBent(string text, string what)
        => text.Trim().ToLowerInvariant() is "" or "none" or "unset" or "read"
            ? Bent.Unset
            : PartyTown.World.Self.BentRules.Parse(text) is var bent and not Bent.Unset
                ? bent
                : throw new McpException($"A {what} is {BentKeys}, or none.");

    private static Leanings? ParseLeanings(string? text, string? bent, string? tack)
    {
        if (text is null) return null;
        if (bent is not null || tack is not null) throw new McpException("Give leanings, or a bent and tack, not both.");
        if (text.Trim().ToLowerInvariant() is "" or "none" or "unset" or "read") return PartyTown.World.Self.LeaningRules.None;
        return PartyTown.World.Self.LeaningRules.Parse(text)
            ?? throw new McpException($"Leanings are words with a number from 0 to 100, like 'autist 90, empath 45'. The words: {BentKeys}.");
    }

    [McpServerTool(Name = "edit_persona"), Description("Admins: rewrite someone's system prompt, bio and/or name; what you leave out stays. The sheet is who they are in every World: Nature, not what's going on today.")]
    public Task<PersonaSheet> EditPersonaAsync(
        ClaimsPrincipal user,
        [Description(Whom)] Guid participantId,
        [Description("The whole new system prompt.")] string? systemPrompt = null,
        [Description("The whole new bio: plain fact, third person, 2-3 sentences.")] string? bio = null,
        [Description("A new full name, here and in the library; Worlds they left keep the old one. Say it in the prompt and bio too.")] string? name = null,
        [Description("Their Bent, what gets to them: " + BentKeys + ". 'none' lets the World read it off the sheet again.")] string? bent = null,
        [Description("Their Tack, a second one they taught themselves on top: same words, or 'none'. Only counts with a Bent set.")] string? tack = null,
        [Description(LeaningsHow + " 'none' lets the World read them off the sheet again.")] string? leanings = null,
        [Description("The sore place of their Knot: the one thing in their life that isn't settled and still hurts when touched, and what it left them believing about themselves." + KnotHow)] string? sore = null,
        [Description("The cover of their Knot: what they do instead of feeling it, the thing other people see. One sentence, second person; 'none' clears it.")] string? cover = null,
        [Description("The want under their Knot: what they'd want if they stopped covering. One sentence, second person; 'none' clears it.")] string? want = null,
        [Description("Their Lens: how they see things, what they notice first and liken things to. One sentence, second person; a way of noticing, not a way of talking. 'none' lets the World read it off the sheet again.")] string? lens = null) => Guard(async () =>
    {
        RequireAdmin(user);
        var leans = ParseLeanings(leanings, bent, tack);
        if (systemPrompt is not null && string.IsNullOrWhiteSpace(systemPrompt)) throw new McpException("A system prompt can't be blank.");
        if (name is not null && name.Trim() is not { Length: > 0 and <= MaxName }) throw new McpException($"A name is 1 to {MaxName} characters.");
        var persona = await PersonaAsync(participantId);
        if (name?.Trim() is { } renamed && renamed != persona.Name)
        {
            var party = grains.GetGrain<IPartyGrain>(World);
            var link = (await party.GetParty()).Participants.Single(p => p.Id == participantId);
            await party.UpsertParticipantsAsync(new List<PartyParticipant> { link with { Name = renamed } });
        }
        await grains.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(persona with
        {
            Name = name?.Trim() ?? persona.Name,
            SystemPrompt = systemPrompt?.Trim() ?? persona.SystemPrompt,
            Bio = bio is null ? persona.Bio : bio.Trim(),
            Bent = leans is not null ? Bent.Unset : bent is null ? persona.Bent : ParseBent(bent, "Bent"),
            Tack = leans is not null ? Bent.Unset : tack is null ? persona.Tack : ParseBent(tack, "Tack"),
            Leanings = leans ?? (bent is null && tack is null ? persona.Leanings : null),
            Knot = EditKnot(persona.Knot, cover is null && want is null ? null : PartyTown.World.Self.Knots.Of(persona.Id)?.Knot, sore, cover, want),
            Lens = EditLens(persona.Lens, lens),
        });
        return await SheetAsync(await grains.GetGrain<IPersonaGrain>(participantId).GetPersona());
    });

    [McpServerTool(Name = "get_mind", ReadOnly = true), Description("Admins: someone's Mind in this World, their train of thought: the gist of what was folded away, then what they thought, said, did and lived through, newest last.")]
    public Task<string> GetMindAsync(ClaimsPrincipal user, [Description(Whom)] Guid participantId) => Guard(async () =>
    {
        RequireAdmin(user);
        var mind = await MindRead.ReadAsync(grains, World, participantId) ?? throw new McpException("No one by that id in this World.");
        return MindText(mind, DateTimeOffset.UtcNow);
    });

    [McpServerTool(Name = "move_in"), Description("Admins: a new Persona joins the library and moves into this World, on auto, with a Home of their own. Give a job with set_job, a part of town with move_home.")]
    public Task<PersonaSheet> MoveInAsync(
        ClaimsPrincipal user,
        [Description("Full name, 1-60 characters.")] string name,
        [Description("The whole system prompt: who they are, with other people, contradictions, how they talk.")] string systemPrompt,
        [Description("Plain fact, third person, 2-3 sentences.")] string bio,
        [Description("0 broods, 1 always chimes in. Default 0.5.")] double chattiness = 0.5,
        [Description("0 deliberates, 1 barrels on. Default 0.5.")] double impulsivity = 0.5,
        [Description("Their Bent, what gets to them: " + BentKeys + ". Leave out and the World reads it off the sheet.")] string? bent = null,
        [Description("Their Tack, a second one they taught themselves on top: same words. Only counts with a Bent set.")] string? tack = null,
        [Description(LeaningsHow)] string? leanings = null,
        [Description("The sore place of their Knot: the one thing in their life that isn't settled and still hurts when touched. Second person, one or two sentences. Leave out and the World reads it off the sheet.")] string? sore = null,
        [Description("The cover of their Knot: what they do instead of feeling it. One sentence, second person.")] string? cover = null,
        [Description("The want under their Knot: what they'd want if they stopped covering. One sentence, second person.")] string? want = null,
        [Description("Their Lens: how they see things. One sentence, second person. Leave out and the World reads it off the sheet.")] string? lens = null) => Guard(async () =>
    {
        RequireAdmin(user);
        var leans = ParseLeanings(leanings, bent, tack);
        if (name.Trim() is not { Length: > 0 and <= MaxName } named) throw new McpException($"A name is 1 to {MaxName} characters.");
        if (string.IsNullOrWhiteSpace(systemPrompt) || string.IsNullOrWhiteSpace(bio)) throw new McpException("A newcomer needs a system prompt and a bio.");
        var id = Guid.NewGuid();
        await grains.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(new Persona
        {
            Id = id, Name = named, SystemPrompt = systemPrompt.Trim(), Bio = bio.Trim(),
            Chattiness = Math.Clamp(chattiness, 0, 1), Impulsivity = Math.Clamp(impulsivity, 0, 1),
            Bent = bent is null ? Bent.Unset : ParseBent(bent, "Bent"), Tack = tack is null ? Bent.Unset : ParseBent(tack, "Tack"),
            Leanings = leans,
            Knot = EditKnot(null, null, sore, cover, want),
            Lens = EditLens(null, lens),
        });
        await grains.GetGrain<IPartyGrain>(World).AddParticipantsAsync(new List<PartyParticipant> { new() { Id = id, Name = named, Driver = DriverKind.LLM } });
        await grains.GetGrain<IWorldClockGrain>(World).RecordAsync(new WorldActivity
        {
            PersonaId = id, PersonaName = named, App = "world", Action = "arrive", Summary = "moved into the world",
        });
        return await SheetAsync(await grains.GetGrain<IPersonaGrain>(id).GetPersona());
    });

    [McpServerTool(Name = "list_relations", ReadOnly = true), Description("Admins: who's what to whom in this World, in their own words, and who shares a Home; ids for live_together.")]
    public Task<List<RelationRow>> ListRelationsAsync(ClaimsPrincipal user) => Guard(async () =>
    {
        RequireAdmin(user);
        var names = (await grains.GetGrain<IPartyGrain>(World).GetCastAsync()).ToDictionary(c => c.Id, c => c.Name);
        return (await grains.GetGrain<IRelationsGrain>(World).GetAsync()).Relations
            .Select(r => new RelationRow(r.Id, names.GetValueOrDefault(r.AId, "?"), r.AId, names.GetValueOrDefault(r.BId, "?"), r.BId,
                r.Kind, r.Story, r.EndedAt is null, r.LiveTogether))
            .ToList();
    });

    [McpServerTool(Name = "live_together"), Description("Admins: one of a current Relation moves into the other's Home (hostId, one of the pair); no hostId splits a shared Home.")]
    public Task<string> LiveTogetherAsync(
        ClaimsPrincipal user,
        [Description("Relation id from list_relations.")] Guid relationId,
        [Description("Whose Home they share. Leave out to split.")] Guid? hostId = null) => Guard(async () =>
    {
        RequireAdmin(user);
        if (!await grains.GetGrain<IRelationsGrain>(World).SetHomeAsync(relationId, hostId))
            throw new McpException("Couldn't: it's not a current Relation, the host isn't one of them, or one of them shares another Home already.");
        return hostId is null ? "They live apart." : "They live together.";
    });

    [McpServerTool(Name = "end_relation"), Description("Admins: a current Relation is over. It stays on record as their past, and a shared Home splits.")]
    public Task<string> EndRelationAsync(ClaimsPrincipal user, [Description("Relation id from list_relations.")] Guid relationId) => Guard(async () =>
    {
        RequireAdmin(user);
        var relations = grains.GetGrain<IRelationsGrain>(World);
        var relation = (await relations.GetAsync()).Relations.FirstOrDefault(r => r.Id == relationId && r.EndedAt is null)
            ?? throw new McpException("No current Relation by that id.");
        if (!await relations.EndAsync(relation.AId, relation.BId)) throw new McpException("Couldn't end it.");
        return "It's over; it stays as their past.";
    });

    [McpServerTool(Name = "forget_relation", Destructive = true), Description("Admins: strike a Relation as if it never was; a shared Home splits. Their sheets may still say otherwise: edit_persona those.")]
    public Task<string> ForgetRelationAsync(ClaimsPrincipal user, [Description("Relation id from list_relations.")] Guid relationId) => Guard(async () =>
    {
        RequireAdmin(user);
        if (!await grains.GetGrain<IRelationsGrain>(World).ForgetAsync(relationId)) throw new McpException("No Relation by that id.");
        return "Struck; it never was.";
    });

    [McpServerTool(Name = "read_desk", ReadOnly = true), Description("Admins: the checklists on the shared desk, exactly as stored: each Form with its entries, what each one stands at, when it's due, and every change it has had with its timestamp. Nothing is marked done without that history.")]
    public Task<string> ReadDeskAsync(ClaimsPrincipal user) => DeskGuard(async () =>
    {
        RequireAdmin(user);
        var state = await grains.GetGrain<IDeskGrain>(World).GetAsync();
        if (state.Forms.Count == 0) return "Nothing on the desk: no checklist has been written to it.";
        var now = DateTimeOffset.Now;
        return string.Join("\n\n", state.Forms.Select(f =>
        {
            var head = $"\"{f.Name}\" (opened {MindRules.At(f.At, now)}{(f.By is null ? "" : $" by {f.By}")}), statuses {string.Join(" / ", f.Statuses)}";
            var entries = f.Items.Select(i =>
            {
                var due = i.Due is { } d ? $", due {MindRules.At(d, now)}" : string.Empty;
                var changes = i.History.Select(c => (c.What switch
                {
                    DeskRules.Added => $"      {MindRules.At(c.At, now)} added as {c.To}",
                    DeskRules.StatusChanged => $"      {MindRules.At(c.At, now)} status {c.From} → {c.To}",
                    _ => $"      {MindRules.At(c.At, now)} text: {WorldStream.Clip(c.From ?? "", 60)} → {WorldStream.Clip(c.To ?? "", 60)}",
                }) + (c.By is null ? "" : $", by {c.By}"));
                return string.Join("\n", new[] { $"  [{i.Status}] {i.Text}{due} (id {i.Id})" }.Concat(changes));
            });
            return string.Join("\n", new[] { head }.Concat(entries));
        }));
    });

    [McpServerTool(Name = "open_desk_form"), Description("Admins: open a checklist on the shared desk, with its statuses in order (a new entry starts at the first). A Form by that name already there is left as it is.")]
    public Task<string> OpenDeskFormAsync(ClaimsPrincipal user,
        [Description("The Form's name.")] string formName,
        [Description("Its statuses in order, 1 to 8, e.g. [\"not-done\", \"done\"].")] List<string> statuses) => DeskGuard(async () =>
    {
        RequireAdmin(user);
        var form = await grains.GetGrain<IDeskGrain>(World).EnsureAsync(formName, statuses, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        return $"On the desk: \"{form.Name}\", statuses {string.Join(" / ", form.Statuses)}, {form.Items.Count} entr{(form.Items.Count == 1 ? "y" : "ies")}.";
    });

    [McpServerTool(Name = "add_desk_item"), Description("Admins: put a new entry on a checklist on the shared desk (Form name from read_desk). Status defaults to the Form's first; dueAt is a unix-ms timestamp for when it's for.")]
    public Task<string> AddDeskItemAsync(ClaimsPrincipal user,
        [Description("The Form's name, exactly as read_desk has it.")] string formName,
        [Description("What the entry says.")] string text,
        [Description("One of the Form's statuses; default its first.")] string? status = null,
        [Description("Due time as a unix-ms timestamp; default none.")] long? dueAt = null) => DeskGuard(async () =>
    {
        RequireAdmin(user);
        var grain = grains.GetGrain<IDeskGrain>(World);
        var form = DeskRules.FindByName(await grain.GetAsync(), formName)
            ?? throw new McpException($"No \"{formName}\" is on the desk.");
        var item = await grain.AddAsync(form.Id, text, status, dueAt, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        return $"On \"{form.Name}\": [{item.Status}] {item.Text}";
    });

    [McpServerTool(Name = "set_desk_status"), Description("Admins: move an entry on a checklist to another of its Form's statuses. What it stood at before stays in its history, with this moment stamped on it.")]
    public Task<string> SetDeskStatusAsync(ClaimsPrincipal user,
        [Description("The Form's name, exactly as read_desk has it.")] string formName,
        [Description("The entry's id, from read_desk.")] Guid itemId,
        [Description("One of the Form's statuses.")] string status) => DeskGuard(async () =>
    {
        RequireAdmin(user);
        var grain = grains.GetGrain<IDeskGrain>(World);
        var form = DeskRules.FindByName(await grain.GetAsync(), formName)
            ?? throw new McpException($"No \"{formName}\" is on the desk.");
        var item = await grain.SetAsync(form.Id, itemId, status, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if (item is null) throw new McpException("No such entry on that Form.");
        var changes = item.History.Count - 1;
        return $"[{item.Status}] {item.Text} — {changes} change{(changes == 1 ? "" : "s")} on record, newest {MindRules.At(item.History.Last().At, DateTimeOffset.Now)}.";
    });

    private Task<T> DeskGuard<T>(Func<Task<T>> run) => Guard(async () =>
    {
        try { return await run(); }
        catch (ArgumentException e) { throw new McpException(e.Message); }
    });

    public static string MindText(MindRead mind, DateTimeOffset now)
    {
        var mulled = mind.MulledAt is { } at ? $"last mull {MindRules.At(at, now)} ({WorldStream.Ago(at, now)})" : "never mulled";
        var lines = new List<string> { $"{mind.Name}'s Mind is {(mind.On ? "on" : "off")} · {mulled} · {mind.MullFruitless} fruitless in a row" };
        if (mind.Gist is { } gist) lines.Add($"Gist: {gist}");
        if (mind.Entries.Count == 0) lines.Add("Nothing in it yet.");
        lines.AddRange(mind.Entries.Select(e => MindLine(e, now)));
        return string.Join("\n", lines);
    }

    private static string MindLine(MindEntryRead e, DateTimeOffset now)
    {
        var marks = e.Declined ? " [declined]" : string.Empty;
        var text = e.Kind switch
        {
            MindKinds.Thought when !string.IsNullOrWhiteSpace(e.Intent) => $"{e.Text} → {e.Intent}",
            MindKinds.Said when !string.IsNullOrWhiteSpace(e.Heard) => $"{e.Text} ↩ {e.Heard}",
            _ => e.Text,
        };
        return $"{MindRules.At(e.Ts, now)} {e.Kind}{marks}: {text.ReplaceLineEndings(" ")}";
    }

    private async Task<Persona> PersonaAsync(Guid participantId)
    {
        if (participantId == Narrator.PersonaId || (await grains.GetGrain<IPartyGrain>(World).GetCastAsync()).All(c => c.Id != participantId))
            throw new McpException("No one by that id in this World.");
        return await grains.GetGrain<IPersonaGrain>(participantId).GetPersona();
    }

    private static void RequireAdmin(ClaimsPrincipal user)
    {
        if (!Actors.IsAdmin(user)) throw new McpException("Only admins may do that.");
    }

    private async Task<T> Guard<T>(Func<Task<T>> run)
    {
        var root = grains.GetGrain<IPartyRootGrain>(Guid.Empty);
        World = mcp.Value.World ?? await root.GetCurrentAsync();
        if (await root.IsStoppedAsync(World)) throw new McpException(StoppedWorldFilter.Title);
        return await run();
    }
}

public sealed record PersonaSheet(Guid Id, string Name, string? Bio, string? Aura, string SystemPrompt,
    string Bent = "none", string Tack = "none", bool BentAuthored = false, string? Standpoint = null,
    string Leanings = "none", string? Build = null,
    string? Sore = null, string? Cover = null, string? Want = null, bool KnotAuthored = false, string? Lens = null, bool LensAuthored = false)
{
    public static PersonaSheet Of(Persona p, PersonaBent? bent, PersonaCarries? carries)
    {
        var knot = carries?.Knot ?? p.Knot;
        return Of(p, bent) with
        {
            Sore = knot?.Sore, Cover = knot is { Cover.Length: > 0 } ? knot.Cover : null, Want = knot is { Want.Length: > 0 } ? knot.Want : null,
            KnotAuthored = carries?.KnotAuthored ?? p.Knot is not null,
            Lens = carries?.Lens ?? p.Lens, LensAuthored = carries?.LensAuthored ?? p.Lens is not null,
        };
    }

    public static PersonaSheet Of(Persona p, PersonaBent? bent = null)
    {
        var leanings = bent?.Leanings ?? p.Leanings ?? PartyTown.World.Self.LeaningRules.From(p.Bent, p.Tack);
        var (lean, tack) = (bent?.Bent ?? p.Bent, bent?.Tack ?? p.Tack);
        return new(p.Id, p.Name, p.Bio, p.Aura, p.SystemPrompt,
            PartyTown.World.Self.BentRules.Key(lean), PartyTown.World.Self.BentRules.Key(tack),
            bent?.Authored ?? p.Bent != Model.Bent.Unset, bent?.Standpoint,
            PartyTown.World.Self.LeaningRules.Text(leanings),
            lean == Model.Bent.Unset ? null : PartyTown.World.Self.BentBuilds.Label(lean, tack, leanings));
    }
}

public sealed record RelationRow(Guid Id, string A, Guid AId, string B, Guid BId, RelationKind Kind, string? Story, bool Current, bool LiveTogether);
