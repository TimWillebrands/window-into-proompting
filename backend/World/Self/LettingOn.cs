using System.Globalization;
using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World.Mind;

namespace PartyTown.World.Self;

public static class LettingOn
{
    public const string Key = "stir";
    public const string ShowKey = "show";
    public const string SafeKey = "safe";
    public const string Nothing = "none";
    public const string KnotOption = "k";
    public const double Temperature = 0.8;
    public const double Floor = 0.08;
    public const double NoView = 0.4;
    public const int OptionClip = 160;
    public const int EntryClip = 120;

    public sealed record Item(string Option, Unsaid? Unsaid, string? Toward, long PressedAt, Want? Want = null)
    {
        public CarriedKind Kind => Want is not null ? CarriedKind.Want : Unsaid is not null ? CarriedKind.Unsaid : CarriedKind.Knot;
    }

    public sealed record Stirred(Item What, bool Show, double Odds)
    {
        public CarriedKind Kind => What.Kind;
    }

    public static List<Item> Items(Knot? knot, CarriedSnapshot? carried, IReadOnlyList<ParticipantView> present, Guid selfId)
    {
        var items = new List<Item>();
        if (knot is not null) items.Add(new Item(KnotOption, null, null, carried?.KnotPressedAt ?? 0));
        var here = present.Where(p => p.Id != selfId && p.Driver != DriverKind.System).ToDictionary(p => p.Id, p => p.Name);
        var n = 0;
        foreach (var u in (carried?.Unsaid ?? new List<Unsaid>()).Where(u => here.ContainsKey(u.TowardId)).OrderByDescending(u => Math.Max(u.TouchedAt, u.Since)))
            items.Add(new Item((++n).ToString(CultureInfo.InvariantCulture), u, here[u.TowardId], u.PressedAt));
        return items;
    }

    public static string? State(string name, Knot? knot, IReadOnlyList<Item> items, DateTimeOffset now, string? company = null)
    {
        if (items.Count == 0) return null;
        var first = KnotRules.First(name);
        var lines = new List<string> { $"# What {first} carries" };
        if (knot is not null && items.Any(i => i.Kind == CarriedKind.Knot)) lines.Add(KnotRules.State(name, knot));
        foreach (var want in items.Where(i => i.Want is not null)) lines.Add(want.Want!.State(first));
        foreach (var item in items.Where(i => i.Kind == CarriedKind.Unsaid))
            lines.Add($"Not said to {KnotRules.First(item.Toward!)}, {CarriedRules.For(item.Unsaid!.Since, now)}: \"{item.Unsaid.Text}\"");
        if (Company(company) is { } who)
        {
            lines.Add(string.Empty);
            lines.Add($"# Who these people are to {first}");
            lines.Add(who);
        }
        return string.Join("\n", lines);
    }

