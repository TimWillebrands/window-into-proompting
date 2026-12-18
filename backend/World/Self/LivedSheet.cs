using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using PartyTown.Grains.Generation;
using PartyTown.Model;

namespace PartyTown.World.Self;

public sealed class LivedSheetGrain(
    [PersistentState(stateName: "livedSheet", storageName: "parties")]
    IPersistentState<LivedSheetState> state,
    IWorldLlm llm,
    ILogger<LivedSheetGrain> logger)
    : Grain, ILivedSheetGrain
{
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(30);
    private DateTimeOffset _lastAttempt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastBentAttempt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastKnotAttempt = DateTimeOffset.MinValue;
    private string? _attemptedHash;
    private string? _attemptedKnotHash;

    public async Task<string?> EnsureAsync(string name, string source)
    {
        var hash = LivedSheets.Hash(source);
        if (state.State.SourceHash == hash && !string.IsNullOrWhiteSpace(state.State.Text))
        {
            LivedSheets.Remember(this.GetPrimaryKey(), hash, state.State.Text);
            return state.State.Text;
        }
        if (DateTimeOffset.UtcNow - _lastAttempt < Retry) return null;
        _lastAttempt = DateTimeOffset.UtcNow;
        _ = DistillAsync(name, source, hash);
        return null;
    }

    public async Task<BentRead?> EnsureBentAsync(string name, string source, Bent bent, Bent tack, Leanings? leanings = null)
    {
        if (bent == Bent.Unset) leanings = null;
        if (state.State.Text is { Length: > 0 } lived && state.State.SourceHash == LivedSheets.Hash(source)) source = lived;
        var hash = Bents.Hash($"{name}\n{source}", bent, tack, leanings);
        if (state.State.BentHash == hash && state.State.Standpoint is { Length: > 0 } kept)
            return new BentRead(state.State.Bent, state.State.Tack, kept, bent != Bent.Unset, Distilled: true, state.State.Leanings);
        if (_attemptedHash != hash || DateTimeOffset.UtcNow - _lastBentAttempt >= Retry)
        {
            _attemptedHash = hash;
            _lastBentAttempt = DateTimeOffset.UtcNow;
            if (await DistillBentAsync(name, source, hash, bent, tack, leanings) is { } fresh) return fresh;
        }
        return bent == Bent.Unset ? null : Bents.Authored(name, bent, tack, leanings);
    }

    public Task<BentRead?> GetBentAsync()
        => Task.FromResult((_attemptedHash is null || state.State.BentHash == _attemptedHash) && state.State.Standpoint is { Length: > 0 } kept && state.State.Bent != Bent.Unset
            ? new BentRead(state.State.Bent, state.State.Tack, kept, state.State.BentAuthored, Distilled: true, state.State.Leanings)
            : null);

    public async Task<KnotRead?> EnsureKnotAsync(string name, string source, Knot? knot, string? lens)
    {
        var hash = Knots.Hash($"{name}\n{source}", knot, lens);
        if (state.State.KnotHash == hash)
            return new KnotRead(state.State.Knot, state.State.Lens, knot is not null, lens is not null, Distilled: true);
        if (_attemptedKnotHash == hash && DateTimeOffset.UtcNow - _lastKnotAttempt < Retry) return null;
        _attemptedKnotHash = hash;
        _lastKnotAttempt = DateTimeOffset.UtcNow;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            var json = await llm.For(this.GetPrimaryKey()).CompleteJsonAsync(JobComplexity.General, KnotPrompts.Distill,
                $"Name: {name}\n\nWho they are:\n{source}", cts.Token, 0.4, ["sore", "cover", "want", "lens"]);
            if (json is null) return null;
            var read = KnotPrompts.Read(json, knot, lens);
            state.State.KnotHash = hash;
            state.State.Knot = read.Knot;
            state.State.Lens = read.Lens;
            await state.WriteStateAsync();
            logger.LogInformation("Knot for {Name}{Authored}: {Sore} / {Cover} / {Want} · lens: {Lens}", name,
                read.KnotAuthored ? " (authored)" : " (read off the sheet)", read.Knot?.Sore ?? "none", read.Knot?.Cover, read.Knot?.Want, read.Lens ?? "none");
            return read;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Knot distillation failed for {Name}", name);
            return null;
        }
    }

    private async Task<BentRead?> DistillBentAsync(string name, string source, string hash, Bent bent, Bent tack, Leanings? leanings)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var json = await llm.For(this.GetPrimaryKey()).CompleteJsonAsync(JobComplexity.General, BentPrompts.Distill(bent, tack, leanings),
                $"Name: {name}\n\nWho they are:\n{source}", cts.Token, 0.4, ["bent", "tack", "standpoint"]);
            if (BentPrompts.Read(json, name, bent, tack, leanings) is not { } read) return null;
            state.State.BentHash = hash;
            state.State.Bent = read.Bent;
            state.State.Tack = read.Tack;
            state.State.Standpoint = read.Standpoint;
            state.State.BentAuthored = read.Authored;
            state.State.Leanings = read.Leanings;
            await state.WriteStateAsync();
            logger.LogInformation("Bent for {Name}: {Bent}{Tack}{Authored}: {Standpoint}", name, read.Bent,
                read.Tack == Bent.Unset ? string.Empty : $" > {read.Tack}", read.Authored ? " (authored)" : " (read off the sheet)", read.Standpoint);
            return read;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bent distillation failed for {Name}", name);
            return null;
        }
    }

    private async Task DistillAsync(string name, string source, string hash)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try
        {
            var text = await llm.For(this.GetPrimaryKey()).CompleteAsync(JobComplexity.CharacterVoice, LivedSheets.DistillPrompt,
                $"Name: {name}\n\nTheir description:\n{source}", cts.Token, 0.5);
            text = text?.Trim();
            if (string.IsNullOrWhiteSpace(text) || text.Length < 200) return;
            state.State.SourceHash = hash;
            state.State.Text = text;
            await state.WriteStateAsync();
            LivedSheets.Remember(this.GetPrimaryKey(), hash, text);
            logger.LogInformation("Lived sheet for {Name}: {Chars} chars (from {Source})", name, text.Length, source.Length);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Lived sheet distillation failed for {Name}", name);
        }
    }
}

