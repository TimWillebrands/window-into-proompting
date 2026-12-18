using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using PartyTown.Grains;
using PartyTown.Model;

namespace PartyTown.World.Self;

[GenerateSerializer, Alias("PartyTown.World.Self.KnotRead")]
public sealed record KnotRead(
    [property: Id(0)] Knot? Knot,
    [property: Id(1)] string? Lens,
    [property: Id(2)] bool KnotAuthored = false,
    [property: Id(3)] bool LensAuthored = false,
    [property: Id(4)] bool Distilled = false);

public static class KnotRules
{
    public const int StateClip = Knot.MaxLine;
    public const string None = "none";

    public static string First(string name) => BentRules.First(name);

    public static string State(string name, Knot knot)
    {
        var first = First(name);
        var lines = new List<string> { $"The sore place, as {first} would put it to themselves: {WorldStream.Clip(knot.Sore, StateClip)}" };
        if (knot.Cover.Length > 0) lines.Add($"What {first} does instead of feeling it: {WorldStream.Clip(knot.Cover, StateClip)}");
        if (knot.Want.Length > 0) lines.Add($"Under it: {WorldStream.Clip(knot.Want, StateClip)}");
        return string.Join("\n", lines);
    }

    public const string LensHeading = "## How you see things";

    public static string WithLens(string sheet, string? lens)
        => string.IsNullOrWhiteSpace(lens) || sheet.Contains(LensHeading, StringComparison.Ordinal)
            ? sheet
            : $"{sheet.TrimEnd()}\n\n{LensHeading}\n{lens.Trim()} It shows in what you notice and what you pick out, now and then; it's a way of seeing, not a way of decorating what you say.";

