using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.Auth;
using PartyTown.World;
using PartyTown.World.Work;
using PartyTown.World.Work.Cdu;
using PartyTown.World.Work.Companies;

namespace PartyTown.Controllers;

[ApiController]
[Route("worlds/{partyId:guid}/works")]
public sealed class WorksController(IGrainFactory grains, ICdu cdu, WorksSite site, Desks desks, Actors actors) : ControllerBase
{
    private const int HealthWindow = 300;

    private ITrackerGrain Tracker(Guid partyId) => grains.GetGrain<ITrackerGrain>(partyId);

    [AllowAnonymous]
    [HttpGet]
    [ProducesResponseType<WorksOverview>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WorksOverview>> GetWorks(Guid partyId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var company = await site.CompanyAsync(partyId);
        var state = await Tracker(partyId).GetAsync();
        var status = await site.StatusAsync(ct);
        var benches = new List<BenchSummary>();
        foreach (var person in company is null ? new List<ParticipantView>() : await desks.StaffAsync(partyId, company.Id))
        {
            var job = await grains.GetGrain<IOccupationGrain>(WorldKeys.Life(partyId, person.Id)).GetAsync();
            var sitting = TicketRules.AtBench(state, person.Id, now.ToUnixTimeMilliseconds());
            var last = state.Stints.LastOrDefault(s => s.Who == person.Id && s.Id != sitting?.Id);
            benches.Add(new BenchSummary(person.Id, person.Name, job.Job?.Title ?? string.Empty, job.OnShift, sitting is null ? null : Of(sitting, now), last is null ? null : Of(last, now)));
        }
        var signals = WorksScreen.Signals(await grains.GetGrain<IWorldClockGrain>(partyId).GetActivitiesAsync(HealthWindow, null), now);
        return Ok(new WorksOverview(
            site.Enabled, status is not null, company?.Id, company?.Name, company?.Mandate, status?.Model, state.Trouble, state.TroubleSince,
            status?.Allowance is { } a ? new WorksAllowance(a.Usd, a.CapUsd) : null, benches,
            state.Tickets.OrderByDescending(t => t.UpdatedAt).Select(t => Of(state, t)).ToList(),
            signals.Select(s => new SignalSummary(s.Kind, s.Who, s.What, s.Times, s.At)).ToList(), state.ChannelId));
    }

    [AllowAnonymous]
    [HttpGet("tickets/{number:int}")]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ActionResult<TicketDetail>> GetTicket(Guid partyId, int number) => DetailAsync(partyId, number);

    [AllowAnonymous]
    [HttpGet("stints/{id:guid}/lines")]
    [ProducesResponseType<List<BenchLine>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<List<BenchLine>>> GetLines(Guid partyId, Guid id, CancellationToken ct)
    {
        if ((await Tracker(partyId).GetAsync()).Stints.All(s => s.Id != id)) return NotFound();
        try { return Ok((await cdu.LinesAsync(id, 0, ct)).Select(l => new BenchLine(l.N, l.At, id, l.Kind, l.Text)).ToList()); }
        catch (CduException ex) when (ex.Status == StatusCodes.Status404NotFound) { return NotFound(); }
        catch (CduException) { return StatusCode(StatusCodes.Status503ServiceUnavailable, "The benches don't answer."); }
    }

    [HttpPost("tickets")]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetail>> FileTicket(Guid partyId, [FromBody] FileTicketRequest request)
    {
        if (await site.CompanyAsync(partyId) is null) return NotFound();
        var by = await actors.ActAsync(User, partyId, null);
        var answer = await site.FileAsync(partyId, new TicketDraft(request.Title ?? string.Empty, request.Body ?? string.Empty, request.DoneWhen, request.Kind ?? TicketKinds.Feature, by, await NameAsync(partyId, by)));
        return answer.Ticket is { } ticket ? await DetailAsync(partyId, ticket.Number) : BadRequest(answer.Refusal);
    }

    [HttpPost("tickets/{number:int}/comments")]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetail>> CommentOnTicket(Guid partyId, int number, [FromBody] CommentTicketRequest request, CancellationToken ct)
    {
        if (TicketRules.Find(await Tracker(partyId).GetAsync(), number) is null) return NotFound();
        if (request.AsTheOne && !Actors.IsAdmin(User)) return Forbid();
        Guid? by = request.AsTheOne ? null : await actors.ActAsync(User, partyId, null);
        var answer = await site.CommentAsync(partyId, number, by, by is { } id ? await NameAsync(partyId, id) : TicketRules.TheOne, request.Text ?? string.Empty, ct);
        return answer.Ticket is not null ? await DetailAsync(partyId, number) : BadRequest(answer.Refusal);
    }

    [Authorize(Policy = ClerkAuth.AdminPolicy)]
    [HttpPost("tickets/{number:int}/move")]
    [ProducesResponseType<TicketDetail>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetail>> MoveTicket(Guid partyId, int number, [FromBody] MoveTicketRequest request)
    {
        var state = await Tracker(partyId).GetAsync();
        if (TicketRules.Find(state, number) is null) return NotFound();
        if (request.AssigneeId is { } who && !state.Staff.Contains(who)) return BadRequest("Nobody by that id sits at a bench here.");
        var answer = await Tracker(partyId).MoveAsync(number, request.Status ?? string.Empty, request.AssigneeId,
            request.AssigneeId is { } assignee ? await NameAsync(partyId, assignee) : null, TicketRules.TheOne);
        return answer.Ticket is not null ? await DetailAsync(partyId, number) : BadRequest(answer.Refusal);
    }

    [Authorize(Policy = ClerkAuth.AdminPolicy)]
    [HttpPost("stints/{id:guid}/stop")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> StopStint(Guid partyId, Guid id, CancellationToken ct)
    {
        if ((await Tracker(partyId).GetAsync()).Stints.All(s => s.Id != id)) return NotFound();
        try
        {
            await site.StopAsync(id, ct);
            return NoContent();
        }
        catch (CduException ex) when (ex.Status == StatusCodes.Status404NotFound) { return NotFound(); }
        catch (CduException) { return StatusCode(StatusCodes.Status503ServiceUnavailable, "The benches didn't answer, so whether it stopped is unknown."); }
    }

    private async Task<string> NameAsync(Guid partyId, Guid who)
        => (await grains.GetGrain<IPartyGrain>(partyId).GetParty()).Participants.FirstOrDefault(p => p.Id == who)?.Name ?? "someone";

    private async Task<ActionResult<TicketDetail>> DetailAsync(Guid partyId, int number)
    {
        var state = await Tracker(partyId).GetAsync();
        var now = DateTimeOffset.UtcNow;
        return TicketRules.Find(state, number) is not { } t ? NotFound() : Ok(new TicketDetail(
            Of(state, t), t.Body, t.DoneWhen, t.Branch,
            t.Entries.Select(e => new TicketEntrySummary(e.At, e.ById, e.By, e.Kind, e.Text)).ToList(),
            state.Stints.Where(s => s.Ticket == number).Select(s => Of(s, now)).ToList()));
    }

    private static TicketSummary Of(TrackerState state, Ticket t) => new(
        t.Number, t.Kind, t.Title, t.Status, t.AssigneeId, t.Assignee, t.ReviewerId, t.Reviewer, t.ReporterId, t.Reporter, t.Issue, t.Pr, t.PrUrl,
        t.Checks, t.Conflicts, t.Entries.Count(e => e.Kind is EntryKinds.Comment or EntryKinds.Word or EntryKinds.Review), t.At, t.UpdatedAt, t.Usd, t.AsksTheOne, TicketRules.HeldUpBy(state, t)?.Number);

    private static StintSummary Of(Stint s, DateTimeOffset now) => new(
        s.Id, s.Who, s.Name, s.Kind, s.Ticket, s.StartedAt, s.EndedAt,
        s.Outcome ?? (s.EndedAt is null && !TicketRules.Running(s, now.ToUnixTimeMilliseconds()) ? StintOutcomes.Unknown : null),
        s.Commits, s.Files, s.Insertions, s.Deletions, s.Usd, s.Said, s.Error);
}

public sealed record FileTicketRequest(string? Title, string? Body, string? DoneWhen, string? Kind);

public sealed record CommentTicketRequest(string? Text, bool AsTheOne = false);

public sealed record MoveTicketRequest(string? Status, Guid? AssigneeId);

public sealed record WorksOverview(
    bool Enabled, bool Up, Guid? CompanyId, string? Name, string? Mandate, string? Model, string? Trouble, long? TroubleSince, WorksAllowance? Allowance,
    List<BenchSummary> Benches, List<TicketSummary> Tickets, List<SignalSummary> Signals, Guid? ChannelId);

public sealed record WorksAllowance(double Usd, double CapUsd);

public sealed record BenchSummary(Guid PersonaId, string Name, string Title, bool OnShift, StintSummary? Now, StintSummary? Last);

public sealed record StintSummary(
    Guid Id, Guid PersonaId, string Name, string Kind, int? Ticket, long StartedAt, long? EndedAt, string? Outcome, int Commits, int Files, int Insertions,
    int Deletions, double Usd, string? Said, string? Error);

public sealed record TicketSummary(
    int Number, string Kind, string Title, string Status, Guid? AssigneeId, string? Assignee, Guid? ReviewerId, string? Reviewer, Guid? ReporterId, string Reporter,
    int? Issue, int? Pr, string? PrUrl, string? Checks, bool Conflicts, int Comments, long At, long UpdatedAt, double Usd, bool AsksTheOne, int? WaitsFor);

public sealed record TicketDetail(TicketSummary Ticket, string Body, string? DoneWhen, string? Branch, List<TicketEntrySummary> Entries, List<StintSummary> Stints);

public sealed record TicketEntrySummary(long At, Guid? ById, string By, string Kind, string Text);

public sealed record SignalSummary(string Kind, string Who, string What, int Times, long At);
