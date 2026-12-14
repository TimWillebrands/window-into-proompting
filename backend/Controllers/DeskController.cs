using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PartyTown.Grains;
using PartyTown.Services.Auth;
using PartyTown.World.Desk;

namespace PartyTown.Controllers;

[ApiController]
public sealed class DeskController(IGrainFactory grains) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet("worlds/{partyId:guid}/desk")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<DeskState>> Get(Guid partyId)
        => Ok(await grains.GetGrain<IDeskGrain>(partyId).GetAsync());

    [Authorize(Policy = ClerkAuth.AdminPolicy)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [HttpPost("worlds/{partyId:guid}/desk/forms")]
    public async Task<ActionResult<DeskForm>> Ensure(Guid partyId, [FromBody] DeskFormRequest request)
    {
        try
        {
            return Ok(await grains.GetGrain<IDeskGrain>(partyId).EnsureAsync(request.Name, request.Statuses ?? new List<string>(), Now()));
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
    }

    [Authorize(Policy = ClerkAuth.AdminPolicy)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [HttpPost("worlds/{partyId:guid}/desk/forms/{formId:guid}/items")]
    public async Task<ActionResult<DeskItem>> Add(Guid partyId, Guid formId, [FromBody] DeskItemRequest request)
    {
        try
        {
            return Ok(await grains.GetGrain<IDeskGrain>(partyId).AddAsync(formId, request.Text, request.Status, request.Due, Now()));
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
    }

    [Authorize(Policy = ClerkAuth.AdminPolicy)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [HttpPost("worlds/{partyId:guid}/desk/forms/{formId:guid}/items/{itemId:guid}/status")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeskItem>> SetStatus(Guid partyId, Guid formId, Guid itemId, [FromBody] DeskStatusRequest request)
    {
        try
        {
            var item = await grains.GetGrain<IDeskGrain>(partyId).SetAsync(formId, itemId, request.Status, Now());
            return item is null ? NotFound() : Ok(item);
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
    }

    [Authorize(Policy = ClerkAuth.AdminPolicy)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [HttpPost("worlds/{partyId:guid}/desk/forms/{formId:guid}/items/{itemId:guid}/text")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DeskItem>> SetText(Guid partyId, Guid formId, Guid itemId, [FromBody] DeskTextRequest request)
    {
        try
        {
            var item = await grains.GetGrain<IDeskGrain>(partyId).SetTextAsync(formId, itemId, request.Text, Now());
            return item is null ? NotFound() : Ok(item);
        }
        catch (ArgumentException e) { return BadRequest(e.Message); }
    }

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}

public sealed record DeskFormRequest(string Name, List<string>? Statuses);
public sealed record DeskItemRequest(string Text, string? Status, long? Due);
public sealed record DeskStatusRequest(string Status);
public sealed record DeskTextRequest(string Text);
