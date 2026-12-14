using Orleans;

namespace PartyTown.World.Desk;

[GenerateSerializer, Alias("PartyTown.World.Desk.DeskChange")]
public sealed class DeskChange
{
    [Id(0)] public long At { get; set; }
    [Id(1)] public string What { get; set; } = DeskRules.Added;
    [Id(2)] public string? From { get; set; }
    [Id(3)] public string? To { get; set; }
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

    public static DeskForm? Find(DeskState state, Guid id) => state.Forms.FirstOrDefault(f => f.Id == id);

    public static DeskForm? FindByName(DeskState state, string name)
        => state.Forms.FirstOrDefault(f => string.Equals(f.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public static DeskForm Ensure(DeskState state, string name, List<string>? statuses, long now)
    {
        name = (name ?? string.Empty).Trim();
        if (name.Length is < 1 or > MaxName) throw new ArgumentException($"A Form's name is 1 to {MaxName} characters.");
        if (FindByName(state, name) is { } existing) return existing;
        var words = (statuses ?? new List<string>()).Select(s => (s ?? string.Empty).Trim())
            .Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (words.Count is < 1 or > MaxStatuses) throw new ArgumentException($"A Form has 1 to {MaxStatuses} statuses.");
        if (words.Any(s => s.Length > MaxStatus)) throw new ArgumentException($"A status is at most {MaxStatus} characters.");
        var form = new DeskForm { Id = Guid.NewGuid(), Name = name, Statuses = words, At = now };
        state.Forms.Add(form);
        return form;
    }

    public static DeskItem Add(DeskForm form, string text, string? status, long? due, long now)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length is < 1 or > MaxText) throw new ArgumentException($"An entry says 1 to {MaxText} characters.");
        var first = string.IsNullOrWhiteSpace(status) ? form.Statuses[0] : status.Trim();
        CheckStatus(form, first);
        var item = new DeskItem
        {
            Id = Guid.NewGuid(),
            Text = text,
            Status = first,
            Due = due,
            History = new List<DeskChange> { new() { At = now, What = Added, To = first } },
        };
        form.Items.Add(item);
        return item;
    }

    public static DeskItem? Set(DeskForm form, Guid itemId, string status, long now)
    {
        var item = form.Items.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return null;
        status = (status ?? string.Empty).Trim();
        CheckStatus(form, status);
        if (string.Equals(item.Status, status, StringComparison.OrdinalIgnoreCase)) return item;
        item.History.Add(new DeskChange { At = now, What = StatusChanged, From = item.Status, To = status });
        item.Status = status;
        return item;
    }

    public static DeskItem? SetText(DeskForm form, Guid itemId, string text, long now)
    {
        var item = form.Items.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return null;
        text = (text ?? string.Empty).Trim();
        if (text.Length is < 1 or > MaxText) throw new ArgumentException($"An entry says 1 to {MaxText} characters.");
        if (item.Text == text) return item;
        item.History.Add(new DeskChange { At = now, What = TextChanged, From = item.Text, To = text });
        item.Text = text;
        return item;
    }

    private static void CheckStatus(DeskForm form, string status)
    {
        if (!form.Statuses.Contains(status))
            throw new ArgumentException($"\"{form.Statuses.FirstOrDefault() ?? ""}\" is what this Form holds; it has no {status}.");
    }
}
