using System.Security;
using PartyTown.Services.SystemOne;
using PartyTown.World.Self;

namespace PartyTown.World.Mind;

public sealed record MullOffer(string Key, string Line);

public static class Mulling
{
    public const string Action = "mull";
    public const string Summary = "is lost in thought";
    public const string Key = "mulling";
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(40);
    public static readonly TimeSpan LongestWindow = TimeSpan.FromHours(6);
    public static readonly TimeSpan OfferedFor = TimeSpan.FromHours(6);
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(60);
    public const double Temperature = 0.85;
    public const double Logged = 0.05;
    public const double NoView = 0.5;
    public const double Floor = 0.35;
    public const double Stale = 1.0 / 3;
    public const double SameAt = 0.6;
    public const int Recent = 3;
    public const int MaxOffers = 5;
    public const int MaxThreads = 2;
    public const int OfferMax = 200;
    private const int KeyMax = 80;

    public static SystemOneQuestion Question(string name)
        => new NoulQuestion($"Something is weighing on {name}'s mind right now.");

    public static TimeSpan WindowAfter(int fruitless)
        => TimeSpan.FromMilliseconds(Math.Min(Window.TotalMilliseconds * Math.Pow(2, Math.Max(0, fruitless)), LongestWindow.TotalMilliseconds));

    public static double Ripe(TimeSpan since, int fruitless) => Math.Clamp(since / WindowAfter(fruitless), 0, 1);

    public static double Ripeness(MindSnapshot mind, DateTimeOffset now)
        => mind.MulledAt <= 0 ? 1 : Ripe(TimeSpan.FromMilliseconds(Math.Max(0, now.ToUnixTimeMilliseconds() - mind.MulledAt)), mind.MullFruitless);

    public static double Chance(double ripe, double weighing, bool fresh, BentAxes axes = default)
    {
        var r = Math.Clamp(ripe, 0, 1);
        var floor = Floor + 0.1 * BentRules.Inward(axes);
        return r * r * (floor + (1 - floor) * Math.Clamp(weighing, 0, 1)) * (fresh ? 1 : Stale);
    }

    public static bool Fresh(MindSnapshot mind)
        => mind.Entries.Any(e => !MindKinds.Own(e.Kind) && e.Ts > mind.MulledAt);

    public static bool May(bool lookedAlready, string? nudge, bool asleep)
        => !lookedAlready && string.IsNullOrWhiteSpace(nudge) && !asleep;

    public static List<MullOffer> Offers(SelfState? self, MindSnapshot mind, DateTimeOffset now, string? unsaid = null)
    {
        var from = (now - OfferedFor).ToUnixTimeMilliseconds();
        var lately = mind.Offered.Where(o => o.At > from).Select(o => o.Key).ToHashSet();
        bool Open(MullOffer o) => !lately.Contains(o.Key);

        var preoccupation = self?.Preoccupation is { } p && !string.IsNullOrWhiteSpace(p) ? Thread(p) : null;
        var threads = (self?.Threads ?? new List<string>()).Where(t => !string.IsNullOrWhiteSpace(t)).Select(Thread)
            .Where(t => Open(t) && t.Key != preoccupation?.Key).Take(MaxThreads).ToList();
        var upshot = TakingStock.Upshot(self, now) is { } u ? new MullOffer($"upshot:{Norm(u)}", Line($"What you came to when you last stopped to think it over: {u}")) : null;
        var own = self is { Own: { Length: > 0 } happened } && now.ToUnixTimeMilliseconds() - self.OwnAt < LifeMind.OwnFor.TotalMilliseconds
            ? new MullOffer($"lived:{Norm(happened)}", Line($"What happened in your own life {WorldStream.Ago(self.OwnAt, now)}: {happened}"))
            : null;

        var stayed = mind.Entries
            .Where(e => e.Kind == MindKinds.Stayed && MindRules.Recent(e, now) && !string.IsNullOrWhiteSpace(e.Text))
            .OrderByDescending(e => e.Ts)
            .Select(e => new MullOffer($"stayed:{Norm(e.Text)}", Line(e.Text)))
            .FirstOrDefault(Open);

        var carried = string.IsNullOrWhiteSpace(unsaid) ? null : new MullOffer($"unsaid:{Norm(unsaid)}", Line(unsaid));
        var order = new[] { stayed, carried, preoccupation, own, upshot, threads.ElementAtOrDefault(0), threads.ElementAtOrDefault(1) };
        return order.OfType<MullOffer>().Where(Open).DistinctBy(o => o.Key).Take(MaxOffers).ToList();
    }

    private static MullOffer Thread(string text) => new($"thread:{Norm(text)}", Line(text));

    private static string Line(string text) => WorldStream.Clip(text, OfferMax);

    private static string Norm(string text) => WorldStream.Clip(text, KeyMax).ToLowerInvariant();

    public static string Brief(string identity) => $"""
{identity}

What follows is your own day as you have been living it, in order: what happened around you and what you did, and, as your own turns, what went through your head. Your thoughts are your own; nobody reads them. When you write, write only what goes through your head next, as yourself, in the first person, in plain words.
""";

    public static string Ask(DateTimeOffset now, string? where, IReadOnlyList<MullOffer> offers)
    {
        var at = now.ToLocalTime().ToString("dddd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var place = string.IsNullOrWhiteSpace(where) ? string.Empty : $" {where.Trim()}";
        var drift = $"<happened at=\"{at}\">Nothing is asking anything of you right now{SecurityElement.Escape(place)}, and your mind drifts.</happened>";
        var list = offers.Count == 0
            ? string.Empty
            : $"\n\nThings that could come up, if they are really on your mind:\n{string.Join("\n", offers.Select(o => $"- {o.Line}"))}";
        var among = offers.Count == 0 ? string.Empty : "one of these, ";
        return $"{drift}{list}\n\nLet it go where it goes: {among}something from earlier, or something else entirely. Think it the way you would actually think it, to yourself: two to four sentences, no more. It is a thought, not a decision: nothing about what you will do next or tomorrow, no summary of the day, no list, no times. Stay with what is above and don't make up things that happened. Don't say again what you already thought; if you come back to the same thing, get somewhere new with it. If your mind is simply quiet, write only (nothing).";
    }

    public static string? Read(string? text)
    {
        var t = (text ?? string.Empty).Trim();
        if (t.StartsWith("<thought>", StringComparison.OrdinalIgnoreCase)) t = t["<thought>".Length..];
        if (t.EndsWith("</thought>", StringComparison.OrdinalIgnoreCase)) t = t[..^"</thought>".Length];
        t = t.Trim();
        if (Plain(t) is "" or "nothing" or "none") return null;
        return MindRules.ClipText(MindKinds.Mull, t);
    }

    private static string Plain(string s) => s.Trim().Trim('*', '_', '"', '(', ')', '.', ' ').Trim().ToLowerInvariant();

    public static List<string> Earlier(MindSnapshot mind)
        => mind.Entries.Where(e => e.Kind == MindKinds.Mull && !string.IsNullOrWhiteSpace(e.Text))
            .OrderByDescending(e => e.Ts).Take(Recent).Select(e => e.Text).ToList();

    public static bool Same(string mull, IEnumerable<string> earlier, double sameAt = SameAt)
        => earlier.Take(Recent).Any(e => TakingStock.Overlap(mull, e) >= sameAt);
}
