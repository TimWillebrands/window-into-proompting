using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using PartyTown.Model;

namespace PartyTown.World.Self;

public readonly record struct BentAxes(double Regard, double Feeling, double Focus);

[GenerateSerializer, Alias("PartyTown.World.Self.BentRead")]
public sealed record BentRead(
    [property: Id(0)] Bent Bent,
    [property: Id(1)] Bent Tack,
    [property: Id(2)] string Standpoint,
    [property: Id(3)] bool Authored,
    [property: Id(4)] bool Distilled = false);

public static class BentRules
{
    public const double TackWeight = 0.4;
    public const double Sharpen = 1.3;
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

    public static BentAxes Axes(Bent bent, Bent tack)
    {
        var own = Axes(bent);
        if (bent == Bent.Unset || tack == Bent.Unset || tack == bent) return own;
        if (tack == Bent.Autist)
            return new(Math.Clamp(own.Regard * Sharpen, -1, 1), Math.Clamp(own.Feeling * Sharpen, -1, 1), Math.Max(own.Focus, 0.5));
        var learned = Axes(tack);
        return new(Lerp(own.Regard, learned.Regard), Lerp(own.Feeling, learned.Feeling), Lerp(own.Focus, learned.Focus));
    }

    private static double Lerp(double from, double to) => from + (to - from) * TackWeight;

    public static double Fed(BentAxes a) => Math.Max(0, a.Feeling) * Math.Max(0, -a.Regard);

    public static double Apart(BentAxes a) => Math.Max(0, -a.Feeling) * Math.Max(0, a.Regard);

    public static double ChoiceTemperature(double usual, BentAxes a) => usual * Math.Pow(2, -0.35 * Math.Clamp(a.Focus, -1, 1));

    public static double MullTemperature(double usual, BentAxes a) => Math.Clamp(usual - 0.15 * a.Focus, 0.6, 1.0);

    public static double SameAt(double usual, BentAxes a) => Math.Clamp(usual + 0.1 * a.Focus, 0.45, 0.75);

    public const double WearLeast = 0.5;
    public const double WearMost = 1.6;

    public static double Wear(BentAxes a) => Math.Clamp(1 - 0.4 * Fed(a) + 0.3 * Apart(a) + 0.2 * Math.Max(0, a.Focus), WearLeast, WearMost);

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

    public static string Standpoint(string name, Bent bent, Bent tack)
    {
        var n = First(name);
        var own = bent switch
        {
            Bent.Empath => $"{n} takes on the mood of whoever they're with: someone near them hurting stays with {n}, and a room that's getting on lifts them.",
            Bent.Psycho => $"{n} is hard to move: other people's feelings and what they think of {n} leave them cold. Getting what they came for lifts {n}; being thwarted sours them.",
            Bent.Schizo => $"{n} watches people from a little way off: approval and slights mostly pass them by. A new idea or an odd connection lifts them; routine small talk wears on them.",
            Bent.Narcissist => $"{n} needs to be noticed: praise and attention lift them, being passed over or outshone stings, and how others are doing matters to {n} mostly as it reflects on them.",
            Bent.Autist => $"{n} is at ease when things are exact and go as expected, and when they get to go deep on what they know. Vagueness, hints and teasing wear on them; they take what people say at face value.",
            _ => $"{n} likes things easy and usual: a friendly chat where nobody makes a scene lifts them, and anything intense, odd or awkward they'd rather be without.",
        };
        return tack == Bent.Unset || tack == bent ? own : $"{own} {n} has also taught themselves to {Learned(tack)}.";
    }

    public static string? LearnedNote(string name, Bent tack)
        => tack == Bent.Unset
            ? null
            : $"Something {First(name)} taught themselves and still has to work at: to {Learned(tack)}. One of the things they know how to do is this, in their own particulars.";

    public static string First(string name) => name.Trim().Split(' ')[0];

