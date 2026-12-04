using PartyTown.Grains;
using PartyTown.Model;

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
        place.LeakAt = now;
        place.LeakClearedAt = null;
        place.LeakClearedBy = null;
        foreach (var f in place.Furni.Where(f => f.Kind == FurniKinds.Coffee)) f.GasCut = true;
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
        _ = RecordLeakSignalAsync(place, now, "leak-warning", $"{place.Name} raises a gas-leak warning at the coffee-bar fitting", null, null);
        return present;
    }

    public async Task<bool> ClearLeakAsync(Guid placeId, Guid? by, string? byName)
    {
        await SettleAsync();
        if (by is null) return false;
        if (Find(placeId) is not { } place || !place.LeakUnsafe) return false;
        var now = Now();
        place.LeakClearedAt = now;
        place.LeakClearedBy = by;
        foreach (var f in place.Furni.Where(f => f.Kind == FurniKinds.Coffee)) f.GasCut = false;
        await SaveAsync();
        await PublishPlaceAsync(place);
        _ = RecordLeakSignalAsync(place, now, "leak-cleared",
            $"the coffee-bar fitting at {place.Name} is repaired and the leak is cleared ({byName ?? "someone"} clears)", by, byName);
        return true;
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

    private async Task RecordLeakSignalAsync(Place place, long now, string action, string summary, Guid? who, string? whoName)
    {
        try
        {
            var clock = GrainFactory.GetGrain<IWorldClockGrain>(this.GetPrimaryKey());
            await clock.RecordAsync(new WorldActivity
            {
                Ts = now,
                PersonaId = who ?? Narrator.PersonaId,
                PersonaName = whoName ?? Narrator.DisplayName,
                App = "places",
                Action = action,
                Summary = summary,
                TargetId = place.Id,
            });
        }
        catch (Exception ex) { logger.LogDebug(ex, "Leak signal record failed for {Place}", place.Id); }
    }
}
