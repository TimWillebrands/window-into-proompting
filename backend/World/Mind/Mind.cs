using System.Globalization;

namespace PartyTown.World.Mind;

[GenerateSerializer, Alias("PartyTown.World.Mind.MindEntry")]
public sealed record class MindEntry
{
    [Id(0)] public Guid Id { get; init; } = Guid.NewGuid();
    [Id(1)] public long Ts { get; init; }
    [Id(2)] public string Kind { get; init; } = string.Empty;
    [Id(3)] public string Text { get; init; } = string.Empty;
    [Id(4)] public string? Intent { get; init; }
    [Id(5)] public string? Heard { get; init; }
    [Id(6)] public Guid? RoomId { get; init; }
    [Id(7)] public string? Where { get; init; }
    [Id(8)] public string? Privy { get; init; }
    [Id(9)] public string? Action { get; init; }
    [Id(10)] public bool Declined { get; init; }
    [Id(11)] public string? Key { get; init; }
}

public static class MindKinds
{
    public const string Thought = "thought";
    public const string Mull = "mull";
    public const string Stock = "stock";
    public const string Aside = "aside";
    public const string Said = "said";
    public const string Deed = "deed";
    public const string Lived = "lived";
    public const string World = "world";
    public const string Body = "body";
    public const string Recalled = "recalled";
    public const string Stayed = "stayed";

    public static bool Own(string kind) => kind is Thought or Mull or Stock or Aside or Said;
}

[GenerateSerializer, Alias("PartyTown.World.Mind.MindOffer")]
public sealed record class MindOffer
{
    [Id(0)] public string Key { get; init; } = string.Empty;
    [Id(1)] public long At { get; init; }
}

[GenerateSerializer, Alias("PartyTown.World.Mind.MindState")]
public sealed class MindState
{
    [Id(0)] public List<MindEntry> Entries { get; set; } = new();
    [Id(1)] public string? Gist { get; set; }
    [Id(2)] public long GistAt { get; set; }
    [Id(3)] public long MulledAt { get; set; }
    [Id(4)] public int MullFruitless { get; set; }
    [Id(5)] public List<MindOffer> Offered { get; set; } = new();
    [Id(6)] public List<string> Seen { get; set; } = new();
    [Id(7)] public string? Body { get; set; }
    [Id(8)] public bool Seeded { get; set; }
    [Id(9)] public int Epoch { get; set; }
    [Id(10)] public long FoldedTo { get; set; }
}

[GenerateSerializer, Alias("PartyTown.World.Mind.MindSnapshot")]
public sealed record class MindSnapshot
{
    [Id(0)] public List<MindEntry> Entries { get; init; } = new();
    [Id(1)] public string? Gist { get; init; }
    [Id(2)] public long GistAt { get; init; }
    [Id(3)] public long MulledAt { get; init; }
    [Id(4)] public int MullFruitless { get; init; }
    [Id(5)] public List<MindOffer> Offered { get; init; } = new();
    [Id(6)] public bool Seeded { get; init; }
    [Id(7)] public int Epoch { get; init; }

    public static MindSnapshot Of(MindState state) => new()
    {
        Entries = state.Entries.ToList(),
        Gist = state.Gist,
        GistAt = state.GistAt,
        MulledAt = state.MulledAt,
        MullFruitless = state.MullFruitless,
        Offered = state.Offered.ToList(),
        Seeded = state.Seeded,
        Epoch = state.Epoch,
    };
}

public static class MindRules
{
    public const int MaxEntries = 120;
    public const int FoldAtRest = 50;
    public const int FoldAlways = 90;
    public const int Kept = 20;
    public const int OfferedKept = 40;
    public const int SeenKept = 60;
    public static readonly TimeSpan Stretch = TimeSpan.FromHours(4);
    public static readonly TimeSpan Horizon = TimeSpan.FromHours(12);
    public static readonly TimeSpan ElsewhereWithin = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan SaidSlack = TimeSpan.FromSeconds(5);
    public const string Sealed = "sealed";
    public const int ElsewhereExchanges = 3;
    public const int SpeechShown = 24;
    public const int LifeShown = 30;
    public const int MullShown = 40;
    public static readonly TimeSpan TailFor = TimeSpan.FromHours(3);
    public const int TailMax = 300;
    public static readonly TimeSpan FoldBudget = TimeSpan.FromSeconds(60);
    public const double FoldTemperature = 0.5;
    public const int GistWords = 120;

    public const int ThoughtMax = 400;
    public const int IntentMax = 300;
    public const int MullMax = 700;
    public const int SaidMax = 300;
    public const int HeardMax = 200;
    public const int DeedMax = 240;
    public const int OtherMax = 300;
    public const int GistMax = 900;

    public static int MaxFor(string kind) => kind switch
    {
        MindKinds.Thought => ThoughtMax,
        MindKinds.Mull => MullMax,
        MindKinds.Said => SaidMax,
        MindKinds.Deed => DeedMax,
        _ => OtherMax,
    };

    private static bool Paragraphs(string kind) => kind is MindKinds.Mull or MindKinds.Stock or MindKinds.Aside or MindKinds.Body;

    public static string Keep(string? text, int max)
    {
        var t = (text ?? string.Empty).ReplaceLineEndings("\n").Trim();
        return t.Length <= max ? t : t[..max].TrimEnd() + "…";
    }

    public static string ClipText(string kind, string? text)
        => Paragraphs(kind) ? Keep(text, MaxFor(kind)) : WorldStream.Clip(text, MaxFor(kind));