    public static string? Clean(string? standpoint)
    {
        var t = string.Join(' ', (standpoint ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('"');
        if (t.Length < StandpointMin) return null;
        var lower = t.ToLowerInvariant() + " ";
        if (Labels.Any(l => lower.Contains(l, StringComparison.Ordinal))) return null;
        return WorldStream.Clip(t, StandpointMax);
    }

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
    public const int Version = 1;

    public static string Distill(Bent bent, Bent tack)
    {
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
              This person's bent is given: {BentRules.Key(bent)}.{(tack == Bent.Unset || tack == bent ? string.Empty : $" On top of it they taught themselves the way of {BentRules.Key(tack)}: to {BentRules.Learned(tack)}.")}
              Write from that and repeat it as given.
              """;
        return $$"""
            You read who someone is and say what gets to them. Other systems read it to judge how a moment lands with this
            person: what lifts their mood, what stings, what they keep thinking about afterwards. The person never reads it.

            People lean one of six ways:
            {{leans}}

            {{which}}

            standpoint: two sentences, at most 55 words, third person, by first name. What lifts them, what stings or wears
            on them, and whose troubles reach them, in their own particulars: their work, their people, what they care
            about. If they have a tack, a third short sentence on how that learned way shows and that it takes them effort.
            What moves them, not what they're like: no adjectives for their character, no advice, nothing they would say.
            Never name a bent or a type, and use no clinical or internet word for one (empath, narcissist, psychopath,
            schizoid, autistic, neurotypical, normie): say what happens instead.
            Output ONLY JSON: {"bent": "...", "tack": "... or none", "standpoint": "..."}
            """;
    }

    public static BentRead? Read(JsonObject? json, string name, Bent bent, Bent tack)
    {
        if (json is null) return null;
        var authored = bent != Bent.Unset;
        var read = authored ? bent : BentRules.Parse(json["bent"]?.ToString());
        if (read == Bent.Unset) return null;
        var learned = authored ? tack : BentRules.Parse(json["tack"]?.ToString());
        if (learned == read) learned = Bent.Unset;
        var written = BentRules.Clean(json["standpoint"]?.ToString());
        return new BentRead(read, learned, written ?? BentRules.Standpoint(name, read, learned), authored, Distilled: true);
    }
}

public static class Bents
{
    private static readonly ConcurrentDictionary<Guid, (string Hash, BentRead Read)> Cache = new();

    public static string Hash(string source, Bent bent, Bent tack)
        => LivedSheets.Hash($"bent v{BentPrompts.Version}\n{bent}>{tack}\n{source}");

    public static void Remember(Guid personaId, string hash, BentRead read) => Cache[personaId] = (hash, read);

    public static void Forget(Guid personaId) => Cache.TryRemove(personaId, out _);

    public static BentRead? Of(Guid personaId) => Cache.TryGetValue(personaId, out var known) ? known.Read : null;

    public static BentRead? Of(CastMember who)
    {
        if (who.DefaultDriver != DriverKind.LLM) return null;
        if (Cache.TryGetValue(who.Id, out var known) && (who.Bent == Bent.Unset || (known.Read.Bent == who.Bent && known.Read.Tack == Tack(who))))
            return known.Read;
        return who.Bent == Bent.Unset ? null : new BentRead(who.Bent, Tack(who), BentRules.Standpoint(who.Name, who.Bent, Tack(who)), Authored: true);
    }

    private static Bent Tack(CastMember who) => who.Tack == who.Bent ? Bent.Unset : who.Tack;

    public static string? Standpoint(Guid personaId) => Of(personaId)?.Standpoint;

    public static BentAxes Axes(Guid personaId) => Of(personaId) is { } read ? BentRules.Axes(read.Bent, read.Tack) : default;

    public static BentAxes Axes(CastMember who) => Of(who) is { } read ? BentRules.Axes(read.Bent, read.Tack) : default;

    public static string? State(Guid personaId, string name) => BentRules.State(name, Of(personaId));

    public static async Task WarmAsync(IGrainFactory grains, CastMember who, string? source)
    {
        if (who.DefaultDriver != DriverKind.LLM || string.IsNullOrWhiteSpace(source)) return;
        var hash = Hash(source, who.Bent, Tack(who));
        if (Cache.TryGetValue(who.Id, out var known) && known.Hash == hash && known.Read.Distilled) return;
        await grains.GetGrain<ILivedSheetGrain>(who.Id).EnsureBentAsync(who.Name, source, who.Bent, Tack(who));
    }
}
