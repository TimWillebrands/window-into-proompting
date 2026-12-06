using System.Collections.Concurrent;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.Auth;
using PartyTown.World.Apps;

namespace PartyTown.World.Mind;

public sealed class Minds(IGrainFactory grains, IWorldLlm llm, ILogger<Minds> logger)
{
    public static readonly TimeSpan SwitchFor = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan PrivyFor = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<Guid, (bool On, DateTimeOffset At)> _switches = new();
    private readonly ConcurrentDictionary<Guid, (string? Privy, DateTimeOffset At)> _rooms = new();
    private readonly ConcurrentDictionary<string, byte> _folding = new();

    private IPersonaMindGrain Grain(Guid partyId, Guid personaId) => grains.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, personaId));

    public async Task<bool> OnAsync(Guid partyId)
    {
        var now = DateTimeOffset.UtcNow;
        if (_switches.TryGetValue(partyId, out var known) && now - known.At < SwitchFor) return known.On;
        try
        {
            var on = (await grains.GetGrain<IWorldClockGrain>(partyId).GetStatusAsync()).Mind;
            _switches[partyId] = (on, now);
            return on;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Mind switch unreadable for {PartyId}", partyId);
            return false;
        }
    }

    public async Task<MindSnapshot?> ReadAsync(Guid partyId, Guid personaId)
    {
        if (!await OnAsync(partyId)) return null;
        try { return await Grain(partyId, personaId).GetAsync(); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Mind unreadable for {PersonaId}", personaId);
            return null;
        }
    }

    public async Task NoteAsync(Guid partyId, Guid personaId, params MindEntry[] entries)
    {
        if (entries.Length == 0 || !await OnAsync(partyId)) return;
        try { await Grain(partyId, personaId).NoteAsync(entries.ToList()); }
        catch (Exception ex) { logger.LogWarning(ex, "Noting {Count} entries in the Mind of {PersonaId} failed", entries.Length, personaId); }
    }

    public async Task<bool> SeedAsync(Guid partyId, Guid personaId, IEnumerable<MindEntry> entries)
    {
        if (!await OnAsync(partyId)) return false;
        try { return await Grain(partyId, personaId).SeedAsync(entries.ToList()); }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Seeding the Mind of {PersonaId} failed", personaId);
            return false;
        }
    }

    public async Task<string?> PrivyAsync(Guid partyId, Guid chatGroupId)
    {
        if (chatGroupId == Guid.Empty) return null;
        var key = MindRules.PrivyOf(chatGroupId);
        var now = DateTimeOffset.UtcNow;
        if (_rooms.TryGetValue(chatGroupId, out var known) && now - known.At < PrivyFor) return known.Privy;
        try
        {
            var group = (await grains.GetGrain<IPartyGrain>(partyId).GetChatGroups()).FirstOrDefault(g => g.Id == chatGroupId);
            if (group is null) return key;
            if (group.Kind is ChatGroupKinds.Direct or ChatGroupKinds.Group)
                group = group with { MemberIds = await Conversations.MembersAsync(grains, group) };
            if (AccessRules.PrivateMembers(group, await grains.HumansAsync(partyId)) is null) return null;
            _rooms[chatGroupId] = (key, now);
            return key;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Privacy of room {ChatGroupId} unknown; treating it as private", chatGroupId);
            return key;
        }
    }

    public async Task MulledAsync(Guid partyId, Guid personaId, long at, bool fruitless, IEnumerable<string> offered)
    {
        try
        {
            if (!await OnAsync(partyId)) return;
            await Grain(partyId, personaId).MulledAsync(at, fruitless, offered.ToList());
        }
        catch (Exception ex) { logger.LogWarning(ex, "Recording a mull for {PersonaId} failed", personaId); }
    }

    public async Task TidyAsync(Guid partyId, CastMember self, bool atRest, CancellationToken ct = default)
    {
        var key = WorldKeys.Life(partyId, self.Id);
        if (!_folding.TryAdd(key, 0)) return;
        try
        {
            if (!await OnAsync(partyId)) return;
            var grain = Grain(partyId, self.Id);
            var mind = await grain.GetAsync();
            var now = DateTimeOffset.UtcNow;
            if (MindRules.FoldUpTo(mind, atRest, now) is not { } upTo) return;
            var folded = mind.Entries.Where(e => e.Ts <= upTo).ToList();
            var foldable = folded.Where(e => e.Privy is null).ToList();
            if (foldable.Count == 0)
            {
                await grain.FoldAsync(upTo, null, mind.Epoch);
                logger.LogInformation("Mind fold for {Name}: {Count} entries dropped, none to keep", self.Name, folded.Count);
                return;
            }
            var gist = await GistAsync(self, mind.Gist, foldable, now, ct);
            if (gist is null && mind.Entries.Count < MindRules.FoldAlways) return;
            await grain.FoldAsync(upTo, gist, mind.Epoch);
            logger.LogInformation("Mind fold for {Name}: {Count} entries folded, gist {Length} chars", self.Name, folded.Count, gist?.Length ?? 0);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Mind fold failed for {Name}", self.Name);
        }
        finally
        {
            _folding.TryRemove(key, out _);
        }
    }

    private async Task<string?> GistAsync(CastMember self, string? gist, IReadOnlyList<MindEntry> foldable, DateTimeOffset now, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(MindRules.FoldBudget);
        try
        {
            var said = await llm.For(self.Id).CompleteAsync(JobComplexity.CharacterThoughts,
                MindRules.FoldBrief(WorldLlm.Identity(self)), MindRules.FoldMaterial(gist, foldable, now), budget.Token, MindRules.FoldTemperature);
            return MindRules.ClipGist(said);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Mind fold call failed for {Name}", self.Name);
            return null;
        }
    }
}
