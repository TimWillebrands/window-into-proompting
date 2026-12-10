namespace PartyTown.World;

public sealed class CalendarGrain(
    [PersistentState(stateName: "calendar", storageName: "parties")]
    IPersistentState<CalendarState> state)
    : Grain, ICalendarGrain
{
    private const int MaxKept = 100;
    public const string NoVenue = "it had no venue: gatherings happen at a Place";

    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        var homeless = state.State.Gatherings.Where(g => g.Status == GatheringStatus.Planned && g.PlaceId is null).ToList();
        foreach (var g in homeless)
        {
            g.Status = GatheringStatus.Cancelled;
            g.CancelledBecause = NoVenue;
        }
        if (homeless.Count > 0) await state.WriteStateAsync();
        await base.OnActivateAsync(cancellationToken);
    }

    public Task<List<Gathering>> GetGatheringsAsync()
        => Task.FromResult(state.State.Gatherings.OrderBy(g => g.StartsAt).ToList());

    public async Task<Gathering> PlanAsync(Guid hostId, string hostName, string title, Guid placeId, string placeName, long startsAt)
    {
        var gathering = new Gathering
        {
            Id = Guid.NewGuid(),
            HostId = hostId,
            HostName = hostName,
            Title = WorldStream.Clip(title, 120),
            RoomName = placeName,
            StartsAt = startsAt,
            AttendeeIds = new List<Guid> { hostId },
            PlaceId = placeId,
        };
        state.State.Gatherings.Add(gathering);
        if (state.State.Gatherings.Count > MaxKept)
            state.State.Gatherings = state.State.Gatherings.OrderByDescending(g => g.StartsAt).Take(MaxKept).ToList();
        await SaveAsync(gathering);
        return gathering;
    }

    public async Task<bool> CancelAsync(Guid gatheringId)
    {
        if (state.State.Gatherings.RemoveAll(g => g.Id == gatheringId) == 0) return false;
        await state.WriteStateAsync();
        return true;
    }

    public async Task<(Gathering? Gathering, string? Reason)> RsvpAsync(Guid gatheringId, Guid personaId, bool going)
    {
        var g = state.State.Gatherings.FirstOrDefault(x => x.Id == gatheringId);
        if (g is null || g.Status != GatheringStatus.Planned) return (null, null);
        var joining = going && !g.AttendeeIds.Contains(personaId);
        if (joining && VolunteerSlots.Full(state.State.Gatherings, g, personaId))
            return (g, $"\"{g.Title}\" already has its volunteer for {VolunteerSlots.When(g)}");
        if (joining) g.AttendeeIds.Add(personaId);
        if (!going) g.AttendeeIds.Remove(personaId);
        await SaveAsync(g);
        return (g, null);
    }

    public async Task<List<Gathering>> StartDueAsync(long now)
    {
        var started = new List<Gathering>();
        foreach (var g in state.State.Gatherings)
        {
            var next = GatheringRules.Next(g, now);
            if (next == g.Status) continue;
            g.Status = next;
            if (next == GatheringStatus.Started) started.Add(g);
            await SaveAsync(g);
        }
        return started;
    }

    private async Task SaveAsync(Gathering changed)
    {
        await state.WriteStateAsync();
        await this.GetStreamProvider(Services.Streaming.PartyStreamIds.Provider)
            .PublishWorldAsync(this.GetPrimaryKey(), "calendar", changed);
    }
}

[Alias("PartyTown.World.ICalendarGrain")]
public interface ICalendarGrain : IGrainWithGuidKey
{
    [Alias("GetGatheringsAsync")] Task<List<Gathering>> GetGatheringsAsync();
    [Alias("PlanAsync")] Task<Gathering> PlanAsync(Guid hostId, string hostName, string title, Guid placeId, string placeName, long startsAt);
    [Alias("RsvpAsync")] Task<(Gathering? Gathering, string? Reason)> RsvpAsync(Guid gatheringId, Guid personaId, bool going);
    [Alias("CancelAsync")] Task<bool> CancelAsync(Guid gatheringId);
    [Alias("StartDueAsync")] Task<List<Gathering>> StartDueAsync(long now);
}

