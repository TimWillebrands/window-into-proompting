using PartyTown.Grains;
using PartyTown.World;
using PartyTown.World.Places;

namespace BackendTest;

public partial class PlacesTest
{
    [Fact]
    public async Task LeakWarning_MarksUnsafe_CutsGasAndWarnsOnlyThosePresent_UntilCleared()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var lobby = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Café");

        await places.MoveAsync(pieter, lobby.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();

        var present = await places.WarnLeakAsync(lobby.Id, null);
        Assert.Equal(new[] { pieter }, present);

        var after = (await places.GetSnapshotAsync()).Places.Single(p => p.Id == lobby.Id);
        Assert.True(after.LeakUnsafe, "coffee bar must read unsafe, not cleared");
        Assert.False(await places.ClearLeakAsync(Guid.NewGuid(), denise, "Denise"));

        var machine = (await places.GetSnapshotAsync()).Furni.Single(v => v.PlaceId == lobby.Id && v.Name == "the espresso machine");
        Assert.Equal("the espresso machine's gas supply is cut", machine.Notable);
        Assert.Null(machine.UseLabel);

        var warned = Assert.Single(await WaitForActivitiesAsync(clock, "leak-warning"), a => a.Action == "leak-warning");
        Assert.Equal(lobby.Id, warned.TargetId);

        await WaitForNotifiedAsync(clock, pieter);
        Assert.False((await clock.GetNotifiedAsync()).ContainsKey(denise), "denise is not in the lobby and must not be warned");

        Assert.NotNull(after.TalkRoomId!);
        var room = _fx.GrainFactory.GetGrain<IChatGroupGrain>(after.TalkRoomId!.Value);
        Assert.Equal(new[] { pieter }, await room.GetParticipantIdsAsync());
        Assert.Contains(await room.GetRecentMessagesAsync(10), m => m.Content.Contains("Gas-leak warning"));

        Assert.False(await places.ClearLeakAsync(lobby.Id, null, null), "no one may clear the leak");

        Assert.True(await places.ClearLeakAsync(lobby.Id, denise, "Denise"));
        var safe = (await places.GetSnapshotAsync()).Places.Single(p => p.Id == lobby.Id);
        Assert.False(safe.LeakUnsafe);
        var restored = (await places.GetSnapshotAsync()).Furni.Single(v => v.PlaceId == lobby.Id && v.Name == "the espresso machine");
        Assert.Null(restored.Notable);
        Assert.Equal("Make yourself a coffee at the espresso machine", restored.UseLabel);
        var cleared = Assert.Single(await WaitForActivitiesAsync(clock, "leak-cleared"), a => a.Action == "leak-cleared");
        Assert.Contains("Denise", cleared.Summary);

        Assert.True(await places.WarnLeakAsync(lobby.Id, null).ContinueWith(t => t.Result.Count == 1));
        var again = (await places.GetSnapshotAsync()).Places.Single(p => p.Id == lobby.Id);
        Assert.True(again.LeakUnsafe);
        var rewarned = (await places.GetSnapshotAsync()).Furni.Single(v => v.PlaceId == lobby.Id && v.Name == "the espresso machine");
        Assert.Null(rewarned.UseLabel);
    }

    [Fact]
    public async Task LeakStaysRaised_UntilAnExplicitClear_NoTimerReleasesIt()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var cafe = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Café");

        await places.MoveAsync(denise, cafe.Id, "counter");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();
        await places.WarnLeakAsync(cafe.Id, "counter");

        _fx.Time.Advance(TimeSpan.FromMilliseconds(ShelterRules.HoldWindowMs + TimeSpan.FromHours(8).TotalMilliseconds));
        await places.WorkAtAsync(denise, cafe.Id);
        await places.GetSnapshotAsync();

        var unsafe_ = (await places.GetSnapshotAsync()).Places.Single(p => p.Id == cafe.Id);
        Assert.True(unsafe_.LeakUnsafe, "the leak must stay raised past the hold window and normal readings");
        var machine = (await places.GetSnapshotAsync()).Furni.Single(v => v.PlaceId == cafe.Id && v.Name == "the espresso machine");
        Assert.Equal("the espresso machine's gas supply is cut", machine.Notable);
        Assert.Null(machine.UseLabel);

        Assert.True(await places.ClearLeakAsync(cafe.Id, denise, "Denise"));
        var safe = (await places.GetSnapshotAsync()).Places.Single(p => p.Id == cafe.Id);
        Assert.False(safe.LeakUnsafe);
        var restored = (await places.GetSnapshotAsync()).Furni.Single(v => v.PlaceId == cafe.Id && v.Name == "the espresso machine");
        Assert.Equal("Make yourself a coffee at the espresso machine", restored.UseLabel);
        Assert.Null(restored.Notable);
        Assert.Contains(await WaitForActivitiesAsync(clock, "leak-cleared"), a => a.TargetId == cafe.Id);
    }
}
