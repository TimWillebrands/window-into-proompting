using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using PartyTown.Grains;
using PartyTown.Model;

namespace PartyTown.World.Self;

public readonly record struct BentAxes(double Regard, double Feeling, double Focus);

public readonly record struct SocialContext(bool Attended = false, bool Tense = false, bool Warm = false,
    bool Noisy = false, bool Direct = false, bool Skilled = false, bool Ideas = false);

[GenerateSerializer, Alias("PartyTown.World.Self.BentRead")]
public sealed record BentRead(
    [property: Id(0)] Bent Bent,
    [property: Id(1)] Bent Tack,
    [property: Id(2)] string Standpoint,
    [property: Id(3)] bool Authored,
    [property: Id(4)] bool Distilled = false,
    [property: Id(5)] Leanings? Leanings = null)
{
    public BentDegree Degree => LeaningRules.Degree(Leanings);

    public BentAxes Axes => BentRules.Axes(Bent, Tack, Degree);
}

public static class BentRules
{
    public const int StandpointMin = 40;
    public const int StandpointMax = 420;

    public static readonly Bent[] All = { Bent.Normie, Bent.Empath, Bent.Psycho, Bent.Schizo, Bent.Narcissist, Bent.Autist };

    private static readonly string[] Labels =
    {
        "empath", "narciss", "psychopath", "psycho ", "sociopath", "schizo", "autis", "normie", "neurotypical", "neurodiver",
        "antisocial", "histrionic", "borderline", "personality disorder", "spectrum",
    };

    public static BentAxes Axes(Bent bent) => bent switch
    {
        Bent.Empath => new(1, 1, 0),
        Bent.Psycho => new(-1, -1, 0),
        Bent.Schizo => new(1, -1, -0.6),
        Bent.Narcissist => new(-1, 1, 0),
        Bent.Autist => new(0, 0, 1),
        _ => default,
    };

    public static BentAxes Axes(Bent bent, Bent tack) => Axes(bent, tack, BentDegree.Plain);

    public static BentAxes Axes(Bent bent, Bent tack, BentDegree degree)
    {
        var gain = LeaningRules.Gain(degree);
        var own = Axes(bent);
        var scaled = new BentAxes(own.Regard * gain, own.Feeling * gain, own.Focus * gain);
        return bent != Bent.Unset && tack == Bent.Autist ? scaled with { Focus = Math.Max(scaled.Focus, 0.5) } : scaled;
    }

    public static double CrossGrainEffort(Bent bent, Bent tack)
    {
        if (bent == Bent.Unset || tack == Bent.Unset || bent == tack) return 0;
        var a = Axes(bent);
        var b = Axes(tack);
        var opposition = Math.Max(0, -a.Regard * b.Regard - a.Feeling * b.Feeling);
        var attention = (bent == Bent.Autist && tack == Bent.Narcissist) || (bent == Bent.Narcissist && tack == Bent.Autist);
        return 0.1 + (attention ? 0.2 : 0.1 * opposition);
    }

    public static double Fed(BentAxes a) => Math.Max(0, a.Feeling) * Math.Max(0, -a.Regard);

    public static double Apart(BentAxes a) => Math.Max(0, -a.Feeling) * Math.Max(0, a.Regard);

    public static double Inward(BentAxes a) => Math.Max(a.Focus, Apart(a));

    public static double ChoiceTemperature(double usual, BentAxes a) => usual * Math.Pow(2, -0.35 * Math.Clamp(a.Focus, -1, 1));

    public static double MullTemperature(double usual, BentAxes a) => Math.Clamp(usual - 0.15 * a.Focus, 0.6, 1.0);

    public static double SameAt(double usual, BentAxes a) => Math.Clamp(usual + 0.1 * a.Focus, 0.45, 0.75);

    public const double WearLeast = 0.5;
    public const double WearMost = 1.6;

    public static double Wear(BentAxes a, SocialContext room = default, double effort = 0)
    {
        var attention = Fed(a) * (room.Attended ? -0.4 : 0.25);
        var contagion = Math.Max(0, a.Regard) * Math.Max(0, a.Feeling) * (room.Tense ? 0.3 : room.Warm ? -0.15 : 0);
        var focus = Math.Max(0, a.Focus) * (room.Skilled ? -0.2 : room.Noisy ? 0.4 : room.Direct ? -0.1 : 0.2);
        var routine = Apart(a) * (room.Ideas ? -0.15 : 0.3);
        return Math.Clamp(1 + attention + contagion + focus + routine + effort, WearLeast, WearMost);
    }

    public static double Stamina(BentAxes a) => (WearMost - Wear(a)) / (WearMost - WearLeast);

    public static string Key(Bent bent) => bent == Bent.Unset ? "none" : bent.ToString().ToLowerInvariant();

