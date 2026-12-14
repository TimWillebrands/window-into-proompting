using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.Memory;

namespace PartyTown.World.Self;

public static class PersonaRecall
{
    public static async Task<RecallBeat> ForBeatAsync(
        IMemoryRepository repository, IGrainFactory grains, BeatAnchors at, int memoryLimit, int stanceLimit, ILogger logger, CancellationToken ct,
        CastMember? speaker = null)
    {
        IReadOnlyList<CastMember>? cast = null;
        if (speaker is not null || memoryLimit > 0)
        {
            try
            {
                if (speaker is null) cast = await grains.GetGrain<IPartyGrain>(at.PartyId).GetCastAsync();
                if ((speaker ?? cast?.FirstOrDefault(c => c.Id == at.PersonaId)) is { } who)
                    await Bents.EnsureKnownAsync(grains, who);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Recall standpoint unread for {PersonaId}", at.PersonaId);
            }
        }

        var beat = await repository.RecallBeatAsync(at, memoryLimit, stanceLimit, logger, ct);
        try
        {
            if (beat.Memories.Count > 0)
            {
                cast ??= await grains.GetGrain<IPartyGrain>(at.PartyId).GetCastAsync();
                beat = RecallVariety.Apply(beat, cast.Select(c => c.Name).ToList());
            }
            var stale = await grains.GetGrain<IWorldVoiceGrain>(at.PartyId).GetStaleWordsAsync(at.PersonaId);
            return StaleRecall.Apply(beat, stale);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Stale recall filter failed");
            return beat;
        }
    }
}
