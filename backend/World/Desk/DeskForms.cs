using System.Globalization;
using Orleans;

namespace PartyTown.World.Desk;

[GenerateSerializer, Alias("PartyTown.World.Desk.DeskChange")]
public sealed class DeskChange
{
    [Id(0)] public long At { get; set; }
    [Id(1)] public string What { get; set; } = DeskRules.Added;
    [Id(2)] public string? From { get; set; }
    [Id(3)] public string? To { get; set; }
    [Id(4)] public string? By { get; set; }
}

[GenerateSerializer, Alias("PartyTown.World.Desk.DeskItem")]
public sealed class DeskItem
{
    [Id(0)] public Guid Id { get; set; }
    [Id(1)] public string Text { get; set; } = string.Empty;
    [Id(2)] public string Status { get; set; } = string.Empty;
    [Id(3)] public long? Due { get; set; }
    [Id(4)] public List<DeskChange> History { get; set; } = new();
}

[GenerateSerializer, Alias("PartyTown.World.Desk.DeskForm")]
public sealed class DeskForm
{
    [Id(0)] public Guid Id { get; set; }
    [Id(1)] public string Name { get; set; } = string.Empty;
    [Id(2)] public List<string> Statuses { get; set; } = new();
    [Id(3)] public List<DeskItem> Items { get; set; } = new();
    [Id(4)] public long At { get; set; }
    [Id(5)] public string? By { get; set; }
}

[GenerateSerializer, Alias("PartyTown.World.Desk.DeskState")]
public sealed class DeskState
{
    [Id(0)] public List<DeskForm> Forms { get; set; } = new();
}

public static class DeskRules
{
    public const string Added = "added";
    public const string StatusChanged = "status";
    public const string TextChanged = "text";

    public const int MaxName = 80;
    public const int MaxText = 300;
    public const int MaxStatuses = 8;
    public const int MaxStatus = 40;
    public const int MaxForms = 12;
    public const int MaxItems = 30;

    public static DeskForm? Find(DeskState state, Guid id) => state.Forms.FirstOrDefault(f => f.Id == id);

    public static DeskForm? FindByName(DeskState state, string name)
        => state.Forms.FirstOrDefault(f => string.Equals(f.Name, (name ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));

    public static (DeskForm Form, DeskItem Item)? FindItem(DeskState state, Guid itemId)
        => state.Forms.SelectMany(f => f.Items.Select(i => (f, i))).FirstOrDefault(p => p.i.Id == itemId) is ({ } form, { } item) ? (form, item) : null;

    public static DeskForm Ensure(DeskState state, string name, List<string>? statuses, long now, string? by = null)
    {
        name = (name ?? string.Empty).Trim();
        if (name.Length is < 1 or > MaxName) throw new ArgumentException($"A Form's name is 1 to {MaxName} characters.");
        if (FindByName(state, name) is { } existing) return existing;
        var words = (statuses ?? new List<string>()).Select(s => (s ?? string.Empty).Trim())
            .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (words.Count is < 1 or > MaxStatuses) throw new ArgumentException($"A Form has 1 to {MaxStatuses} statuses.");
        if (words.Any(s => s.Length > MaxStatus)) throw new ArgumentException($"A status is at most {MaxStatus} characters.");
        if (state.Forms.Count >= MaxForms) throw new ArgumentException($"The desk holds {MaxForms} Forms; there's no room for another.");
        var form = new DeskForm { Id = Guid.NewGuid(), Name = name, Statuses = words, At = now, By = Who(by) };
        state.Forms.Add(form);
        return form;
    }

    public static DeskItem Add(DeskForm form, string text, string? status, long? due, long now, string? by = null)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length is < 1 or > MaxText) throw new ArgumentException($"An entry says 1 to {MaxText} characters.");
        if (form.Items.Count >= MaxItems) throw new ArgumentException($"\"{form.Name}\" holds {MaxItems} entries; there's no room for another.");
        var first = string.IsNullOrWhiteSpace(status) ? form.Statuses[0] : StatusOf(form, status);
        var item = new DeskItem
        {
            Id = Guid.NewGuid(),
            Text = text,
            Status = first,
            Due = due,
            History = new List<DeskChange> { new() { At = now, What = Added, To = first, By = Who(by) } },
        };
        form.Items.Add(item);
        return item;
    }

    public static DeskItem? Set(DeskForm form, Guid itemId, string status, long now, string? by = null)
    {
        var item = form.Items.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return null;
        status = StatusOf(form, status);
        if (item.Status == status) return item;
        item.History.Add(new DeskChange { At = now, What = StatusChanged, From = item.Status, To = status, By = Who(by) });
        item.Status = status;
        return item;
    }

    public static DeskItem? SetText(DeskForm form, Guid itemId, string text, long now, string? by = null)
    {
        var item = form.Items.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return null;
        text = (text ?? string.Empty).Trim();
        if (text.Length is < 1 or > MaxText) throw new ArgumentException($"An entry says 1 to {MaxText} characters.");
        if (item.Text == text) return item;
        item.History.Add(new DeskChange { At = now, What = TextChanged, From = item.Text, To = text, By = Who(by) });
        item.Text = text;
        return item;
    }

    public static string StatusOf(DeskForm form, string? status)
    {
        var said = (status ?? string.Empty).Trim();
        return form.Statuses.FirstOrDefault(s => string.Equals(s, said, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"\"{form.Name}\" holds {string.Join(" / ", form.Statuses)}; it has no {(said.Length == 0 ? "empty status" : said)}.");
    }

    public static long Touched(DeskForm form)
        => form.Items.SelectMany(i => i.History).Select(c => c.At).DefaultIfEmpty(form.At).Max();

    public static long? DueAt(string? clock, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(clock)
            || !TimeOnly.TryParseExact(clock.Trim(), new[] { "H:mm", "HH:mm", "H.mm", "HH.mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return null;
        var local = now.ToLocalTime();
        return new DateTimeOffset(local.Date + time.ToTimeSpan(), local.Offset).ToUnixTimeMilliseconds();
    }

    private static string? Who(string? by) => string.IsNullOrWhiteSpace(by) ? null : by.Trim();
}
