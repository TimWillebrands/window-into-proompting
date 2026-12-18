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

    public sealed record Item(string Option, Unsaid? Unsaid, string? Toward, long PressedAt)
    {
        public bool IsKnot => Unsaid is null;
    }

    public sealed record Stirred(Item What, bool Show, double Odds)
    {
        public bool IsKnot => What.IsKnot;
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
        if (knot is not null && items.Any(i => i.IsKnot)) lines.Add(KnotRules.State(name, knot));
        foreach (var item in items.Where(i => !i.IsKnot))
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
        foreach (var item in items)
            options[item.Option] = item.IsKnot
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

    public static Stirred? Pick(SystemOneAnswers answers, IReadOnlyList<Item> items, double give, DateTimeOffset now, Random? random = null, BentAxes axes = default)
    {
        if (items.Count == 0 || !answers.Choices.TryGetValue(Key, out var dist) || dist.Count == 0) return null;
        var byOption = items.ToDictionary(i => i.Option);
        var before = dist.Where(kv => kv.Key != Nothing).Sum(kv => kv.Value);
        answers.Damp(Key, option => option == Nothing ? 1
            : !byOption.TryGetValue(option, out var item) || dist[option] < Floor ? 0
            : CarriedRules.Expected(item.PressedAt, now, item.IsKnot ? CarriedRules.KnotExpected : CarriedRules.UnsaidExpected));
        dist[Nothing] = dist.GetValueOrDefault(Nothing) + before - dist.Where(kv => kv.Key != Nothing).Sum(kv => kv.Value);
        var pick = answers.SampleChoice(Key, BentRules.ChoiceTemperature(Temperature, axes), random);
        if (pick is null || pick == Nothing || !byOption.TryGetValue(pick, out var what)) return null;
        var odds = Odds(answers.Noul(ShowKey, NoView), answers.Noul(SafeKey, NoView), give);
        return new Stirred(what, (random ?? Random.Shared).NextDouble() < odds, odds);
    }

    public static string Cue(Stirred stirred, Knot? knot)
    {
        if (stirred.What.Unsaid is { } unsaid)
        {
            var to = KnotRules.First(stirred.What.Toward!);
            return stirred.Show
                ? $"It's right there, the thing you haven't said to {to}: \"{unsaid.Text}\" This could be the moment. Say it now, in your own words, as much of it as you can bring yourself to."
                : $"It's right there again, the thing you haven't said to {to}: \"{unsaid.Text}\" You don't say it. It still colours what you do say.";
        }
        var sore = $"Something in this lands on a sore place in you. {knot!.Sore}";
        var cover = knot.Cover.Length == 0 ? string.Empty : $" What you do then, almost before you notice: {knot.Cover}";
        var want = knot.Want.Length == 0 ? string.Empty : $" {knot.Want}";
        return stirred.Show
            ? $"{sore}{cover} This time you don't quite manage it, and a little of what's under it gets through.{want} Don't explain it and don't name it: let it show in what you say."
            : $"{sore}{cover} You don't mention it or anything about it: it only shows in how you answer.";
    }

    public static string Entry(Stirred stirred, Knot? knot, string? with)
    {
        var among = string.IsNullOrWhiteSpace(with) ? string.Empty : $"With {with}: ";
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
