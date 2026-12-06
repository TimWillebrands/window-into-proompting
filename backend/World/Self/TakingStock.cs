using System.Text.RegularExpressions;
using PartyTown.Services.SystemOne;

namespace PartyTown.World.Self;

public static class Grip
{
    public const string Key = "grip";

    public static SystemOneQuestion Question(string name)
        => new NoulQuestion($"{name} keeps doing the same thing and it isn't getting them anywhere.");

    public static double FromLoss(double stuck) => 1 - Math.Clamp(stuck, 0, 1);
}

public static partial class TakingStock
{
    public const string Action = "stock";
    public const string Summary = "stopped to think things over";
    public const int MinLived = 3;
    public static readonly TimeSpan Window = TimeSpan.FromHours(3);
    public static readonly TimeSpan LongestWindow = TimeSpan.FromHours(12);
    public static readonly TimeSpan NotesFor = TimeSpan.FromHours(2);
    public static readonly TimeSpan UpshotFor = TimeSpan.FromHours(8);
    public static readonly TimeSpan Day = TimeSpan.FromHours(24);
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(60);
    public const int MaxDeeds = 15;
    public const int NotesMax = 1500;
    public const int UpshotMax = 240;
    public const int ThoughtMax = 300;
    public const int SentenceFrom = 20;
    public const double Temperature = 0.7;
    public const double Logged = 0.05;
    public const double SameAt = 0.6;
    public const string SameKey = "same";
    public const double SameFrom = 0.5;
    public const int Kept = 5;
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(3);
    public static readonly TimeSpan SameBudget = TimeSpan.FromSeconds(10);
    private const string So = "So:";

    public sealed record Stock(string? Notes, string? Upshot, string? Again = null)
    {
        public bool Nothing => Notes is null;
    }

    public static TimeSpan WindowAfter(int fruitless)
        => TimeSpan.FromMilliseconds(Math.Min(Window.TotalMilliseconds * Math.Pow(2, Math.Max(0, fruitless)), LongestWindow.TotalMilliseconds));

    public static double Ripe(TimeSpan since, int fruitless) => Math.Clamp(since / WindowAfter(fruitless), 0, 1);

    public static double Chance(double grip, double ripe)
    {
        var loss = 1 - Math.Clamp(grip, 0, 1);
        return loss * loss * ripe * ripe;
    }

    public const int Pressing = 3;

    public static bool May(bool lookedAlready, string? nudge, string? distress, double ripe, IEnumerable<Apps.Affordance> seated)
        => !lookedAlready && string.IsNullOrWhiteSpace(nudge) && distress is null && ripe > 0 && !seated.Any(a => a.Priority >= Pressing && a.Meets is null);

    public static bool Counts(WorldActivity a)
        => a.Action is not ("fizzle" or "error" or Desires.Lack.Action or OwnHappenings.Action or Action or Mind.Mulling.Action);

    public static long From(long stockAt, DateTimeOffset now)
        => stockAt > 0 ? stockAt : (now - Day).ToUnixTimeMilliseconds();

    public static List<WorldActivity> Since(IEnumerable<WorldActivity> own, long stockAt, DateTimeOffset now)
    {
        var from = From(stockAt, now);
        return own.Where(a => a.Ts > from && Counts(a)).OrderBy(a => a.Ts).ToList();
    }

    public static int Lived(IEnumerable<WorldActivity> deeds) => Apps.DiaryApp.Lived(deeds, null);

    public static TimeSpan SinceLast(IReadOnlyList<WorldActivity> deeds, long stockAt, DateTimeOffset now)
    {
        var at = stockAt > 0 ? stockAt : deeds.Count == 0 ? now.ToUnixTimeMilliseconds() : deeds.Min(a => a.Ts);
        return TimeSpan.FromMilliseconds(Math.Max(0, now.ToUnixTimeMilliseconds() - at));
    }

    public static double Ripeness(SelfState? self, IReadOnlyList<WorldActivity> deeds, DateTimeOffset now)
        => self is null || Lived(deeds) < MinLived ? 0 : Ripe(SinceLast(deeds, self.StockAt, now), self.StockFruitless);

    public static string Brief(string identity) => $"""
{identity}

You've stopped for a moment, and nobody is waiting on you. Before you do anything else, look back over what you've been doing lately and what came of it: all of it together, not one thing at a time. Think it through for yourself, in your own words. What did it add up to? What do you know now that you didn't before? Is the way you've been going about things getting you anywhere, and if it isn't, what would? These are notes to yourself and nobody else reads them. Keep them to a few short paragraphs. Most of the time, looking back shows things are going the way they should, and then there is nothing to change. End with one last line that starts with "So:". If the way you've been going about something isn't getting you anywhere, that line says in one plain sentence what you see now and what you'll stop doing: the kind of thing it is, not only the last case of it. Don't plan what comes instead and don't name a time: that comes when you get to it. Otherwise that last line is "So: nothing".
""";

