using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.World;

namespace PartyTown.World.Places;

public sealed partial class PlacesGrain
{
    private const string LeakWarningText =
        "Gas-leak warning: the pipe fitting by the coffee bar needs checking — leave the espresso area now.";

    public async Task<List<Guid>> WarnLeakAsync(Guid placeId, string? spotId)
    {
        await SettleAsync();
        if (Find(placeId) is not { } place) return new List<Guid>();
        var now = Now();
        var present = Occupants(placeId)
            .Where(b => spotId is null || (b.DestSpotId ?? b.SpotId) == spotId)
            .Select(b => b.ParticipantId)
            .Distinct()
            .ToList();
        place.LeakWarnedAt = now;
        await SaveAsync();
        await PublishPlaceAsync(place);

        try
        {
            await SyncTalkRoomAsync(placeId);
            if (place.TalkRoomId is { } room)
                await GrainFactory.GetGrain<IChatGroupGrain>(room).WarnEveryoneAsync(LeakWarningText);
        }
        catch (Exception ex) { logger.LogDebug(ex, "Leak warning chat failed for {Place}", placeId); }

        _ = WarnDesksAsync(present, now);
        _ = RecordLeakSignalAsync(place, now);
        return present;
    }

    private async Task WarnDesksAsync(List<Guid> present, long now)
    {
        if (present.Count == 0) return;
        try
        {
            var clock = GrainFactory.GetGrain<IWorldClockGrain>(this.GetPrimaryKey());
            await clock.NotifyAsync(present);
        }
        catch (Exception ex) { logger.LogDebug(ex, "Leak warning desks failed at {Ts}", now); }
    }

    private async Task RecordLeakSignalAsync(Place place, long now)
    {
        try
        {
            var clock = GrainFactory.GetGrain<IWorldClockGrain>(this.GetPrimaryKey());
            await clock.RecordAsync(new WorldActivity
            {
                Ts = now,
                PersonaId = Narrator.PersonaId,
                PersonaName = Narrator.DisplayName,
                App = "places",
                Action = "leak-warning",
                Summary = $"{place.Name} raises a gas-leak warning at the coffee-bar fitting",
                TargetId = place.Id,
            });
        }
        catch (Exception ex) { logger.LogDebug(ex, "Leak signal record failed for {Place}", place.Id); }
    }
}