    public static Bent Parse(string? text)
    {
        var t = (text ?? string.Empty).Trim().Trim('"', '.', '`').ToLowerInvariant();
        if (t.Length == 0) return Bent.Unset;
        if (t.StartsWith("norm", StringComparison.Ordinal) || t.StartsWith("neurotyp", StringComparison.Ordinal)) return Bent.Normie;
        if (t.StartsWith("empath", StringComparison.Ordinal)) return Bent.Empath;
        if (t.StartsWith("psycho", StringComparison.Ordinal) || t.StartsWith("sociopath", StringComparison.Ordinal)) return Bent.Psycho;
        if (t.StartsWith("schizo", StringComparison.Ordinal)) return Bent.Schizo;
        if (t.StartsWith("narciss", StringComparison.Ordinal)) return Bent.Narcissist;
        if (t.StartsWith("autis", StringComparison.Ordinal)) return Bent.Autist;
        return Bent.Unset;
    }

    public static string Lean(Bent bent) => bent switch
    {
        Bent.Empath => "takes on the mood of whoever they're with; someone near them hurting stays with them, and a room that's getting on lifts them",
        Bent.Psycho => "is hard to move; other people's feelings and opinions leave them cold, getting what they came for lifts them, and being thwarted sours them",
        Bent.Schizo => "watches people from a little way off; approval and slights pass them by, a new idea or an odd connection lifts them, and routine small talk wears on them",
        Bent.Narcissist => "needs to be noticed; praise and attention lift them, being passed over or outshone stings, and how others are doing matters mostly as it reflects on them",
        Bent.Autist => "is at ease when things are exact and go as expected and when they can go deep on what they know; vagueness, hints and teasing wear on them, and they take what people say at face value",
        _ => "wants things easy and usual; a friendly chat where nobody makes a scene lifts them, and anything intense, odd or awkward they'd rather be without",
    };

    public static string Learned(Bent tack) => tack switch
    {
        Bent.Normie => "keep it ordinary around people: the usual things to say, said at the usual moments",
        Bent.Empath => "look out for how others are doing: it doesn't come by itself, so they work it out and act on it",
        Bent.Psycho => "go after what they want without minding who's in the way, when it matters enough",
        Bent.Schizo => "step back and look at things from outside, and follow an odd idea where it goes",
        Bent.Narcissist => "put themselves forward and hold the room's eyes",
        Bent.Autist => "go at things by system: lists, rules and exact terms, for people too",
        _ => string.Empty,
    };

    public static string Standpoint(string name, Bent bent, Bent tack, BentDegree degree = BentDegree.Plain)
    {
        var n = First(name);
        var own = (bent, degree) switch
        {
            (Bent.Normie, BentDegree.FullOn) => $"{n} needs things normal: the usual talk at the usual moments lifts them, and anything intense, odd or out of line really bothers {n}, enough that they push to get things back to ordinary.",
            _ => Own(n, bent),
        };
        var much = degree switch
        {
            BentDegree.Kinda => $" With {n} this is slight: most days it hardly shows.",
            BentDegree.FullOn when bent != Bent.Normie => $" With {n} this is strong, far more than with most people, and it shows every day.",
            _ => string.Empty,
        };
        own += much;
        return tack == Bent.Unset || tack == bent ? own : $"{own} When it counts, {n} has taught themselves to {Learned(tack)}, though switching gears takes effort.";
    }

    private static string Own(string n, Bent bent)
        => bent switch
        {
            Bent.Empath => $"{n} takes on the mood of whoever they're with: someone near them hurting stays with {n}, and a room that's getting on lifts them.",
            Bent.Psycho => $"{n} is hard to move: other people's feelings and what they think of {n} leave them cold. Getting what they came for lifts {n}; being thwarted sours them.",
            Bent.Schizo => $"{n} watches people from a little way off: approval and slights mostly pass them by. A new idea or an odd connection lifts them; routine small talk wears on them.",
            Bent.Narcissist => $"{n} needs to be noticed: praise and attention lift them, being passed over or outshone stings, and how others are doing matters to {n} mostly as it reflects on them.",
            Bent.Autist => $"{n} is at ease when things are exact and go as expected, and when they get to go deep on what they know. Vagueness, hints and teasing wear on them; they take what people say at face value.",
            _ => $"{n} likes things easy and usual: a friendly chat where nobody makes a scene lifts them, and anything intense, odd or awkward they'd rather be without.",
        };

    public static string First(string name) => name.Trim().Split(' ')[0];