    public static string? Company(string? ties)
    {
        if (string.IsNullOrWhiteSpace(ties)) return null;
        var people = ties.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("- ", StringComparison.Ordinal)).ToList();
        return people.Count == 0 ? null : string.Join("\n", people);
    }

    public static ChoiceQuestion Question(string name, Knot? knot, IReadOnlyList<Item> items)
    {
        var first = KnotRules.First(name);
        var options = new Dictionary<string, string?> { [Nothing] = $"none of it: for {first} this is just the conversation it looks like" };
        foreach (var item in items.Where(i => i.Kind != CarriedKind.Want))
            options[item.Option] = item.Kind == CarriedKind.Knot
                ? $"the sore place: {WorldStream.Clip(knot!.Sore, OptionClip)}"
                : $"what {first} hasn't said to {KnotRules.First(item.Toward!)}: {WorldStream.Clip(item.Unsaid!.Text, OptionClip)}";
        return new ChoiceQuestion($"Which of the things {first} carries, if any, does this moment press on?", options);
    }

    public static NoulQuestion Show(string name)
        => new($"{KnotRules.First(name)} trusts the people here enough to let them see this.");

    public static NoulQuestion Safe(string name)
        => new($"This is a moment where it is safe for {KnotRules.First(name)} to stop covering: someone close, and nobody else listening.");

    public static double Odds(double trust, double safe, double give)
        => Math.Clamp(Math.Sqrt(Math.Clamp(trust, 0, 1) * Math.Clamp(safe, 0, 1)) * CarriedRules.Lean(give), 0.02, 0.98);

    public static Stirred? Pick(
        SystemOneAnswers answers, IReadOnlyList<Item> items, double give, DateTimeOffset now, Random? random = null, BentAxes axes = default, double spent = 0)
    {
        if (Draw(answers, Crossing.Key, items.Where(i => i.Kind == CarriedKind.Want), Crossing.Floor, spent, now, random, axes) is { } crossed)
            return Stir(crossed, Crossing.Odds(answers.Noul(Crossing.StandKey, NoView), answers.Noul(Crossing.PeaceKey, NoView)), random);
        return Draw(answers, Key, items.Where(i => i.Kind != CarriedKind.Want), Floor, spent, now, random, axes) is { } pressed
            ? Stir(pressed, Odds(answers.Noul(ShowKey, NoView), answers.Noul(SafeKey, NoView), give), random)
            : null;
    }

    private static Stirred Stir(Item what, double odds, Random? random) => new(what, (random ?? Random.Shared).NextDouble() < odds, odds);

    private static Item? Draw(
        SystemOneAnswers answers, string key, IEnumerable<Item> items, double atLeast, double spent, DateTimeOffset now, Random? random, BentAxes axes)
    {
        var byOption = items.ToDictionary(i => i.Option);
        if (byOption.Count == 0 || !answers.Choices.TryGetValue(key, out var dist) || dist.Count == 0) return null;
        var before = dist.Where(kv => kv.Key != Nothing).Sum(kv => kv.Value);
        if (before < atLeast) return null;
        var willing = CarriedRules.Willing(spent);
        answers.Damp(key, option => option == Nothing ? 1
            : !byOption.TryGetValue(option, out var item) || dist[option] < Floor ? 0
            : willing * CarriedRules.Expected(item.PressedAt, now, Window(item.Kind)));
        dist[Nothing] = dist.GetValueOrDefault(Nothing) + before - dist.Where(kv => kv.Key != Nothing).Sum(kv => kv.Value);
        var pick = answers.SampleChoice(key, BentRules.ChoiceTemperature(Temperature, axes), random);
        return pick is null || pick == Nothing ? null : byOption.GetValueOrDefault(pick);
    }

    public static string Name(CarriedKind kind) => kind switch
    {
        CarriedKind.Knot => "the sore place",
        CarriedKind.Want => "something they want",
        _ => "something unsaid",
    };

    private static TimeSpan Window(CarriedKind kind) => kind switch
    {
        CarriedKind.Knot => CarriedRules.KnotExpected,
        CarriedKind.Want => CarriedRules.WantExpected,
        _ => CarriedRules.UnsaidExpected,
    };

    public static string Cue(Stirred stirred, Knot? knot)
    {
        if (stirred.What.Want is { } crossed)
            return stirred.Show
                ? $"{crossed.Crossed()} You don't let it pass. Say so now, your own way: what you won't go along with, or what you want instead. Don't take it back in the same breath, and don't make it nice."
                : $"{crossed.Crossed()} You let it pass, and it costs you something. Don't say you mind, and don't pretend you're glad: it shows in how little you give back.";
        if (stirred.What.Unsaid is { } unsaid)
        {
            var to = KnotRules.First(stirred.What.Toward!);
            return stirred.Show
                ? $"It's right there, the thing you haven't said to {to}: \"{unsaid.Text}\" This could be the moment. Say it now, in your own words, as much of it as you can bring yourself to."
                : $"It's right there again, the thing you haven't said to {to}: \"{unsaid.Text}\" You don't say it. It still colours what you do say.";
        }
        var sore = $"Something in this lands on a sore place in you. {knot!.Sore}";
        if (stirred.Show)
        {
            var want = knot.Want.Length == 0 ? string.Empty : $" {knot.Want}";
            return $"{sore} This time a little of what's under it gets through before you can do anything about it.{want} Don't explain it, don't name it and don't say what you usually do instead: let it show in what you say.";
        }
        var cover = knot.Cover.Length == 0 ? string.Empty : $" What you do then, almost before you notice: {knot.Cover}";
        return $"{sore}{cover} You don't mention it or anything about it: it only shows in how you answer.";
    }

    public static string Entry(Stirred stirred, Knot? knot, string? with)
    {
        var among = string.IsNullOrWhiteSpace(with) ? string.Empty : $"With {with}: ";
        if (stirred.What.Want is { } crossed)
            return $"{among}something went against what you want ({WorldStream.Clip(crossed.Text, EntryClip)}), and you {(stirred.Show ? "didn't let it pass" : "let it pass")}.";
        if (stirred.What.Unsaid is { } unsaid)
            return $"{among}what you haven't said to {KnotRules.First(stirred.What.Toward!)} was right there (\"{WorldStream.Clip(unsaid.Text, EntryClip)}\"), and you {(stirred.Show ? "started to say it" : "kept it back")}.";
        return $"{among}something pressed on the sore place ({WorldStream.Clip(knot!.Sore, EntryClip)}), and you {(stirred.Show ? "let some of it show" : "covered it")}.";
    }

    public static bool Remembered(Stirred stirred, string? aside) => string.IsNullOrWhiteSpace(aside);

    public static MindEntry Note(Guid roomId, string? where, Stirred stirred, Knot? knot, string? with, long ts)
        => new() { Kind = MindKinds.Stirred, RoomId = roomId, Where = where, Text = Entry(stirred, knot, with), Ts = ts };

    public static string OnTheirMind(Unsaid unsaid, string toward, DateTimeOffset now)
        => $"What you haven't said to {KnotRules.First(toward)}, {CarriedRules.For(unsaid.Since, now)}: {unsaid.Text}";
}