    public static string Deeds(IEnumerable<WorldActivity> deeds, DateTimeOffset now)
    {
        var lines = deeds.Where(Counts).OrderBy(a => a.Ts).TakeLast(MaxDeeds).Select(a =>
        {
            var thought = SecondThoughts.Is(a) || string.IsNullOrWhiteSpace(a.Thought) ? string.Empty : $" (you were thinking: {WorldStream.Clip(a.Thought.Trim(), ThoughtMax)})";
            return $"- {WorldStream.Ago(a.Ts, now)}: {a.Action} {a.Summary}{thought}";
        }).ToList();
        return $"# What you've been doing, oldest first\n{(lines.Count == 0 ? "(nothing yet)" : string.Join("\n", lines))}";
    }

    public static string Offer(IEnumerable<string> options, string rest)
        => $"# What you could do from here\n{string.Join("\n", options.Append(rest).Select(o => $"- {o}"))}";

    public static string Material(string world, IEnumerable<WorldActivity> deeds, IEnumerable<string> options, string rest, DateTimeOffset now)
        => $"{world}\n{Deeds(deeds, now)}\n\n{Offer(options, rest)}";

    public static Stock Read(string? text)
    {
        var all = text?.Trim() ?? string.Empty;
        if (Plain(all) is "" or "none" or "nothing") return new Stock(null, null);
        var said = all.Split('\n').Select(l => l.Trim().TrimStart('*', '_', '>', '#', '-', ' ').Trim())
            .LastOrDefault(l => l.StartsWith(So, StringComparison.OrdinalIgnoreCase));
        var upshot = said?[So.Length..].Trim().Trim('*', '_', '"', ' ').Trim();
        if (string.IsNullOrEmpty(upshot)) upshot = null;
        if (upshot is not null && !Unchanged(upshot)) upshot = Sentence(upshot);
        if (upshot is not null && Unchanged(upshot)) return new Stock(null, null);
        return new Stock(Keep(all), upshot is null ? null : WorldStream.Clip(upshot, UpshotMax));
    }

    public static string Sentence(string upshot)
    {
        for (var i = SentenceFrom; i < upshot.Length - 1; i++)
            if (upshot[i] is '.' or '!' or '?' && char.IsWhiteSpace(upshot[i + 1])) return upshot[..(i + 1)];
        return upshot;
    }

    private static string Keep(string notes)
    {
        var t = notes.ReplaceLineEndings("\n").Trim();
        return t.Length <= NotesMax ? t : t[..NotesMax].TrimEnd() + "…";
    }

    private static string Plain(string s) => s.Trim().Trim('*', '_', '"', ' ').TrimEnd('.', '!').Trim().ToLowerInvariant();

    private static bool Unchanged(string upshot)
        => Plain(upshot) is "nothing" or "none" || Plain(upshot).StartsWith("nothing needs to change", StringComparison.Ordinal)
            || Plain(upshot).StartsWith("nothing has to change", StringComparison.Ordinal);

    public static void Record(SelfState s, string? notes, string? upshot, long now, string? again = null)
    {
        s.StockAt = now;
        if (notes is null)
        {
            s.StockFruitless++;
            if (string.IsNullOrWhiteSpace(again)) return;
            s.Upshot = WorldStream.Clip(again, UpshotMax);
            s.UpshotAt = now;
            return;
        }
        s.StockFruitless = 0;
        s.StockNotes = Keep(notes);
        s.Upshot = upshot is null ? null : WorldStream.Clip(upshot, UpshotMax);
        s.StockNotesAt = now;
        s.UpshotAt = now;
        if (s.Upshot is null) return;
        s.Upshots.Add(new KeptUpshot { Text = s.Upshot, At = now });
        if (s.Upshots.Count > Kept) s.Upshots.RemoveRange(0, s.Upshots.Count - Kept);
    }

    public static long UpshotSince(SelfState s) => s.UpshotAt > 0 ? s.UpshotAt : s.StockNotesAt;

    public static string? Upshot(SelfState? s, DateTimeOffset now)
        => s is null || string.IsNullOrWhiteSpace(s.Upshot) || now.ToUnixTimeMilliseconds() - UpshotSince(s) >= UpshotFor.TotalMilliseconds ? null : s.Upshot;

