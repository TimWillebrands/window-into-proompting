using PartyTown.Services.SystemOne;
using PartyTown.World.Desires;

namespace PartyTown.World.Self;

public sealed record Want(string Text, string? From = null, string? Since = null)
{
    public const int Clip = 160;
    public const int MaxOwed = 1;
    public const int OwedAgain = 1;

    public bool Owed => From is not null;

    public string State(string first) => Owed
        ? $"What {From} told {first} and hasn't done yet: {Text}{(Since is null ? string.Empty : $", {Since}")}"
        : $"What {first} wants: {Text}";

    public string Option(string first) => Owed
        ? $"what {From} told {first} and is putting off once more: {WorldStream.Clip(Text, Clip)}"
        : $"something {first} wants: {WorldStream.Clip(Text, Clip)}";

    public string Crossed() => Owed
        ? $"{From} is putting off what they told you, again: {Text.TrimEnd('.')}."
        : $"What was just said goes against something you want: {Text.TrimEnd('.')}.";

    public static List<Want> InPlay(DesiresView? mine, IEnumerable<(string First, IReadOnlyList<Desire> Theirs)> present, Guid selfId, DateTimeOffset now)
    {
        var ms = now.ToUnixTimeMilliseconds();
        var wants = DesireRules.OnMind((mine?.Intrinsic ?? new()).Concat(mine?.Acquired ?? new())).Select(d => new Want(d.Text)).ToList();
        wants.AddRange(present
            .SelectMany(p => p.Theirs.Select(d => (p.First, Promise: d)))
            .Where(x => DesireRules.IsPromise(x.Promise) && x.Promise.TargetId == selfId && x.Promise.Status == DesireStatus.Active
                && x.Promise.Again >= OwedAgain && !DesireRules.Lapsed(x.Promise, ms))
            .OrderByDescending(x => x.Promise.Again).ThenBy(x => x.Promise.Since)
            .Take(MaxOwed)
            .Select(x => new Want(x.Promise.Text, x.First, $"{WorldStream.Ago(x.Promise.Since, now)}; said again {(x.Promise.Again == 1 ? "once" : $"{x.Promise.Again} times")} since")));
        return wants;
    }
}

public static class Crossing
{
    public const string Key = "cross";
    public const string StandKey = "stand";
    public const string PeaceKey = "peace";
    public const double Floor = 0.5;
    public const double LeastOdds = 0.1;
    public const double MostOdds = 0.9;

    public static List<LettingOn.Item> Items(IReadOnlyList<Want> wants, CarriedSnapshot? carried)
        => wants.Select((w, i) => new LettingOn.Item($"w{i + 1}", null, w.From, carried?.WantPressedAt ?? 0, w)).ToList();

    public static ChoiceQuestion Question(string name, IReadOnlyList<LettingOn.Item> items)
    {
        var first = KnotRules.First(name);
        var options = new Dictionary<string, string?> { [LettingOn.Nothing] = $"none of it: nothing here goes against anything {first} wants" };
        foreach (var item in items.Where(i => i.Want is not null)) options[item.Option] = item.Want!.Option(first);
        return new ChoiceQuestion($"Which of the things {first} wants or was told, if any, does what was just said go against?", options);
    }

    public static NoulQuestion Stand(string name)
        => new($"Being who they are, {KnotRules.First(name)} would not let this pass: they would say something about it, here and now.");

    public static NoulQuestion Peace(string name)
        => new($"Being who they are, {KnotRules.First(name)} would rather keep the peace here than make something of it.");

    public static double Odds(double stand, double peace) => Math.Clamp(Math.Clamp(stand, 0, 1) * (1 - Math.Clamp(peace, 0, 1)), LeastOdds, MostOdds);
}
