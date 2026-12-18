namespace PartyTown.Model;

[GenerateSerializer, Alias(nameof(Knot))]
public sealed record class Knot
{
    [Id(0)] public string Sore { get; init; } = string.Empty;
    [Id(1)] public string Cover { get; init; } = string.Empty;
    [Id(2)] public string Want { get; init; } = string.Empty;

    public const int MaxLine = 320;
    public const int MaxLens = 200;

    public static Knot? Clean(Knot? knot)
    {
        if (knot is null) return null;
        var sore = Line(knot.Sore, MaxLine);
        if (sore is null) return null;
        return new Knot { Sore = sore, Cover = Line(knot.Cover, MaxLine) ?? string.Empty, Want = Line(knot.Want, MaxLine) ?? string.Empty };
    }

    public static string? CleanLens(string? lens) => Line(lens, MaxLens);

    public static string? Line(string? text, int max)
    {
        var line = string.Join(' ', (text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('"');
        if (line.Length == 0) return null;
        if (line.Length <= max) return line;
        var cut = line[..max];
        var end = cut.LastIndexOfAny(new[] { '.', '!', '?' });
        return end >= max / 2 ? cut[..(end + 1)] : cut.TrimEnd() + "…";
    }
}