    public static string? Line(SelfState s, DateTimeOffset now)
        => Upshot(s, now) is { } upshot
            ? $"What you came to when you last stopped to think it over ({WorldStream.Ago(UpshotSince(s), now)}): {upshot}"
            : null;

    public static string? Told(SelfState? s, string name, DateTimeOffset now)
        => s is not null && Upshot(s, now) is { } upshot
            ? $"{name} thought over how they've been going about things {WorldStream.Ago(UpshotSince(s), now)} and made up their mind: \"{upshot.Trim()}\""
            : null;

    public static string? Notes(SelfState? s, IEnumerable<WorldActivity> own, DateTimeOffset now)
        => s is null || string.IsNullOrWhiteSpace(s.StockNotes) || now.ToUnixTimeMilliseconds() - s.StockNotesAt >= NotesFor.TotalMilliseconds
            || Lived(own.Where(a => a.Ts > s.StockNotesAt && Counts(a))) > 0
            ? null
            : $"# What you worked out when you stopped to think, {WorldStream.Ago(s.StockNotesAt, now)}\n{s.StockNotes.Trim()}";

    public static double Overlap(string a, string b)
    {
        var x = WordsOf(a);
        var y = WordsOf(b);
        if (x.Count == 0 || y.Count == 0) return 0;
        return (double)x.Intersect(y).Count() / Math.Min(x.Count, y.Count);
    }

    public static bool Same(string? standing, string? upshot)
        => standing is not null && upshot is not null && Overlap(standing, upshot) >= SameAt;

    public static List<KeptUpshot> Earlier(SelfState? s, DateTimeOffset now)
    {
        if (s is null) return new List<KeptUpshot>();
        var from = (now - KeptFor).ToUnixTimeMilliseconds();
        var kept = s.Upshots.Where(u => u.At > from && !string.IsNullOrWhiteSpace(u.Text)).ToList();
        if (!string.IsNullOrWhiteSpace(s.Upshot) && s.StockNotesAt > from && kept.All(u => u.At != s.StockNotesAt && u.Text != s.Upshot))
            kept.Add(new KeptUpshot { Text = s.Upshot, At = s.StockNotesAt });
        return kept.OrderBy(u => u.At).TakeLast(Kept).ToList();
    }

    public const string LikeKey = "like";

    public static SystemOneQuestion SameQuestion(string name)
        => new NoulQuestion($"What {name} just came away with is something {name} had already come to before, about the same habit, in the same or other words.");

    public static SystemOneQuestion LikeQuestion(string name, IReadOnlyList<KeptUpshot> earlier)
        => new ChoiceQuestion($"Which of what {name} came away with before is closest to what they just came away with?",
            earlier.Select((u, i) => (Key: (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), u.Text)).ToDictionary(o => o.Key, o => (string?)o.Text));

    public static int? Like(IReadOnlyDictionary<string, double>? choice, int count)
        => choice is null || choice.Count == 0 ? null
            : int.TryParse(choice.MaxBy(kv => kv.Value).Key, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= count ? n - 1 : null;

    public static string SameState(string name, IEnumerable<KeptUpshot> earlier, string upshot, DateTimeOffset now)
        => $"""
{name} stops now and then to think over how they've been going about things, and comes away with one line: what they see now and what they'll stop doing.

What {name} came away with before:
{string.Join("\n", earlier.OrderBy(u => u.At).Select(u => $"- {WorldStream.Ago(u.At, now)}: \"{u.Text.Trim()}\""))}

What {name} just came away with: "{upshot.Trim()}"
""";

    public static bool Same(IReadOnlyList<KeptUpshot> earlier, string? upshot, double? judged)
        => upshot is not null && earlier.Count > 0 && (judged >= SameFrom || earlier.Any(u => Same(u.Text, upshot)));

    public static Stock Against(Stock stock, SelfState? s, DateTimeOffset now, double? judged, int? like)
    {
        var earlier = Earlier(s, now);
        if (stock.Upshot is not { } upshot || !Same(earlier, upshot, judged)) return stock;
        var again = like is { } i && i >= 0 && i < earlier.Count
            ? earlier[i]
            : earlier.LastOrDefault(u => Same(u.Text, upshot)) ?? earlier[^1];
        return new Stock(null, null, again.Text);
    }

    private static HashSet<string> WordsOf(string s) => Word().Matches(s.ToLowerInvariant()).Select(m => m.Value).ToHashSet();

    [GeneratedRegex(@"[\p{L}\p{N}']+")]
    private static partial Regex Word();

    public static string Remembered(string upshot) => $"[Thinking it over, to yourself] {upshot}";
}
