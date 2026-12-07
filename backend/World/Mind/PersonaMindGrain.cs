using Orleans.Concurrency;

namespace PartyTown.World.Mind;

public sealed class PersonaMindGrain(
    [PersistentState(stateName: "mind", storageName: "parties")]
    IPersistentState<MindState> state)
    : Grain, IPersonaMindGrain
{
    public async Task NoteAsync(List<MindEntry> entries)
    {
        if (Note(entries)) await state.WriteStateAsync();
    }

    public async Task<bool> SeedAsync(List<MindEntry> entries)
    {
        if (state.State.Seeded) return false;
        state.State.Seeded = true;
        Note(entries);
        await state.WriteStateAsync();
        return true;
    }

    private bool Note(List<MindEntry> entries)
    {
        var mind = state.State;
        var noted = false;
        foreach (var entry in entries.Select(MindRules.Clip).OrderBy(e => e.Ts))
        {
            if (entry.Kind == MindKinds.Body && entry.Text.Length == 0)
            {
                noted |= mind.Body is not null;
                mind.Body = null;
                continue;
            }
            if (entry.Text.Length == 0) continue;
            if (entry.Key is { Length: > 0 } key)
            {
                if (entry.Ts <= mind.FoldedTo || mind.Seen.Contains(key) || mind.Entries.Any(e => e.Key == key)) continue;
                mind.Seen.Add(key);
            }
            if (entry.Kind == MindKinds.Body)
            {
                if (entry.Text == mind.Body) continue;
                mind.Body = entry.Text;
            }
            var at = mind.Entries.FindLastIndex(e => e.Ts <= entry.Ts) + 1;
            mind.Entries.Insert(at, entry);
            noted = true;
        }
        if (mind.Seen.Count > MindRules.SeenKept) mind.Seen.RemoveRange(0, mind.Seen.Count - MindRules.SeenKept);
        if (mind.Entries.Count > MindRules.MaxEntries)
        {
            var over = mind.Entries.Count - MindRules.MaxEntries;
            mind.FoldedTo = Math.Max(mind.FoldedTo, mind.Entries[over - 1].Ts);
            mind.Entries.RemoveRange(0, over);
        }
        return noted;
    }

    public Task<MindSnapshot> GetAsync() => Task.FromResult(MindSnapshot.Of(state.State));

    public async Task FoldAsync(long upTo, string? gist, int epoch)
    {
        if (epoch != state.State.Epoch) return;
        state.State.Entries.RemoveAll(e => e.Ts <= upTo);
        state.State.FoldedTo = Math.Max(state.State.FoldedTo, upTo);
        if (MindRules.ClipGist(gist) is { } kept)
        {
            state.State.Gist = kept;
            state.State.GistAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
        await state.WriteStateAsync();
    }

    public async Task MulledAsync(long at, bool fruitless, List<string> offered)
    {
        var mind = state.State;
        mind.MulledAt = at;
        mind.MullFruitless = fruitless ? mind.MullFruitless + 1 : 0;
        foreach (var key in offered.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct())
        {
            mind.Offered.RemoveAll(o => o.Key == key);
            mind.Offered.Add(new MindOffer { Key = key, At = at });
        }
        if (mind.Offered.Count > MindRules.OfferedKept) mind.Offered.RemoveRange(0, mind.Offered.Count - MindRules.OfferedKept);
        await state.WriteStateAsync();
    }

    public async Task ClearAsync()
    {
        state.State = new MindState { Seeded = true, Epoch = state.State.Epoch + 1 };
        await state.WriteStateAsync();
    }
}

[Alias("PartyTown.World.Mind.IPersonaMindGrain")]
public interface IPersonaMindGrain : IGrainWithStringKey
{
    [Alias("NoteAsync")] Task NoteAsync(List<MindEntry> entries);
    [AlwaysInterleave, Alias("GetAsync")] Task<MindSnapshot> GetAsync();
    [Alias("SeedAsync")] Task<bool> SeedAsync(List<MindEntry> entries);
    [Alias("FoldAsync")] Task FoldAsync(long upTo, string? gist, int epoch);
    [Alias("MulledAsync")] Task MulledAsync(long at, bool fruitless, List<string> offered);
    [Alias("ClearAsync")] Task ClearAsync();
}
