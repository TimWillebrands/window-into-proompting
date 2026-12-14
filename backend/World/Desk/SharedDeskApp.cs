using System.Text;
using System.Text.Json.Nodes;
using PartyTown.Grains.Generation;
using PartyTown.World.Apps;
using PartyTown.World.Mind;
using PartyTown.World.Work;
using PartyTown.World.Work.Companies;

namespace PartyTown.World.Desk;

public sealed record SharedDeskView(DeskState State, string? SelfName, DateTimeOffset Now, Guid CompanyId);

public static class SharedDesk
{
    public const string AppId = "shared-desk";
    public const string VerbWrite = "write";
    public const string VerbMark = "mark:";

    private const int FormsShown = 3;
    private const int EntriesShown = 6;
    private const int MarksOffered = 3;

    public static List<(DeskForm Form, List<DeskItem> Items)> OnDesk(DeskState state)
        => state.Forms.OrderByDescending(DeskRules.Touched).Take(FormsShown)
            .Select(f => (f, f.Items.OrderByDescending(i => i.History.Count == 0 ? 0 : i.History[^1].At).Take(EntriesShown).ToList())).ToList();

    public static string Render(SharedDeskView desk)
    {
        var shown = OnDesk(desk.State);
        if (shown.Count == 0) return "Nothing is on the shared desk: no Form has been opened on it.";
        var sb = new StringBuilder("The Forms people here keep. Every change stays on an entry, with its time and who made it, so nothing reads as done without that:");
        foreach (var (form, items) in shown)
        {
            var opened = form.By is null ? string.Empty : $", opened by {Name(form.By, desk)}";
            sb.Append($"\n\"{form.Name}\"{opened} ({string.Join(" / ", form.Statuses)})");
            if (items.Count == 0) sb.Append(": nothing on it yet");
            foreach (var item in items) sb.Append($"\n- [{item.Status}] {WorldStream.Clip(item.Text, 160)}{Due(item, desk.Now)}{Last(item, desk)}");
            if (form.Items.Count > items.Count) sb.Append($"\n- and {form.Items.Count - items.Count} older entries");
        }
        if (desk.State.Forms.Count > shown.Count) sb.Append($"\nAnd {desk.State.Forms.Count - shown.Count} more Forms nobody has written to lately.");
        return sb.ToString();
    }

    public static List<Affordance> Affordances(SharedDeskView desk)
    {
        var list = new List<Affordance> { new(AppId, "Write on the shared desk: open a Form, or put an entry on one", 1, desk.CompanyId, VerbWrite) };
        var now = desk.Now.ToUnixTimeMilliseconds();
        var marks = OnDesk(desk.State)
            .SelectMany(s => s.Items.Select(i => (s.Form, Item: i)))
            .OrderBy(p => p.Item.Due is { } d && d < now ? 0 : 1).ThenBy(p => p.Item.Due ?? long.MaxValue)
            .SelectMany(p => p.Form.Statuses.Where(st => st != p.Item.Status).Select(st => (p.Form, p.Item, To: st)))
            .Take(MarksOffered);
        foreach (var (form, item, to) in marks)
            list.Add(new(AppId, $"Mark \"{WorldStream.Clip(item.Text, 80)}\" on \"{form.Name}\" {to} (it stands at {item.Status})", 1, item.Id, VerbMark + to));
        return list;
    }

    public const string Shape = """{"form": "<the Form's name: one on the desk, or a new one>", "statuses": ["<only for a new Form: its statuses in order, the first where a new entry starts>"], "entry": "<what the entry says, in your words, or none>", "status": "<one of the Form's statuses, or empty for its first>", "due": "<HH:mm if it's for a time today, or empty>"}""";

    public static string Brief(Company company) => $"""
You're at your desk at {company.Name}, writing on the shared desk: the Forms the people here keep, lists whose entries each stand at one of the Form's own statuses. Whatever you write stays on it with the time and your name, and so does every change after.
Write down what you decided, in your own words. Put it on a Form already on the desk when one fits; open a new one only when none does, with a short name and its statuses in order. To move an entry that's already there, name it as it stands and give its new status.
""";

    public static string Listing(DeskState state) => state.Forms.Count == 0
        ? "Nothing is on the shared desk yet."
        : string.Join("\n", state.Forms.Select(f => $"\"{f.Name}\" ({string.Join(" / ", f.Statuses)}){string.Concat(f.Items.TakeLast(12).Select(i => $"\n- [{i.Status}] {i.Text}"))}"));

    private static string Due(DeskItem item, DateTimeOffset now) => item.Due is { } due
        ? $", for {MindRules.At(due, now)}{(due < now.ToUnixTimeMilliseconds() ? " (passed)" : string.Empty)}"
        : string.Empty;

    private static string Last(DeskItem item, SharedDeskView desk)
    {
        if (item.History.Count == 0) return string.Empty;
        var c = item.History[^1];
        var who = c.By is null ? string.Empty : $" by {Name(c.By, desk)}";
        var at = MindRules.At(c.At, desk.Now);
        var what = c.What switch
        {
            DeskRules.Added => $"put on{who} at {at}",
            DeskRules.StatusChanged => $"{c.From} → {c.To}{who} at {at}",
            _ => $"reworded{who} at {at}",
        };
        return $" ({what}{(item.History.Count > 1 ? $", {item.History.Count} changes on record" : string.Empty)})";
    }

    private static string Name(string by, SharedDeskView desk) => string.Equals(by, desk.SelfName, StringComparison.OrdinalIgnoreCase) ? "you" : by;
}

public sealed class SharedDeskApp(IGrainFactory grains, IWorldLlm llm) : IWorldApp
{
    public string Id => SharedDesk.AppId;

