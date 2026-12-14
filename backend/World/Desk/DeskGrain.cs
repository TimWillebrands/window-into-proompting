using Orleans;

namespace PartyTown.World.Desk;

[Alias("PartyTown.World.Desk.IDeskGrain")]
public interface IDeskGrain : IGrainWithGuidKey
{
    [Alias("GetAsync")] Task<DeskState> GetAsync();
    [Alias("EnsureAsync")] Task<DeskForm> EnsureAsync(string name, List<string> statuses, long now);
    [Alias("AddAsync")] Task<DeskItem> AddAsync(Guid formId, string text, string? status, long? due, long now);
    [Alias("SetAsync")] Task<DeskItem?> SetAsync(Guid formId, Guid itemId, string status, long now);
    [Alias("SetTextAsync")] Task<DeskItem?> SetTextAsync(Guid formId, Guid itemId, string text, long now);
}

public sealed class DeskGrain(
    [PersistentState(stateName: "desk", storageName: "parties")]
    IPersistentState<DeskState> state)
    : Grain, IDeskGrain
{
    public Task<DeskState> GetAsync() => Task.FromResult(state.State);

    public async Task<DeskForm> EnsureAsync(string name, List<string> statuses, long now)
    {
        var form = DeskRules.Ensure(state.State, name, statuses, now);
        await state.WriteStateAsync();
        return form;
    }

    public async Task<DeskItem> AddAsync(Guid formId, string text, string? status, long? due, long now)
    {
        var form = DeskRules.Find(state.State, formId) ?? throw new ArgumentException("No Form by that id is on the desk.");
        var item = DeskRules.Add(form, text, status, due, now);
        await state.WriteStateAsync();
        return item;
    }

    public async Task<DeskItem?> SetAsync(Guid formId, Guid itemId, string status, long now)
    {
        var form = DeskRules.Find(state.State, formId);
        if (form is null) return null;
        var item = DeskRules.Set(form, itemId, status, now);
        if (item is not null) await state.WriteStateAsync();
        return item;
    }

    public async Task<DeskItem?> SetTextAsync(Guid formId, Guid itemId, string text, long now)
    {
        var form = DeskRules.Find(state.State, formId);
        if (form is null) return null;
        var item = DeskRules.SetText(form, itemId, text, now);
        if (item is not null) await state.WriteStateAsync();
        return item;
    }
}
