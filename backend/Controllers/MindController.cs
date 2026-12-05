using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.Auth;
using PartyTown.World;
using PartyTown.World.Mind;

namespace PartyTown.Controllers;

[ApiController]
[Route("worlds/{partyId:guid}")]
public sealed class MindController(IGrainFactory grains) : ControllerBase
{
    [Authorize(Policy = ClerkAuth.AdminPolicy)]
    [HttpGet("minds/{personaId:guid}")]
    [ProducesResponseType<MindRead>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MindRead>> GetMind(Guid partyId, Guid personaId)
        => await MindRead.ReadAsync(grains, partyId, personaId) is { } mind ? Ok(mind) : NotFound();
}

public sealed record MindRead(Guid PersonaId, string Name, bool On, string? Gist, long? GistAt, long? MulledAt, int MullFruitless, List<MindEntryRead> Entries)
{
    public static async Task<MindRead?> ReadAsync(IGrainFactory grains, Guid partyId, Guid personaId)
    {
        if (personaId == Narrator.PersonaId) return null;
        var link = (await grains.GetGrain<IPartyGrain>(partyId).GetParty()).Participants.FirstOrDefault(p => p.Id == personaId);
        if (link is null) return null;
        var on = (await grains.GetGrain<IWorldClockGrain>(partyId).GetStatusAsync()).Mind;
        var mind = await grains.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, personaId)).GetAsync();
        return Of(personaId, link.Name, on, mind);
    }

    public static MindRead Of(Guid personaId, string name, bool on, MindSnapshot mind) => new(
        personaId, name, on,
        string.IsNullOrWhiteSpace(mind.Gist) ? null : mind.Gist,
        string.IsNullOrWhiteSpace(mind.Gist) || mind.GistAt == 0 ? null : mind.GistAt,
        mind.MulledAt == 0 ? null : mind.MulledAt,
        mind.MullFruitless,
        mind.Entries.OrderBy(e => e.Ts).Select(MindEntryRead.Of).ToList());
}

public sealed record MindEntryRead(long Ts, string Kind, string Side, string Text, string? Intent, string? Heard, string? Where, bool Privy, string? Action, bool Declined)
{
    public const string Own = "own";
    public const string World = "world";

    public static MindEntryRead Of(MindEntry e)
        => new(e.Ts, e.Kind, MindKinds.Own(e.Kind) ? Own : World, e.Text, e.Intent, e.Heard, e.Where, e.Privy is not null, e.Action, e.Declined);
}