    public async Task<AppPerception?> PerceiveAsync(LifeContext ctx, CancellationToken ct)
    {
        if (await AtDeskAsync(ctx) is not { } company) return null;
        var desk = new SharedDeskView(await Desk(ctx).GetAsync(), ctx.Self.Name, ctx.Now, company.Id);
        return new AppPerception(Id, $"The shared desk at {company.Name}", SharedDesk.Render(desk), SharedDesk.Affordances(desk));
    }

    public async Task<ActOutcome?> ActAsync(LifeContext ctx, Affordance affordance, string intent, string? thought, CancellationToken ct)
    {
        if (await AtDeskAsync(ctx) is not { } company) return null;
        if (affordance.Verb is { } verb && verb.StartsWith(SharedDesk.VerbMark, StringComparison.Ordinal))
            return await MarkAsync(ctx, affordance.TargetId, verb[SharedDesk.VerbMark.Length..]);
        return affordance.Verb == SharedDesk.VerbWrite ? await WriteAsync(ctx, company, intent, ct) : null;
    }

    private IDeskGrain Desk(LifeContext ctx) => grains.GetGrain<IDeskGrain>(ctx.PartyId);

    private async Task<Company?> AtDeskAsync(LifeContext ctx)
    {
        var view = await grains.GetGrain<IOccupationGrain>(WorldKeys.Life(ctx.PartyId, ctx.Self.Id)).GetAsync();
        if (!view.OnShift || view.Job?.CompanyId is not { } companyId) return null;
        return await grains.GetGrain<ICompaniesGrain>(ctx.PartyId).GetAsync(companyId) is { } company && CompanyKinds.IsCdu(company.Kind) ? company : null;
    }

    private async Task<ActOutcome?> MarkAsync(LifeContext ctx, Guid? itemId, string status)
    {
        if (itemId is not { } id || DeskRules.FindItem(await Desk(ctx).GetAsync(), id) is not var (form, item)) return null;
        var was = item.Status;
        try
        {
            var marked = await Desk(ctx).SetAsync(form.Id, id, status, ctx.Now.ToUnixTimeMilliseconds(), ctx.Self.Name);
            return marked is null ? null : Marked(marked, form, was);
        }
        catch (ArgumentException e) { return new ActOutcome("hold", $"went to mark an entry on the shared desk, but {e.Message}", form.Id); }
    }

    private async Task<ActOutcome?> WriteAsync(LifeContext ctx, Company company, string intent, CancellationToken ct)
    {
        var grain = Desk(ctx);
        var state = await grain.GetAsync();
        var json = await llm.For(ctx.Self.Id).CompleteJsonAsync(JobComplexity.General,
            $"{WorldLlm.Identity(ctx.Self)}\n\n{SharedDesk.Brief(company)}\nOutput ONLY JSON: {SharedDesk.Shape}",
            $"{SharedDesk.Listing(state)}\n\nWhat you've decided: {intent}", ct, 0.4, new[] { "form" });
        var name = Said(json, "form");
        if (name is null) return new ActOutcome("hold", $"stood at the shared desk at {company.Name} and wrote nothing", company.Id);
        var entry = Said(json, "entry");
        var status = Said(json, "status");
        var statuses = (json?["statuses"] as JsonArray)?.Select(s => s?.ToString() ?? string.Empty).ToList() ?? new List<string>();
        var now = ctx.Now.ToUnixTimeMilliseconds();
        try
        {
            var existed = DeskRules.FindByName(state, name) is not null;
            var form = await grain.EnsureAsync(name, statuses, now, ctx.Self.Name);
            var opened = existed ? null : $"opened \"{form.Name}\" ({string.Join(" / ", form.Statuses)}) on the shared desk at {company.Name}";
            if (entry is null)
                return new ActOutcome("desk", opened ?? $"looked over \"{form.Name}\" on the shared desk and left it as it was", form.Id);
            if (form.Items.FirstOrDefault(i => string.Equals(i.Text, entry, StringComparison.OrdinalIgnoreCase)) is { } there)
            {
                if (status is null || DeskRules.StatusOf(form, status) == there.Status)
                    return new ActOutcome("desk", $"found \"{WorldStream.Clip(there.Text, 80)}\" already on \"{form.Name}\", at {there.Status}, and left it", form.Id);
                var was = there.Status;
                var marked = await grain.SetAsync(form.Id, there.Id, status, now, ctx.Self.Name);
                return marked is null ? null : Marked(marked, form, was);
            }
            var item = await grain.AddAsync(form.Id, entry, status, DeskRules.DueAt(Said(json, "due"), ctx.Now), now, ctx.Self.Name);
            var put = $"put \"{WorldStream.Clip(item.Text, 80)}\" on \"{form.Name}\" at {item.Status}{(item.Due is { } d ? $", for {MindRules.At(d, ctx.Now)}" : string.Empty)}";
            return new ActOutcome("desk", opened is null ? $"{put} on the shared desk at {company.Name}" : $"{opened}, and {put}", form.Id);
        }
        catch (ArgumentException e) { return new ActOutcome("hold", $"tried to write on the shared desk at {company.Name}, but {e.Message}", company.Id); }
    }

    private static ActOutcome Marked(DeskItem item, DeskForm form, string was)
        => new("desk", $"marked \"{WorldStream.Clip(item.Text, 80)}\" on \"{form.Name}\" {item.Status} at the shared desk (it stood at {was})", form.Id);

    private static string? Said(JsonObject? json, string key)
        => json?[key]?.ToString().Trim() is { Length: > 0 } text && !text.Equals("none", StringComparison.OrdinalIgnoreCase) ? text : null;
}