    public static string? Clean(string? standpoint)
    {
        var t = string.Join(' ', (standpoint ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('"');
        if (t.Length < StandpointMin) return null;
        if (HasLabel(t)) return null;
        return WorldStream.Clip(t, StandpointMax);
    }

    public static bool HasLabel(string text)
        => Labels.Any(label => text.Contains(label.TrimEnd(), StringComparison.OrdinalIgnoreCase));

    public static string State(string name, string standpoint) => $"What gets to {First(name)}: {standpoint.Trim()}";

    public static string? State(string name, BentRead? read) => read is null ? null : State(name, read.Standpoint);

    public static double Often(Bent bent) => bent switch
    {
        Bent.Normie => 3,
        Bent.Empath or Bent.Autist => 2,
        Bent.Schizo => 1.5,
        _ => 1,
    };

    public const double NoTack = 0.5;

    public static double Workable(Bent bent, Bent tack) => BentBuilds.Weight(BentBuilds.Grade(bent, tack));

    public static (Bent Bent, Bent Tack) Draw(Random random, IEnumerable<Bent> taken)
    {
        var counts = taken.Where(b => b != Bent.Unset).GroupBy(b => b).ToDictionary(g => g.Key, g => g.Count());
        var bent = Pick(random, All.Select(b => (b, Often(b) / (1 + counts.GetValueOrDefault(b)))));
        if (random.NextDouble() < NoTack) return (bent, Bent.Unset);
        return (bent, Pick(random, All.Where(b => b != bent).Select(b => (b, Workable(bent, b)))));
    }

    private static Bent Pick(Random random, IEnumerable<(Bent Bent, double Weight)> weighted)
    {
        var list = weighted.ToList();
        var roll = random.NextDouble() * list.Sum(w => w.Weight);
        foreach (var (bent, weight) in list)
        {
            roll -= weight;
            if (roll <= 0) return bent;
        }
        return list[^1].Bent;
    }

    public static string Brief(Bent bent, Bent tack)
    {
        var line = $"- What gets to them: {Lean(bent)}";
        return tack == Bent.Unset || tack == bent ? line : $"{line}\n- Taught themselves, and it still takes effort: to {Learned(tack)}";
    }
}

public static class BentPrompts
{
    public const int Version = 2;

    private static string Much(BentDegree degree) => degree switch
    {
        BentDegree.Kinda => ", and only slightly: they are close to how most people are",
        BentDegree.FullOn => ", and far more than most people: it shows every day",
        _ => string.Empty,
    };

    public static string Distill(Bent bent, Bent tack, Leanings? leanings = null)
    {
        var fainter = LeaningRules.Fainter(leanings, bent, tack);
        var colour = fainter.Count == 0 ? string.Empty : $" Fainter in them, as a colour only: {string.Join(", ", fainter.Select(BentRules.Key))}.";
        var much = leanings is null ? string.Empty : " How far they lean decides how hard things hit: say it in how much, never with a number.";
        var leans = string.Join("\n", BentRules.All.Select(b => $"- {BentRules.Key(b)}: {BentRules.Lean(b)}"));
        var which = bent == Bent.Unset
            ? """
              bent: the one of the six this person leans most, read off what they do and not off their job or how kindly
              the description is written. Most people are normie; pick another only where the description shows it.
              Leaning toward their own gain, or needing to be noticed, is as common as caring.
              tack: a second of the six they have taught themselves on top of their bent: a way of going at things they
              worked at, that doesn't come by itself. Most people have none.
              """
            : $"""
              This person's bent is given: {BentRules.Key(bent)}{Much(LeaningRules.Degree(leanings))}.{(tack == Bent.Unset || tack == bent ? string.Empty : $" On top of it they taught themselves the way of {BentRules.Key(tack)}: to {BentRules.Learned(tack)}.")}{colour}
              Write from that and repeat bent and tack as given.{much}
              """;
        return $$"""
            You read who someone is and say what gets to them. Other systems read it to judge how a moment lands with this
            person: what lifts their mood, what stings, what they keep thinking about afterwards. The person never reads it.

            People lean one of six ways:
            {{leans}}

            {{which}}

            standpoint: two sentences, at most 55 words, third person, by first name. What lifts them, what stings or wears
            on them, and whose troubles reach them, in their own particulars: their work, their people, what they care
            about. For a tack, add a short sentence on when they switch to that learned way and what it costs them.
            What hits them first still hits just as hard.
            What moves them, not what they're like: no adjectives for their character, no advice, nothing they would say.
            Never name a bent or a type, and use no clinical or internet word for one (empath, narcissist, psychopath,
            schizoid, autistic, neurotypical, normie): say what happens instead.
            Output ONLY JSON: {"bent": "...", "tack": "... or none", "standpoint": "..."}
            """;
    }

    public static BentRead? Read(JsonObject? json, string name, Bent bent, Bent tack, Leanings? leanings = null)
    {
        if (json is null) return null;
        var authored = bent != Bent.Unset;
        var read = authored ? bent : BentRules.Parse(json["bent"]?.ToString());
        if (read == Bent.Unset) return null;
        var learned = authored ? tack : BentRules.Parse(json["tack"]?.ToString());
        if (learned == read) learned = Bent.Unset;
        var written = BentRules.Clean(json["standpoint"]?.ToString());
        var kept = authored ? leanings : null;
        return new BentRead(read, learned, written ?? BentRules.Standpoint(name, read, learned, LeaningRules.Degree(kept)), authored, Distilled: true, kept);
    }
}

public static class Bents
{
    private sealed class Entry(string hash, BentRead? read)
    {
        public readonly string Hash = hash;
        public volatile BentRead? Read = read;
    }

    private static readonly ConcurrentDictionary<Guid, Entry> Cache = new();

    public static string Hash(string source, Bent bent, Bent tack, Leanings? leanings = null)
        => LivedSheets.Hash($"bent v{BentPrompts.Version}\n{bent}>{tack}{LeaningRules.Key(leanings)}\n{source}");

    public static BentRead Authored(string name, Bent bent, Bent tack, Leanings? leanings)
        => new(bent, tack, BentRules.Standpoint(name, bent, tack, LeaningRules.Degree(leanings)), Authored: true, Leanings: leanings);

    public static void Remember(Guid personaId, string hash, BentRead read) => Cache[personaId] = new(hash, read);

    public static void Forget(Guid personaId) => Cache.TryRemove(personaId, out _);

    public static BentRead? Of(Guid personaId) => Cache.TryGetValue(personaId, out var known) ? known.Read : null;

    public static BentRead? Of(CastMember who)
    {
        if (who.DefaultDriver != DriverKind.LLM || who.Id == Narrator.PersonaId) return null;
        if (Of(who.Id) is { } known && (who.Bent == Bent.Unset
            ? !known.Authored
            : known.Authored && known.Bent == who.Bent && known.Tack == Tack(who) && known.Leanings == LeaningsOf(who)))
            return known;
        return who.Bent == Bent.Unset ? null : Authored(who.Name, who.Bent, Tack(who), LeaningsOf(who));
    }

    private static Leanings? LeaningsOf(CastMember who) => who.Bent == Bent.Unset ? null : who.Leanings;

    private static Bent Tack(CastMember who) => who.Bent == Bent.Unset || who.Tack == who.Bent ? Bent.Unset : who.Tack;

    public static Task<BentRead?> EnsureKnownAsync(IGrainFactory grains, Persona p)
        => EnsureKnownAsync(grains, CastMember.Create(new PartyParticipant { Id = p.Id, Name = p.Name }, p));

    public static async Task<BentRead?> EnsureKnownAsync(IGrainFactory grains, Guid id)
    {
        if (id == Narrator.PersonaId) return null;
        if (Of(id) is { Distilled: true } known) return known;
        return await EnsureKnownAsync(grains, await grains.GetGrain<IPersonaGrain>(id).GetPersona());
    }

    public static async Task<BentRead?> EnsureKnownAsync(IGrainFactory grains, CastMember who)
    {
        if (who.DefaultDriver != DriverKind.LLM || who.Id == Narrator.PersonaId) return null;
        if (Of(who) is { Distilled: true } known) return known;
        var source = string.IsNullOrWhiteSpace(who.SystemPrompt) ? who.Bio : LivedSheets.Lived(who.Id, who.SystemPrompt) ?? who.SystemPrompt;
        await WarmAsync(grains, who, source);
        return Of(who);
    }

    public static string? Standpoint(Guid personaId) => Of(personaId)?.Standpoint;

    public static BentAxes Axes(Guid personaId) => Of(personaId)?.Axes ?? default;

    public static BentAxes Axes(CastMember who) => Of(who)?.Axes ?? default;

    public static string? State(Guid personaId, string name) => BentRules.State(name, Of(personaId));

    public static async Task WarmAsync(IGrainFactory grains, CastMember who, string? source)
    {
        if (who.DefaultDriver != DriverKind.LLM || who.Id == Narrator.PersonaId || string.IsNullOrWhiteSpace(source)) return;
        var hash = Hash($"{who.Name}\n{source}", who.Bent, Tack(who), LeaningsOf(who));
        if (!Cache.TryGetValue(who.Id, out var slot) || slot.Hash != hash)
        {
            slot = new Entry(hash, who.Bent == Bent.Unset ? null : Authored(who.Name, who.Bent, Tack(who), LeaningsOf(who)));
            Cache[who.Id] = slot;
        }
        if (slot.Read is { Distilled: true }) return;
        slot.Read = await grains.GetGrain<ILivedSheetGrain>(who.Id).EnsureBentAsync(who.Name, source, who.Bent, Tack(who), LeaningsOf(who));
    }
}
