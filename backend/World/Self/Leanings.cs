using PartyTown.Model;

namespace PartyTown.World.Self;

public static class LeaningRules
{
    public const int Max = 100;
    public const int TackFloor = 30;
    public const int PlainFrom = 40;
    public const int FullOnFrom = 85;
    public const int Usual = 70;
    public const int UsualTack = 45;
    public const int Faint = 20;
    public const double KindaGain = 0.5;

    public static readonly Leanings None = new();

    public static int Of(this Leanings leanings, Bent bent) => bent switch
    {
        Bent.Normie => leanings.Normie,
        Bent.Empath => leanings.Empath,
        Bent.Psycho => leanings.Psycho,
        Bent.Schizo => leanings.Schizo,
        Bent.Narcissist => leanings.Narcissist,
        Bent.Autist => leanings.Autist,
        _ => 0,
    };

    public static Leanings With(this Leanings leanings, Bent bent, int value) => bent switch
    {
        Bent.Normie => leanings with { Normie = value },
        Bent.Empath => leanings with { Empath = value },
        Bent.Psycho => leanings with { Psycho = value },
        Bent.Schizo => leanings with { Schizo = value },
        Bent.Narcissist => leanings with { Narcissist = value },
        Bent.Autist => leanings with { Autist = value },
        _ => leanings,
    };

    public static Leanings Each(int value) => new()
    {
        Normie = value, Empath = value, Psycho = value, Schizo = value, Narcissist = value, Autist = value,
    };

    public static Leanings? Clean(Leanings? leanings)
    {
        if (leanings is null) return null;
        var clean = BentRules.All.Aggregate(None, (kept, bent) => kept.With(bent, Math.Clamp(leanings.Of(bent), 0, Max)));
        return clean == None ? null : clean;
    }

    public static Leanings From(Bent bent, Bent tack)
        => bent == Bent.Unset ? None : None.With(tack == bent ? Bent.Unset : tack, UsualTack).With(bent, Usual);

    public static IReadOnlyList<(Bent Bent, int Value)> Ranked(Leanings leanings)
        => BentRules.All.Select(bent => (bent, leanings.Of(bent))).OrderByDescending(l => l.Item2).ToList();

    public static (Bent Bent, Bent Tack) Build(Leanings? leanings)
    {
        if (leanings is null) return (Bent.Unset, Bent.Unset);
        var ranked = Ranked(leanings);
        if (ranked[0].Value <= 0) return (Bent.Unset, Bent.Unset);
        return (ranked[0].Bent, ranked[1].Value >= TackFloor ? ranked[1].Bent : Bent.Unset);
    }

    public static int Strength(Leanings? leanings) => leanings is null ? Usual : Ranked(leanings)[0].Value;

    public static BentDegree Degree(int strength)
        => strength >= FullOnFrom ? BentDegree.FullOn : strength >= PlainFrom ? BentDegree.Plain : BentDegree.Kinda;

    public static BentDegree Degree(Leanings? leanings) => Degree(Strength(leanings));

    public static double Gain(BentDegree degree) => degree == BentDegree.Kinda ? KindaGain : 1;

    public static string Prefix(BentDegree degree) => degree switch
    {
        BentDegree.Kinda => "Kinda ",
        BentDegree.FullOn => "Full-on ",
        _ => string.Empty,
    };

    public static IReadOnlyList<Bent> Fainter(Leanings? leanings, Bent bent, Bent tack)
        => leanings is null
            ? Array.Empty<Bent>()
            : Ranked(leanings).Where(l => l.Bent != bent && l.Bent != tack && l.Value >= Faint).Select(l => l.Bent).ToList();

    public static string Key(Leanings? leanings)
        => leanings is null ? string.Empty : $" [{string.Join(',', BentRules.All.Select(leanings.Of))}]";

    public static string Text(Leanings? leanings)
        => leanings is null || leanings == None
            ? "none"
            : string.Join(", ", Ranked(leanings).Where(l => l.Value > 0).Select(l => $"{BentRules.Key(l.Bent)} {l.Value}"));

    public static Leanings? Parse(string? text)
    {
        var leanings = None;
        foreach (var part in (text ?? string.Empty).Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var words = part.Split(new[] { ' ', ':', '=' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length != 2 || BentRules.Parse(words[0]) is var bent && bent == Bent.Unset || !int.TryParse(words[1], out var value))
                return null;
            leanings = leanings.With(bent, value);
        }
        return leanings;
    }
}
