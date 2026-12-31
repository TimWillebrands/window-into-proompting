using PartyTown.Services.Streaming;

namespace PartyTown.World.Work.Cdu;

public sealed class TrackerGrain(
    [PersistentState(stateName: "tracker", storageName: "parties")]
    IPersistentState<TrackerState> state,
    TimeProvider? time = null)
    : Grain, ITrackerGrain
{
    private long Now => (time ?? TimeProvider.System).GetUtcNow().ToUnixTimeMilliseconds();

    public Task<TrackerState> GetAsync() => Task.FromResult(state.State);

    public Task<TicketAnswer> FileAsync(TicketDraft draft) => ChangeAsync(() => TicketRules.File(state.State, draft, Now));

    public Task<TicketAnswer> CommentAsync(int number, Guid? byId, string by, string text)
        => ChangeAsync(() => TicketRules.Comment(state.State, number, byId, by, text, byId is { } id && state.State.Staff.Contains(id), Now));

    public Task<TicketAnswer> MoveAsync(int number, string status, Guid? assigneeId, string? assignee, string by)
        => ChangeAsync(() => TicketRules.Move(state.State, number, status, assigneeId, assignee, by, Now));

    public Task<TicketAnswer> SortAsync(int number, TicketSort sort, Guid who, string name) => ChangeAsync(() => TicketRules.Sort(state.State, number, sort, who, name, Now));

    public Task<TicketAnswer> SitAsync(Stint stint) => ChangeAsync(() => TicketRules.Sit(state.State, stint, Now));

    public async Task RefusedAsync(Guid stint)
    {
        TicketRules.Refused(state.State, stint);
        await SaveAsync();
    }

    public Task<TicketAnswer> PutDownAsync(int number, Guid who, string name, string reason, string needs, int? waitsFor)
        => ChangeAsync(() => TicketRules.PutDown(state.State, number, who, name, reason, needs, waitsFor, Now));

    public async Task<Heard> HeardAsync(List<News> news, long upTo)
    {
        var was = state.State.News;
        if (upTo <= was) return new Heard(new List<Told>(), was);
        var told = NewsRules.Apply(state.State, news, Now);
        state.State.News = upTo;
        await SaveAsync();
        return new Heard(told, was);
    }

    public async Task StartOverAsync()
    {
        (state.State.News, state.State.Trouble, state.State.TroubleSince) = (0, null, null);
        await SaveAsync();
    }

    public Task ShowAsync(List<BenchLine> lines) => PublishAsync(new { lines });

    public async Task<List<Guid>> StaffAsync(List<Guid> staff)
    {
        if (!state.State.Staff.ToHashSet().SetEquals(staff))
        {
            state.State.Staff = staff.ToList();
            TicketRules.Staffed(state.State, Now);
            await SaveAsync();
        }
        return staff.Where(id => !state.State.Briefed.Contains(id)).ToList();
    }

    public async Task BriefedAsync(Guid who)
    {
        if (state.State.Briefed.Contains(who)) return;
        state.State.Briefed.Add(who);
        await state.WriteStateAsync();
    }

    public async Task ChannelAsync(Guid channelId)
    {
        state.State.ChannelId = channelId;
        await SaveAsync();
    }

    public Task<List<Stint>> SittingAsync() => Task.FromResult(TicketRules.Sitting(state.State, Now));

    public Task<bool> ReachesAtBenchAsync(Guid who, Guid roomId)
        => Task.FromResult(state.State.ChannelId == roomId && TicketRules.AtBench(state.State, who, Now) is not null);

    public async Task AdoptAsync(List<Ticket> tickets)
    {
        TicketRules.Adopt(state.State, tickets);
        await SaveAsync();
    }

    private async Task<TicketAnswer> ChangeAsync(Func<TicketAnswer> change)
    {
        var answer = change();
        if (answer.Refusal is null) await SaveAsync();
        return answer;
    }

    private async Task SaveAsync()
    {
        TicketRules.Trim(state.State);
        await state.WriteStateAsync();
        await PublishAsync(new { changed = true });
    }

    private Task PublishAsync(object payload)
        => this.GetStreamProvider(PartyStreamIds.Provider).PublishWorldAsync(this.GetPrimaryKey(), WorksScreen.AppId, payload);
}

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.Heard")]
public sealed record Heard(
    [property: Id(0)] List<Told> Told,
    [property: Id(1)] long After);

[GenerateSerializer, Alias("PartyTown.World.Work.Cdu.BenchLine")]
public sealed record BenchLine(
    [property: Id(0)] long N,
    [property: Id(1)] long At,
    [property: Id(2)] Guid Stint,
    [property: Id(3)] string Kind,
    [property: Id(4)] string Text);

[Alias("PartyTown.World.Work.Cdu.ITrackerGrain")]
public interface ITrackerGrain : IGrainWithGuidKey
{
    [Alias("GetAsync")] Task<TrackerState> GetAsync();
    [Alias("FileAsync")] Task<TicketAnswer> FileAsync(TicketDraft draft);
    [Alias("CommentAsync")] Task<TicketAnswer> CommentAsync(int number, Guid? byId, string by, string text);
    [Alias("MoveAsync")] Task<TicketAnswer> MoveAsync(int number, string status, Guid? assigneeId, string? assignee, string by);
    [Alias("SortAsync")] Task<TicketAnswer> SortAsync(int number, TicketSort sort, Guid who, string name);
    [Alias("SitAsync")] Task<TicketAnswer> SitAsync(Stint stint);
    [Alias("RefusedAsync")] Task RefusedAsync(Guid stint);
    [Alias("PutDownAsync")] Task<TicketAnswer> PutDownAsync(int number, Guid who, string name, string reason, string needs, int? waitsFor);
    [Alias("HeardAsync")] Task<Heard> HeardAsync(List<News> news, long upTo);
    [Alias("StartOverAsync")] Task StartOverAsync();
    [Alias("ShowAsync")] Task ShowAsync(List<BenchLine> lines);
    [Alias("StaffAsync")] Task<List<Guid>> StaffAsync(List<Guid> staff);
    [Alias("BriefedAsync")] Task BriefedAsync(Guid who);
    [Alias("ChannelAsync")] Task ChannelAsync(Guid channelId);
    [Alias("SittingAsync")] Task<List<Stint>> SittingAsync();
    [Alias("ReachesAtBenchAsync")] Task<bool> ReachesAtBenchAsync(Guid who, Guid roomId);
    [Alias("AdoptAsync")] Task AdoptAsync(List<Ticket> tickets);
}
