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
using PartyTown.World.Relations;

namespace PartyTown.Mcp;

[McpServerToolType]
public sealed class AuthorTools(IGrainFactory grains, IOptions<McpOptions> mcp)
{
    private Guid World { get; set; }
    private const string Whom = "Participant id from list_participants.";
    private const int MaxName = 60;

    private const string BentKeys = "normie, empath, psycho, schizo, narcissist or autist";

    [McpServerTool(Name = "get_persona", ReadOnly = true), Description("Someone's sheet as authored: name, bio, aura and system prompt. The World reads a distilled version of the prompt. With their Bent (what gets to them) and Tack (a second way they taught themselves), authored or read off the sheet, and the standpoint System One weighs with; the Persona never reads those.")]
    public Task<PersonaSheet> GetPersonaAsync([Description(Whom)] Guid participantId) => Guard(async () =>
        await SheetAsync(await PersonaAsync(participantId)));

    private async Task<PersonaSheet> SheetAsync(Persona persona)
        => PersonaSheet.Of(persona, await PersonaBent.OfAsync(grains, persona));

    private static Bent ParseBent(string text, string what)
        => text.Trim().ToLowerInvariant() is "" or "none" or "unset" or "read"
            ? Bent.Unset
            : PartyTown.World.Self.BentRules.Parse(text) is var bent and not Bent.Unset
                ? bent
                : throw new McpException($"A {what} is {BentKeys}, or none.");

    [McpServerTool(Name = "edit_persona"), Description("Admins: rewrite someone's system prompt, bio and/or name; what you leave out stays. The sheet is who they are in every World: Nature, not what's going on today.")]
    public Task<PersonaSheet> EditPersonaAsync(
        ClaimsPrincipal user,
        [Description(Whom)] Guid participantId,
        [Description("The whole new system prompt.")] string? systemPrompt = null,
        [Description("The whole new bio: plain fact, third person, 2-3 sentences.")] string? bio = null,
        [Description("A new full name, here and in the library; Worlds they left keep the old one. Say it in the prompt and bio too.")] string? name = null,
        [Description("Their Bent, what gets to them: " + BentKeys + ". 'none' lets the World read it off the sheet again.")] string? bent = null,
        [Description("Their Tack, a second one they taught themselves on top: same words, or 'none'. Only counts with a Bent set.")] string? tack = null) => Guard(async () =>
    {
        RequireAdmin(user);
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
            Bent = bent is null ? persona.Bent : ParseBent(bent, "Bent"),
            Tack = tack is null ? persona.Tack : ParseBent(tack, "Tack"),
        });
        return await SheetAsync(await grains.GetGrain<IPersonaGrain>(participantId).GetPersona());
    });

    [McpServerTool(Name = "get_mind", ReadOnly = true), Description("Admins: someone's Mind in this World, their train of thought: the gist of what was folded away, then what they thought, said, did and lived through, newest last. [privy] lines came from a private room and only go back there.")]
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
        [Description("Their Tack, a second one they taught themselves on top: same words. Only counts with a Bent set.")] string? tack = null) => Guard(async () =>
    {
        RequireAdmin(user);
        if (name.Trim() is not { Length: > 0 and <= MaxName } named) throw new McpException($"A name is 1 to {MaxName} characters.");
        if (string.IsNullOrWhiteSpace(systemPrompt) || string.IsNullOrWhiteSpace(bio)) throw new McpException("A newcomer needs a system prompt and a bio.");
        var id = Guid.NewGuid();
        await grains.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(new Persona
        {
            Id = id, Name = named, SystemPrompt = systemPrompt.Trim(), Bio = bio.Trim(),
            Chattiness = Math.Clamp(chattiness, 0, 1), Impulsivity = Math.Clamp(impulsivity, 0, 1),
            Bent = bent is null ? Bent.Unset : ParseBent(bent, "Bent"), Tack = tack is null ? Bent.Unset : ParseBent(tack, "Tack"),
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
        var marks = (e.Privy ? " [privy]" : string.Empty) + (e.Declined ? " [declined]" : string.Empty);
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
    string Bent = "none", string Tack = "none", bool BentAuthored = false, string? Standpoint = null)
{
    public static PersonaSheet Of(Persona p, PersonaBent? bent = null) => new(p.Id, p.Name, p.Bio, p.Aura, p.SystemPrompt,
        PartyTown.World.Self.BentRules.Key(bent?.Bent ?? p.Bent), PartyTown.World.Self.BentRules.Key(bent?.Tack ?? p.Tack),
        bent?.Authored ?? p.Bent != Model.Bent.Unset, bent?.Standpoint);
}

public sealed record RelationRow(Guid Id, string A, Guid AId, string B, Guid BId, RelationKind Kind, string? Story, bool Current, bool LiveTogether);