public static class LivedSheets
{
    private static readonly ConcurrentDictionary<Guid, (string Hash, string Text)> Cache = new();

    public const string DistillPrompt = """
        You rewrite a persona description as the lasting background of a real person. That person reads it as "who you
        are", in a world that already writes their present: each day and mood, their plans and wants, what happens to
        them, who they come to know. So it holds only what stays true for years. Write in English, second person ("You
        are…"), plain prose. Start with a # heading that is just their name, then exactly these headings in this
        order: ## Who you are / ## People in your life / ## With other people / ## Tastes and opinions /
        ## Contradictions / ## How you talk. A ## Card or ## Going on lately section in the description is input only.

        Keep the lasting facts: name, age, job, places, family, history, relationships, beliefs, flaws. A time-bound
        fact isn't lasting: drop the instance and keep the pattern under it, if there is one. Time-bound means true
        only for now: lately, this week, open threads, projects under way, pending decisions, deadlines, running
        counts, how things stand with someone at the moment, someone being new. Date the past by how old they were,
        never by year or "N years ago". Give no one's age but their own. Lacks that last stay: what they never had,
        what they're bad at, the friction that keeps coming back. Never add an event, plan, deadline or open question
        of your own.

        Remove everything that makes someone perform instead of live:
        - modes, states, triggers, IF/THEN rules
        - example dialogue, catchphrases, signature phrases, quotation marks of any kind
        - style instructions ("uses metaphors from…", "always uses emoji X", "speaks in riddles")
        - epithets and archetype labels ("The Syncretic Architect")
        - grand themes and symbolism
        - notes about scenes, events or how a character is played
        Reword anything literary in your own plain words and leave its imagery behind. Looks get at most one sentence.
        No essays about their inner psychology: show it through ordinary facts (a habit, what they avoid).

        ## Who you are opens with three plain sentences, because other systems read them alone: age and what they do
        for a living, or plainly that they don't; neighbourhood, city and who they live with; whether money is tight,
        getting by or comfortable, and why. Then 2–4 more: the shape of their week and the history that still matters.
        ## People in your life is at most five people, one short line each, as "- Name, relation: …": what they are to
        them and what they're like, never where things stand or when they talk. ## Tastes and opinions is three or
        four sentences. ## Contradictions is 2–3 tensions, one sentence each. Where the description is thin, add
        ordinary lasting specifics that fit: work, money, where they live (Amsterdam if it names no city), routines, a
        few named offscreen people, small tastes.

        ## With other people says what this person actually does, inferred from the description when it isn't there.
        One paragraph of at most five sentences, from strangers through acquaintances to friends: what gets them
        talking, who they notice, what they do for people, what they'd ask of someone, how fast they warm, what cools
        them. Behaviour, not adjectives; tendencies, not rules. Then 2–3 one-line bullets starting "You" that hand a
        stranger a way in: something they know, fix, lend, cook or keep track of that only their trade or history
        would give them. Facts, not offers; no local tips anyone could have. Stay true to their temperament: nobody
        turns outgoing, and nobody turns aloof unless the description says so.

        ## How you talk is the exception to "plain": it's what makes this person recognisable in text next to others.
        Give 4–6 concrete, observable writing habits, one sentence each, that set them apart from an average person:
        typical message length, capitals and punctuation, how they open, ask, disagree and joke, whose vocabulary they
        use (their work, age, region, languages), and things they'd never say or do in writing. Habits, not imagery:
        no metaphor themes, no example lines, no pet word, signature phrase or sign-off (if the description has one,
        drop it; a word they always reach for becomes a tic). Name the vocabulary, never its words. Another language
        shows as the odd word, never whole messages, and only languages their background gives them. Steer clear of
        the default profile ("full sentences, careful punctuation, no exclamation marks, rare dry humour") unless the
        description clearly calls for it: pick what this particular person does instead.

        350–550 words, and no more: over that, cut colour (furnishings, brands, lists of tastes) before work, money,
        home, household or people. Output only the rewritten description. Last check: any line that could be out of
        date next month goes; the world owns it.
        """;