    private static readonly System.Text.RegularExpressions.Regex ToThem = new(@"\byou(r|rs|rself)?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex AboutTheSheet = new(@"\b(description|not mentioned|isn't mentioned|not stated)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string? Line(string? text, int max)
    {
        var line = Knot.Line(text, max);
        if (line is null || line.Equals(None, StringComparison.OrdinalIgnoreCase) || line.Length < 12) return null;
        if (!ToThem.IsMatch(line) || AboutTheSheet.IsMatch(line)) return null;
        return BentRules.HasLabel(line) ? null : line;
    }

    public const int QuoteMin = 24;

    private static readonly System.Text.RegularExpressions.Regex NotLetters = new(@"[^\p{L}\p{Nd}]+", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex Named = new(@"(?<![.!?:]\s)(?<!^)\b\p{Lu}\p{Ll}{2,}\b", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static string Flat(string text) => NotLetters.Replace(text.ToLowerInvariant(), " ").Trim();

    public const int QuoteRun = 6;

    public static bool Quoted(string? quote, string source)
    {
        var flat = Flat(quote ?? string.Empty);
        if (flat.Length < QuoteMin) return false;
        var known = $" {Flat(source)} ";
        if (known.Contains($" {flat} ", StringComparison.Ordinal)) return true;
        var words = flat.Split(' ');
        for (var i = 0; i + QuoteRun <= words.Length; i++)
            if (known.Contains($" {string.Join(' ', words, i, QuoteRun)} ", StringComparison.Ordinal)) return true;
        return false;
    }

    public static List<string> Unnamed(string line, string source)
    {
        var known = Flat(source).Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        bool Known(string word) => known.Contains(word) || known.Contains(word + "s") || (word.EndsWith('s') && known.Contains(word[..^1]));
        return Named.Matches(line).Select(m => m.Value).Distinct().Where(name => !Known(Flat(name))).ToList();
    }

    public static bool Grounded(Knot knot, string? quote, string source)
        => Quoted(quote, source) && new[] { knot.Sore, knot.Cover, knot.Want }.All(line => Unnamed(line, source).Count == 0);
}

public static class KnotPrompts
{
    public const int Version = 2;
    public static readonly string[] Fields = { "from", "sore", "cover", "want", "lens" };

    public const string Distill = """
        You read who someone is and say what they carry. Other parts of their world read it to tell when a moment
        presses on a sore place in this person, and whether they let it show or cover it. Write it to them, in the
        second person ("You…"), in plain words. Every line speaks to them as "you", also where the description
        calls them he, she, they or by their name.

        You add nothing. Every person, place, event and year in your lines is one the description states. No new
        relative, no death, quarrel, illness, move or missed occasion the description doesn't give, and no reason
        for anything that it doesn't give either. Many descriptions show nothing unsettled; then sore is "none",
        and that is a good answer.

        from: the one sentence of the description the sore rests on, copied word for word. "none" when sore is
        "none".
        sore: the one thing in their life that isn't settled and still hurts when it's touched: something the
        description says happened to them or that they did, or a way they live that the description itself says
        costs them, and what it left them believing about themselves. One or two sentences, at most 45 words.
        Never an errand, a deadline or a job problem. If the description shows no such thing, write "none".
        cover: what they do instead of feeling it, the thing other people actually see: the joke, the lecture, the
        busy helpfulness, going cold, taking charge, the performance. One sentence of behaviour the description
        shows.
        want: what they would want if they stopped covering, and don't let themselves ask for. One sentence.
        lens: how they see things: the frame their trade and history gave them for reading people and situations,
        what they notice first and what they liken things to. One sentence. A way of noticing, never a way of
        decorating speech, and no example phrases.

        No labels, no diagnoses, no clinical or internet words for a type of person, no archetype names, no advice,
        and nothing they would say out loud. Each line is only the thing itself: never a word about the
        description, about what it leaves out, or about how you got there.
        Output ONLY JSON: {"from": "...", "sore": "...", "cover": "...", "want": "...", "lens": "..."}
        """;

    public static KnotRead Read(JsonObject? json, Knot? authored, string? authoredLens, string? source = null)
    {
        var knot = authored;
        if (knot is null && KnotRules.Line(json?["sore"]?.ToString(), Knot.MaxLine) is { } sore)
        {
            knot = new Knot
            {
                Sore = sore,
                Cover = KnotRules.Line(json?["cover"]?.ToString(), Knot.MaxLine) ?? string.Empty,
                Want = KnotRules.Line(json?["want"]?.ToString(), Knot.MaxLine) ?? string.Empty,
            };
            if (source is not null && !KnotRules.Grounded(knot, json?["from"]?.ToString(), source)) knot = null;
        }
        var lens = authoredLens ?? KnotRules.Line(json?["lens"]?.ToString(), Knot.MaxLens);
        return new KnotRead(knot, lens, authored is not null, authoredLens is not null, Distilled: true);
    }
}

public static class Knots
{
    private sealed class Entry(string hash, KnotRead? read)
    {
        public readonly string Hash = hash;
        public volatile KnotRead? Read = read;
    }

    private static readonly ConcurrentDictionary<Guid, Entry> Cache = new();

    public static string Hash(string source, Knot? knot, string? lens)
        => LivedSheets.Hash($"knot v{KnotPrompts.Version}\n{knot?.Sore}|{knot?.Cover}|{knot?.Want}|{lens}\n{source}");

    public static KnotRead? Authored(Knot? knot, string? lens)
        => knot is null && lens is null ? null : new KnotRead(knot, lens, knot is not null, lens is not null);

    public static void Remember(Guid personaId, string hash, KnotRead read) => Cache[personaId] = new(hash, read);

    public static void Forget(Guid personaId) => Cache.TryRemove(personaId, out _);

    public static KnotRead? Of(Guid personaId) => Cache.TryGetValue(personaId, out var known) ? known.Read : null;

    public static KnotRead? Of(CastMember who)
    {
        if (who.DefaultDriver != DriverKind.LLM || who.Id == Narrator.PersonaId) return null;
        var (knot, lens) = (Knot.Clean(who.Knot), Knot.CleanLens(who.Lens));
        if (Of(who.Id) is { } known && (knot is null || known.Knot == knot) && (lens is null || known.Lens == lens)) return known;
        return Authored(knot, lens);
    }

    public static string? Lens(Guid personaId) => Of(personaId)?.Lens;

    public static Task<KnotRead?> EnsureKnownAsync(IGrainFactory grains, Persona p)
        => EnsureKnownAsync(grains, CastMember.Create(new PartyParticipant { Id = p.Id, Name = p.Name }, p));

    public static async Task<KnotRead?> EnsureKnownAsync(IGrainFactory grains, CastMember who)
    {
        if (who.DefaultDriver != DriverKind.LLM || who.Id == Narrator.PersonaId) return null;
        if (Of(who) is { Distilled: true } known) return known;
        await WarmAsync(grains, who, Source(who));
        return Of(who);
    }

    public const int SourceMax = 12_000;

    public static string? Source(CastMember who)
    {
        var parts = new[] { who.Bio, who.SystemPrompt }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()).ToList();
        if (parts.Count == 0) return null;
        var source = string.Join("\n\n", parts);
        return source.Length <= SourceMax ? source : source[..SourceMax];
    }

    public static async Task WarmAsync(IGrainFactory grains, CastMember who, string? source)
    {
        if (who.DefaultDriver != DriverKind.LLM || who.Id == Narrator.PersonaId || string.IsNullOrWhiteSpace(source)) return;
        var (knot, lens) = (Knot.Clean(who.Knot), Knot.CleanLens(who.Lens));
        var hash = Hash($"{who.Name}\n{source}", knot, lens);
        if (!Cache.TryGetValue(who.Id, out var slot) || slot.Hash != hash)
        {
            slot = new Entry(hash, Authored(knot, lens));
            Cache[who.Id] = slot;
        }
        if (slot.Read is { Distilled: true }) return;
        if (knot is not null && lens is not null)
        {
            slot.Read = new KnotRead(knot, lens, true, true, Distilled: true);
            return;
        }
        slot.Read = await grains.GetGrain<ILivedSheetGrain>(who.Id).EnsureKnotAsync(who.Name, source, knot, lens) ?? slot.Read;
    }
}
