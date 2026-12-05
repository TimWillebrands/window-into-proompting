using PartyTown.World.Self;

namespace PartyTown.World.Mind;

public static class LifeMind
{
    public const string Sealed = "sealed";
    public const int Seeded = 12;
    public const string Messenger = "messenger";
    public static readonly TimeSpan OwnFor = TimeSpan.FromHours(12);

    public static MindEntry Body(IEnumerable<string> lines, long ts) => MindEntries.Body(string.Join(" ", lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim())), ts);

    public static IEnumerable<MindEntry> World(IEnumerable<(WorldActivity Raw, Happening Seen)> happenings)
        => happenings.Where(h => h.Seen.Near != HappeningNear.Away && !string.IsNullOrWhiteSpace(h.Seen.Text))
            .Select(h => MindEntries.World(Told(h.Seen), h.Raw.Ts, h.Raw.Id.ToString("N")));

    public static string Told(Happening h) => h.Near switch
    {
        HappeningNear.Here => $"Right here, {h.Where}: {h.Text}",
        HappeningNear.Nearby => $"Nearby, {h.Where}: {h.Text}",
        _ => h.Text,
    };

    public static MindEntry? Lived(SelfState? self, DateTimeOffset now)
        => self is { Own: { } own } && !string.IsNullOrWhiteSpace(own) && self.OwnAt > 0 && now.ToUnixTimeMilliseconds() - self.OwnAt < OwnFor.TotalMilliseconds
            ? MindEntries.Lived(own, self.OwnAt, $"lived:{self.OwnAt}")
            : null;

    public static bool Empty(MindSnapshot mind)
        => string.IsNullOrWhiteSpace(mind.Gist) && mind.Entries.All(e => e.Kind is MindKinds.Body or MindKinds.World or MindKinds.Lived);

    public static List<MindEntry> Seed(IEnumerable<WorldActivity> ownNewestFirst)
    {
        var seeded = new List<MindEntry>();
        foreach (var a in ownNewestFirst.Where(a => a.App != Messenger && !string.IsNullOrWhiteSpace(a.Thought)).Take(Seeded).Reverse())
        {
            switch (a.Action)
            {
                case TakingStock.Action:
                    seeded.Add(MindEntries.Stock(a.Thought!, a.Ts));
                    break;
                case Mulling.Action:
                    seeded.Add(MindEntries.Mull(a.Thought!, a.Ts));
                    break;
                default:
                    seeded.Add(MindEntries.Thought(a.Thought!, null, null, SecondThoughts.Is(a), a.Ts - 1));
                    seeded.Add(MindEntries.Deed(a, null));
                    break;
            }
        }
        return seeded;
    }

    public static MindSnapshot With(MindSnapshot mind, IEnumerable<MindEntry> added)
        => mind with { Entries = mind.Entries.Concat(added.Select(MindRules.Clip)).OrderBy(e => e.Ts).ToList() };

    public static bool AtRest(string action) => action is "rest" or Mulling.Action or "diary" or "nap";
}