[GenerateSerializer, Alias("PartyTown.World.CalendarState")]
public sealed class CalendarState
{
    [Id(0)] public List<Gathering> Gatherings { get; set; } = new();
}

[GenerateSerializer, Alias("PartyTown.World.GatheringStatus")]
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<GatheringStatus>))]
public enum GatheringStatus
{
    Planned = 0,
    Started = 1,
    Over = 2,
    Missed = 3,
    Cancelled = 4,
}

public static class VolunteerSlots
{
    public static bool IsSlot(Gathering g)
    {
        var local = DateTimeOffset.FromUnixTimeMilliseconds(g.StartsAt).ToLocalTime();
        return local.DayOfWeek == DayOfWeek.Saturday && local.Hour == 9 && local.Minute == 0
            && g.Title.Contains("sweep", StringComparison.OrdinalIgnoreCase);
    }

    public static bool Full(List<Gathering> gatherings, Gathering slot, Guid personaId)
    {
        if (!IsSlot(slot)) return false;
        var takenElsewhere = gatherings.Any(o => o.Id != slot.Id
            && o.Status == GatheringStatus.Planned && IsSlot(o)
            && (o.PlaceId, Day(o.StartsAt)) == (slot.PlaceId, Day(slot.StartsAt))
            && o.AttendeeIds.Any(a => a != o.HostId && a != personaId));
        var takenHere = slot.AttendeeIds.Any(a => a != slot.HostId && a != personaId);
        return takenElsewhere || takenHere;
    }

    public static string When(Gathering g)
    {
        var local = DateTimeOffset.FromUnixTimeMilliseconds(g.StartsAt).ToLocalTime();
        return $"Saturday {local:HH:mm}";
    }

    private static DateOnly Day(long startsAt)
        => DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(startsAt).ToLocalTime().Date);
}

public static class GatheringRules
{
    public static readonly TimeSpan LateStart = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan Lasts = TimeSpan.FromHours(3);
    private const int Day = 1440;

    public static GatheringStatus Next(Gathering g, long now) => g.Status switch
    {
        GatheringStatus.Planned when g.StartsAt <= now
            => now - g.StartsAt > LateStart.TotalMilliseconds ? GatheringStatus.Missed : GatheringStatus.Started,
        GatheringStatus.Started when now - g.StartsAt > Lasts.TotalMilliseconds => GatheringStatus.Over,
        _ => g.Status,
    };

    public static int MinutesToBed(int minute, int bed, int wake)
        => Places.Sleep.IsNight(minute, bed, wake) ? 0 : (bed - minute + Day) % Day;

    public static bool MayPlan(int minute, int bed, int wake) => MinutesToBed(minute, bed, wake) >= 90;

    public static int StartIn(int minutes, int minuteNow, int bed, int wake)
        => Math.Clamp(minutes, 15, Math.Min(240, Math.Max(15, MinutesToBed(minuteNow, bed, wake) - 60)));
}

[GenerateSerializer, Alias("PartyTown.World.Gathering")]
public sealed class Gathering
{
    [Id(0)] public Guid Id { get; set; }
    [Id(1)] public Guid HostId { get; set; }
    [Id(2)] public string HostName { get; set; } = string.Empty;
    [Id(3)] public string Title { get; set; } = string.Empty;
    [Id(4)] public Guid RoomId { get; set; }
    [Id(5)] public string RoomName { get; set; } = string.Empty;
    [Id(6)] public long StartsAt { get; set; }
    [Id(7)] public List<Guid> AttendeeIds { get; set; } = new();
    [Id(8)] public GatheringStatus Status { get; set; }
    [Id(9)] public Guid? PlaceId { get; set; }
    [Id(10)] public string? CancelledBecause { get; set; }

    public string Where => $"at {RoomName}";
}