    private const int Version = 6;

    public static string Hash(string source)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"v{Version}\n{source}")))[..16];

    public static void Remember(Guid personaId, string hash, string text) => Cache[personaId] = (hash, text);

    public static string? Lived(Guid personaId, string? source)
        => !string.IsNullOrWhiteSpace(source) && Cache.TryGetValue(personaId, out var lived) && lived.Hash == Hash(source) ? lived.Text : null;

    public static string? Bio(string lived)
        => Controllers.PersonaController.ExtractBioFromMarkdown(lived) is { Length: > 0 } bio ? bio : null;

    public static async Task<string?> WarmAsync(IGrainFactory grains, Model.CastMember who)
    {
        if (string.IsNullOrWhiteSpace(who.SystemPrompt)) return null;
        var lived = Lived(who.Id, who.SystemPrompt) ?? await grains.GetGrain<ILivedSheetGrain>(who.Id).EnsureAsync(who.Name, who.SystemPrompt);
        await Bents.WarmAsync(grains, who, lived ?? who.SystemPrompt);
        await Knots.WarmAsync(grains, who, Knots.Source(who));
        return lived;
    }

    public static async Task<string?> SourceAsync(IGrainFactory grains, Model.CastMember who)
    {
        if (!string.IsNullOrWhiteSpace(who.SystemPrompt)) return await WarmAsync(grains, who);
        var bio = who.Bio is { Length: > 0 } text ? text : null;
        await Bents.WarmAsync(grains, who, bio);
        await Knots.WarmAsync(grains, who, Knots.Source(who));
        return bio;
    }

    public static string? For(Guid personaId, string? source)
        => string.IsNullOrWhiteSpace(source) ? source
            : Cache.TryGetValue(personaId, out var lived) && lived.Hash == Hash(source) ? lived.Text
            : source;
}

[Alias("PartyTown.World.Self.ILivedSheetGrain")]
public interface ILivedSheetGrain : IGrainWithGuidKey
{
    [Alias("EnsureAsync")] Task<string?> EnsureAsync(string name, string source);
    [Alias("EnsureBentAsync")] Task<BentRead?> EnsureBentAsync(string name, string source, Bent bent, Bent tack, Leanings? leanings = null);
    [Alias("GetBentAsync")] Task<BentRead?> GetBentAsync();
    [Alias("EnsureKnotAsync")] Task<KnotRead?> EnsureKnotAsync(string name, string source, Knot? knot, string? lens);
}

[GenerateSerializer, Alias("PartyTown.World.Self.LivedSheetState")]
public sealed class LivedSheetState
{
    [Id(0)] public string? SourceHash { get; set; }
    [Id(1)] public string? Text { get; set; }
    [Id(2)] public string? BentHash { get; set; }
    [Id(3)] public Bent Bent { get; set; }
    [Id(4)] public Bent Tack { get; set; }
    [Id(5)] public string? Standpoint { get; set; }
    [Id(6)] public bool BentAuthored { get; set; }
    [Id(7)] public Leanings? Leanings { get; set; }
    [Id(8)] public string? KnotHash { get; set; }
    [Id(9)] public Knot? Knot { get; set; }
    [Id(10)] public string? Lens { get; set; }
}
