using System.Globalization;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.World.Apps;
using PartyTown.World.Work.Companies;

namespace PartyTown.World.Work.Cdu;

public sealed class WorksApp(IGrainFactory grains, IWorldLlm llm, WorksSite site) : IWorldApp
{
    public string Id => WorksScreen.AppId;

    public async Task<AppPerception?> PerceiveAsync(LifeContext ctx, CancellationToken ct)
    {
        if (!site.Enabled || await CompanyAsync(ctx) is not { } company) return null;
        var desk = await site.DeskAsync(ctx.PartyId, company, ctx.Self, ctx.Now, ct);
        if (!ctx.OnShift) return new AppPerception(Id, "Work", WorksScreen.Glance(desk), new List<Affordance>());
        return new AppPerception(Id, $"Work: {company.Name}", $"{WorksScreen.Frame(company)}\n{WorksScreen.Render(desk)}", WorksScreen.Affordances(desk));
    }

    public async Task<ActOutcome?> ActAsync(LifeContext ctx, Affordance affordance, string intent, string? thought, CancellationToken ct)
    {
        if (await CompanyAsync(ctx) is not { } company || affordance.Verb is not { } verb) return null;
        if (verb == WorksScreen.VerbSay) return await SayAsync(ctx, affordance.TargetId, intent, thought);
        var desk = await site.DeskAsync(ctx.PartyId, company, ctx.Self, ctx.Now, ct, fresh: true);
        if (verb == WorksScreen.VerbFile) return await FileAsync(ctx, desk, intent, ct);
        if (WorksScreen.Down(desk) is { } down) return new ActOutcome("hold", $"found no bench to sit down at. {down}", company.Id);
        return verb switch
        {
            WorksScreen.VerbSort => await site.SitAsync(ctx.PartyId, desk, ctx.Self, StintKinds.Sort, null, intent, ct),
            WorksScreen.VerbLook => await site.SitAsync(ctx.PartyId, desk, ctx.Self, StintKinds.Look, null, intent, ct),
            _ when Number(verb, WorksScreen.VerbBuild) is { } n => await site.SitAsync(ctx.PartyId, desk, ctx.Self, StintKinds.Build, n, intent, ct),
            _ when Number(verb, WorksScreen.VerbReview) is { } n => await site.SitAsync(ctx.PartyId, desk, ctx.Self, StintKinds.Review, n, intent, ct),
            _ => null,
        };
    }

    private async Task<ActOutcome?> SayAsync(LifeContext ctx, Guid? channel, string intent, string? thought)
    {
        if (channel is not { } room) return null;
        var line = await grains.GetGrain<IPersonaGrain>(ctx.Self.Id).InitiateAsync(room, intent, thought);
        return string.IsNullOrWhiteSpace(line) ? null : new ActOutcome("say", $"in the team channel at work: \"{WorldStream.Clip(line, 160)}\"", room);
    }

    private async Task<ActOutcome?> FileAsync(LifeContext ctx, WorksDesk desk, string intent, CancellationToken ct)
    {
        var json = await llm.For(ctx.Self.Id).CompleteJsonAsync(JobComplexity.General,
            $"{WorldLlm.Identity(ctx.Self)}\n\n{WorksScreen.FileAsk(desk.Company)}",
            $"{WorksScreen.Render(desk)}\n\nWhat you've decided: {intent}", ct, 0.4, new[] { "title", "body", "done_when", "kind" });
        if (WorksScreen.ReadDraft(json, ctx.Self.Id, ctx.Self.Name) is not { } draft) return null;
        var answer = await site.FileAsync(ctx.PartyId, draft);
        return answer.Ticket is { } filed
            ? new ActOutcome("file", $"filed ticket {filed.Name}", desk.Company.Id)
            : new ActOutcome("hold", $"meant to file a ticket and didn't: {answer.Refusal}", desk.Company.Id);
    }

    private static int? Number(string verb, string prefix)
        => verb.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(verb[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;

    private async Task<Company?> CompanyAsync(LifeContext ctx)
        => await grains.GetGrain<IOccupationGrain>(WorldKeys.Life(ctx.PartyId, ctx.Self.Id)).CompanyAsync() is { } id
            && await grains.GetGrain<ICompaniesGrain>(ctx.PartyId).GetAsync(id) is { } company && CompanyKinds.IsCdu(company.Kind) ? company : null;
}
