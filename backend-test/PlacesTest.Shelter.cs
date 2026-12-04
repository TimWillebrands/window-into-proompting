using PartyTown.World;
using PartyTown.World.Places;

namespace BackendTest;

public partial class PlacesTest
{
    [Fact]
    public async Task ShelterSlot_GoesEmpty_Held_Freed_WithASignalEachChange()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var lobby = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Lobby");

        var added = await places.AddShelterSlotAsync(lobby.Id, "walk-in", true);
        Assert.NotNull(added);
        var slot = added;
        Assert.Equal("empty", ShelterRules.StateOf(Assert.Single(await places.GetShelterSlotsAsync(lobby.Id))));

        await places.WorkAtAsync(pieter, lobby.Id);

        Assert.False(await places.TakeShelterSlotAsync(lobby.Id, slot.Id, denise, "Denise"));
        Assert.Equal("empty", ShelterRules.StateOf(Assert.Single(await places.GetShelterSlotsAsync(lobby.Id))));

        await places.MoveAsync(denise, lobby.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();

        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, slot.Id, denise, "Denise"));
        var held = Assert.Single(await places.GetShelterSlotsAsync(lobby.Id));
        Assert.Equal(("held", denise, "Denise"), (ShelterRules.StateOf(held), held.HeldBy, held.HeldByName));
        var claimed = Assert.Single(await WaitForActivitiesAsync(clock, "shelter-claimed"), a => a.Action == "shelter-claimed");
        Assert.Equal(("places", denise, lobby.Id), (claimed.App, claimed.PersonaId, claimed.TargetId));
        await WaitForNotifiedAsync(clock, pieter);

        await places.MoveAsync(pieter, lobby.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();
        Assert.False(await places.TakeShelterSlotAsync(lobby.Id, slot.Id, pieter, "Pieter"));
        Assert.False(await places.ReleaseShelterSlotAsync(lobby.Id, slot.Id, pieter, "Pieter"));

        Assert.True(await places.ReleaseShelterSlotAsync(lobby.Id, slot.Id, denise, "Denise"));
        var freed = Assert.Single(await places.GetShelterSlotsAsync(lobby.Id));
        Assert.Equal(("freed", denise, (Guid?)null), (ShelterRules.StateOf(freed), freed.FreedBy, freed.HeldBy));
        var freedLine = Assert.Single(await WaitForActivitiesAsync(clock, "shelter-freed"), a => a.Action == "shelter-freed");
        Assert.Contains("freed", freedLine.Summary);
        await WaitForNotifiedAsync(clock, pieter);

        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, slot.Id, pieter, "Pieter"));
        Assert.True(await places.ReleaseShelterSlotAsync(lobby.Id, slot.Id, null, null));
        var closed = Assert.Single(await places.GetShelterSlotsAsync(lobby.Id));
        Assert.Equal(ShelterStates.Freed, ShelterRules.StateOf(closed));
        Assert.Null(closed.FreedBy);
        var closingLine = Assert.Single(await WaitForActivitiesAsync(clock, "shelter-freed", "closing"), a => a.Action == "shelter-freed" && a.Summary.Contains("closing"));
        Assert.Contains("closing time", closingLine.Summary);
    }

    private static async Task WaitForNotifiedAsync(IWorldClockGrain clock, Guid who)
    {
        for (var i = 0; i < 40; i++)
        {
            if ((await clock.GetNotifiedAsync()).ContainsKey(who)) return;
            await Task.Delay(50);
        }
    }

    private static async Task<List<WorldActivity>> WaitForActivitiesAsync(IWorldClockGrain clock, string action, string? summaryHas = null)
    {
        for (var i = 0; i < 40; i++)
        {
            var found = (await clock.GetActivitiesAsync(50, null))
                .Where(a => a.Action == action && (summaryHas is null || a.Summary.Contains(summaryHas)))
                .ToList();
            if (found.Count > 0) return found;
            await Task.Delay(50);
        }
        return (await clock.GetActivitiesAsync(50, null)).Where(a => a.Action == action).ToList();
    }

    [Fact]
    public async Task ShelterSlot_HoldExpires_AndFreesTheSlotForTheNextApplicant()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var lobby = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Lobby");
        var added = await places.AddShelterSlotAsync(lobby.Id, "walk-in", true);
        Assert.NotNull(added);
        var slot = added;

        await places.MoveAsync(denise, lobby.Id, "sofas");
        await places.MoveAsync(pieter, lobby.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();

        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, slot.Id, denise, "Denise"));
        Assert.Equal(ShelterStates.Held, ShelterRules.StateOf(Assert.Single(await places.GetShelterSlotsAsync(lobby.Id))));

        _fx.Time.Advance(TimeSpan.FromMilliseconds(ShelterRules.HoldWindowMs + TimeSpan.FromMinutes(5).TotalMilliseconds));
        await places.WorkAtAsync(pieter, lobby.Id);

        var expired = Assert.Single(await places.GetShelterSlotsAsync(lobby.Id));
        Assert.Equal(ShelterStates.Freed, ShelterRules.StateOf(expired));
        Assert.Null(expired.HeldBy);
        var freedLine = Assert.Single(await WaitForActivitiesAsync(clock, "shelter-freed"), a => a.Summary.Contains("hold expired"));
        Assert.Contains("was held by Denise", freedLine.Summary);

        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, slot.Id, pieter, "Pieter"));
        Assert.False(await places.TakeShelterSlotAsync(lobby.Id, slot.Id, denise, "Denise"));
        Assert.False(await places.ReleaseShelterSlotAsync(lobby.Id, slot.Id, denise, "Denise"));
    }

    [Fact]
    public async Task ShelterSlot_HoldSurvivesTheWindow_OnlyExpiryReleasesOthersSlots()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var lobby = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Lobby");
        var added = await places.AddShelterSlotAsync(lobby.Id, "walk-in", true);
        Assert.NotNull(added);
        var first = added;
        var second = await places.AddShelterSlotAsync(lobby.Id, "bench", true);
        Assert.NotNull(second);

        await places.MoveAsync(denise, lobby.Id, "sofas");
        await places.MoveAsync(pieter, lobby.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();

        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, first.Id, denise, "Denise"));

        _fx.Time.Advance(TimeSpan.FromMilliseconds(ShelterRules.HoldWindowMs - TimeSpan.FromMinutes(1).TotalMilliseconds));
        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, second!.Id, pieter, "Pieter"));
        await places.WorkAtAsync(pieter, lobby.Id);
        var justInside = await places.GetShelterSlotsAsync(lobby.Id);
        Assert.All(justInside, s => Assert.Equal(ShelterStates.Held, ShelterRules.StateOf(s)));

        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.WorkAtAsync(pieter, lobby.Id);
        var after = await places.GetShelterSlotsAsync(lobby.Id);
        var released = Assert.Single(after, s => ShelterRules.StateOf(s) == ShelterStates.Freed);
        Assert.Equal(first.Id, released.Id);
        Assert.Null(released.HeldBy);
        var stillHeld = Assert.Single(after, s => ShelterRules.StateOf(s) == ShelterStates.Held);
        Assert.Equal((second.Id, pieter), (stillHeld.Id, stillHeld.HeldBy));

        var freed = Assert.Single(await WaitForActivitiesAsync(clock, "shelter-freed"), a => a.Summary.Contains("hold expired"));
        Assert.Contains("was held by Denise", freed.Summary);
    }

    [Fact]
    public void ShelterRules_SlotGates_AndReleaseIsHoldersOrClosing()
    {
        var slot = new ShelterSlot { Name = "joop", Open = true };
        Assert.Equal(ShelterStates.Empty, ShelterRules.StateOf(slot));
        Assert.True(ShelterRules.CanTake(slot));
        Assert.False(ShelterRules.CanRelease(slot, null));

        ShelterRules.Take(slot, Guid.NewGuid(), "Eiko", 100);
        Assert.Equal(ShelterStates.Held, ShelterRules.StateOf(slot));
        Assert.False(ShelterRules.CanTake(slot));
        Assert.False(ShelterRules.CanRelease(slot, Guid.NewGuid()));
        Assert.True(ShelterRules.CanRelease(slot, slot.HeldBy));
        Assert.True(ShelterRules.CanRelease(slot, null));

        ShelterRules.Release(slot, null, null, 200);
        Assert.Equal(ShelterStates.Freed, ShelterRules.StateOf(slot));
        Assert.True(ShelterRules.CanTake(slot));

        var shut = new ShelterSlot { Open = false };
        Assert.False(ShelterRules.CanTake(shut));
    }

    [Fact]
    public async Task ShelterSlot_ClaimRefusedWhileTheLeakIsOpen_AcceptedAfterItIsCleared()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var cafe = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Café");
        var slot = await places.AddShelterSlotAsync(cafe.Id, "walk-in", true);
        Assert.NotNull(slot);

        await places.MoveAsync(denise, cafe.Id, "counter");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();

        await places.WarnLeakAsync(cafe.Id, null);

        Assert.False(await places.TakeShelterSlotAsync(cafe.Id, slot!.Id, denise, "Denise"));
        var slots = await places.GetShelterSlotsAsync(cafe.Id);
        Assert.Null(Assert.Single(slots).HeldBy);
        var refused = Assert.Single(await WaitForActivitiesAsync(clock, "shelter-refused"), a => a.Action == "shelter-refused");
        Assert.Contains("gas leak", refused.Summary);

        Assert.True(await places.ClearLeakAsync(cafe.Id, denise, "Denise"));
        Assert.True(await places.TakeShelterSlotAsync(cafe.Id, slot.Id, denise, "Denise"));
        var held = Assert.Single(await places.GetShelterSlotsAsync(cafe.Id));
        Assert.Equal(denise, held.HeldBy);
    }

    [Fact]
    public async Task ShelterSlot_HoldSurvivesTheLeak_ReleaseAndExpiryStillWork()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var lobby = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Lobby");
        var held = await places.AddShelterSlotAsync(lobby.Id, "walk-in", true);
        Assert.NotNull(held);
        var other = await places.AddShelterSlotAsync(lobby.Id, "second", true);
        Assert.NotNull(other);

        await places.MoveAsync(denise, lobby.Id, "sofas");
        await places.MoveAsync(pieter, lobby.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();
        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, held!.Id, pieter, "Pieter"));
        Assert.True(await places.TakeShelterSlotAsync(lobby.Id, other!.Id, denise, "Denise"));

        await places.WarnLeakAsync(lobby.Id, null);
        Assert.True(await places.ReleaseShelterSlotAsync(lobby.Id, other.Id, denise, "Denise"));
        Assert.Null(Assert.Single(await places.GetShelterSlotsAsync(lobby.Id), s => s.Id == other.Id).HeldBy);
        Assert.Contains(await WaitForActivitiesAsync(clock, "shelter-freed"), a => a.Summary.Contains("Denise frees"));

        Assert.False(await places.TakeShelterSlotAsync(lobby.Id, other.Id, denise, "Denise"));
        _fx.Time.Advance(TimeSpan.FromMilliseconds(ShelterRules.HoldWindowMs + TimeSpan.FromMinutes(1).TotalMilliseconds));
        await places.WorkAtAsync(pieter, lobby.Id);
        Assert.Null(Assert.Single(await places.GetShelterSlotsAsync(lobby.Id), s => s.Id == held.Id).HeldBy);
        Assert.Contains(await WaitForActivitiesAsync(clock, "shelter-freed"), a => a.Summary.Contains("hold expired"));
    }
}
