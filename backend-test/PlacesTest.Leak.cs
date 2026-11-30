using PartyTown.Grains;
using PartyTown.World;
using PartyTown.World.Places;

namespace BackendTest;

public partial class PlacesTest
{
    [Fact]
    public async Task LeakWarning_WarnsOnlyThosePresent_MarksAreaCleared_ShowsOnDesks()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var places = _fx.Places(partyId);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var lobby = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Lobby");

        await places.MoveAsync(pieter, lobby.Id, "sofas");
        _fx.Time.Advance(TimeSpan.FromMinutes(2));
        await places.GetSnapshotAsync();

        var present = await places.WarnLeakAsync(lobby.Id, null);
        Assert.Equal(new[] { pieter }, present);

        var after = (await places.GetSnapshotAsync()).Places.Single(p => p.Id == lobby.Id);
        Assert.True(after.LeakWarnedAt > 0, "espresso area should show as cleared");

        var warned = Assert.Single(await WaitForActivitiesAsync(clock, "leak-warning"), a => a.Action == "leak-warning");
        Assert.Equal(lobby.Id, warned.TargetId);

        await WaitForNotifiedAsync(clock, pieter);
        Assert.False((await clock.GetNotifiedAsync()).ContainsKey(denise), "denise is not in the lobby and must not be warned");

        Assert.NotNull(after.TalkRoomId);
        var room = _fx.GrainFactory.GetGrain<IChatGroupGrain>(after.TalkRoomId!.Value);
        var participants = await room.GetParticipantIdsAsync();
        Assert.Equal(new[] { pieter }, participants);
        Assert.Contains(await room.GetRecentMessagesAsync(10), m => m.Content.Contains("Gas-leak warning"));
    }
}