    public static string? ClipGist(string? gist) => string.IsNullOrWhiteSpace(gist) ? null : Keep(gist, GistMax);

    private static string? Optional(string? text, int max) => string.IsNullOrWhiteSpace(text) ? null : WorldStream.Clip(text, max);

    public static MindEntry Clip(MindEntry entry) => entry with
    {
        Text = ClipText(entry.Kind, entry.Text),
        Intent = Optional(entry.Intent, IntentMax),
        Heard = Optional(entry.Heard, HeardMax),
        Where = string.IsNullOrWhiteSpace(entry.Where) ? null : entry.Where.Trim(),
    };

    public static long? FoldUpTo(MindSnapshot mind, bool atRest, DateTimeOffset now)
    {
        var ts = mind.Entries.Select(e => e.Ts).Order().ToList();
        if (ts.Count == 0) return null;
        long? upTo = null;
        if (ts.Count >= FoldAlways || (atRest && ts.Count >= FoldAtRest)) upTo = ts[ts.Count - Kept - 1];
        if (atRest && StretchEnd(ts, now) is { } end) upTo = Math.Max(upTo ?? long.MinValue, end);
        return upTo;
    }

    private static long? StretchEnd(List<long> ts, DateTimeOffset now)
    {
        var gap = (long)Stretch.TotalMilliseconds;
        if (now.ToUnixTimeMilliseconds() - ts[^1] >= gap) return ts[^1];
        for (var i = ts.Count - 1; i > 0; i--)
            if (ts[i] - ts[i - 1] >= gap) return ts[i - 1];
        return null;
    }

    public static string PrivyOf(Guid roomId) => roomId.ToString("N");

    public static bool Visible(MindEntry entry, string? audience) => entry.Privy is null || (entry.Privy != Sealed && entry.Privy == audience);

    public static bool Recent(MindEntry entry, DateTimeOffset now) => now.ToUnixTimeMilliseconds() - entry.Ts <= (long)Horizon.TotalMilliseconds;

    public static List<MindEntry> Shown(MindSnapshot mind, string? audience, int count, DateTimeOffset now)
        => mind.Entries.Where(e => Visible(e, audience) && Recent(e, now)).OrderBy(e => e.Ts).TakeLast(count).ToList();

    public static string At(long ts, DateTimeOffset now)
    {
        var at = DateTimeOffset.FromUnixTimeMilliseconds(ts).ToLocalTime();
        return at.ToString(at.Date == now.ToLocalTime().Date ? "HH:mm" : "ddd HH:mm", CultureInfo.InvariantCulture);
    }

    public static string FoldBrief(string identity) => $"""
{identity}

You've come to a stop, and the last stretch is about to slip away from you. Before it does, look back over it and write down for yourself what stays with you: what happened that mattered, what you made of it, and what is still open. Write it in the first person, in plain words, as one short paragraph of at most {GistWords} words. Leave out what didn't matter. Don't plan what comes next and don't address anyone: this is for you alone.
""";

    public static string FoldMaterial(string? gist, IEnumerable<MindEntry> entries, DateTimeOffset now)
    {
        var earlier = string.IsNullOrWhiteSpace(gist) ? string.Empty : $"Earlier, as it had stayed with you: {gist.Trim()}\n\n";
        return $"{earlier}# The last stretch, oldest first\n{MindView.Reported(entries, now)}";
    }
}

public static class MindEntries
{
    public static MindEntry Thought(string thought, string? intent, string? privy, bool declined, long ts, Guid? roomId = null, string? where = null)
        => new() { Kind = MindKinds.Thought, Text = thought, Intent = intent, Privy = privy, Declined = declined, Ts = ts, RoomId = roomId, Where = where };

    public static MindEntry Deed(WorldActivity activity, string? privy)
        => new() { Kind = MindKinds.Deed, Text = activity.Summary, Action = activity.Action, Ts = activity.Ts, Key = activity.Id.ToString("N"), Privy = privy };

    public static MindEntry Said(Guid roomId, string? where, string line, string? heard, string? privy, long ts)
        => new() { Kind = MindKinds.Said, RoomId = roomId, Where = where, Text = line, Heard = heard, Privy = privy, Ts = ts };

    public static MindEntry Aside(Guid roomId, string? where, string text, string? privy, long ts)
        => new() { Kind = MindKinds.Aside, RoomId = roomId, Where = where, Text = text, Privy = privy, Ts = ts };

    public static MindEntry Recalled(Guid roomId, string snippet, string? privy, long ts)
        => new() { Kind = MindKinds.Recalled, RoomId = roomId, Text = snippet, Privy = privy, Ts = ts };

    public static MindEntry Stayed(Guid roomId, string? where, string text, string? privy, long ts, string key)
        => new() { Kind = MindKinds.Stayed, RoomId = roomId, Where = where, Text = text, Privy = privy, Ts = ts, Key = key };

    public static MindEntry Mull(string text, long ts) => new() { Kind = MindKinds.Mull, Text = text, Ts = ts };

    public static MindEntry Stock(string upshot, long ts) => new() { Kind = MindKinds.Stock, Text = upshot, Ts = ts };

    public static MindEntry Body(string text, long ts) => new() { Kind = MindKinds.Body, Text = text, Ts = ts };

    public static MindEntry World(string text, long ts, string key) => new() { Kind = MindKinds.World, Text = text, Ts = ts, Key = key };

    public static MindEntry Lived(string text, long ts, string key) => new() { Kind = MindKinds.Lived, Text = text, Ts = ts, Key = key };
}
