using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.SystemOne;

namespace PartyTown.World.Desires;

public sealed class Mimesis(IGrainFactory grains, IWorldLlm llm, ILogger<Mimesis> logger)
{
    private const string Shape = """{"kind": "having or being", "want": "<one short plain line, second person>", "about": "<name of the person it's about, or nobody>"}""";

    public sealed record Candidate(ParticipantView Who, ParticipantView From, Self.BentRead? Read);

    public async Task<List<Candidate>> EligibleAsync(Guid partyId, IEnumerable<(ParticipantView Who, ParticipantView From)> pairs, DateTimeOffset now)
    {
        var eligible = new List<Candidate>();
        var caught = await grains.GetGrain<IMimesisGrain>(partyId).GetCaughtAtAsync();
        foreach (var group in pairs.GroupBy(pair => pair.Who))
        {
            var who = group.Key;
            if (!MimesisRules.MayCatch(caught.GetValueOrDefault(who.Id), now)) continue;
            var key = WorldKeys.Life(partyId, who.Id);
            var ties = grains.GetGrain<Self.IPersonaTiesGrain>(key);
            var checkedDesires = false;
            Self.BentRead? read = null;
            foreach (var (_, from) in group)
            {
                if (!MimesisRules.Knows((await ties.GetTieAsync(from.Id)).Exchanges)) continue;
                if (!checkedDesires)
                {
                    var desires = await grains.GetGrain<IDesiresGrain>(key).GetAsync();
                    if (desires.Acquired.Any(MimesisRules.IsMimetic)) break;
                    read = await Self.Bents.EnsureKnownAsync(grains, who.Id);
                    checkedDesires = true;
                }
                eligible.Add(new Candidate(who, from, read));
            }
        }
        return eligible;
    }

    public static string Key(ParticipantView who, ParticipantView from) => $"mim-{who.Id:N}-{from.Id:N}";

    public static SystemOneQuestion Question(ParticipantView who, ParticipantView from)
        => new NoulQuestion($"{who.Name} came away from this wanting something {from.Name} has or wants.");

    public async Task CatchAsync(Guid partyId, string transcript, IReadOnlyList<Candidate> eligible, SystemOneAnswers answers, IReadOnlyList<ParticipantView> present)
    {
        var (hit, probability) = eligible.Select(e => (Candidate: e, P: answers.Noul(Key(e.Who, e.From), 0)))
            .Where(e => e.P >= MimesisRules.Threshold(e.Candidate.Read?.Bent ?? Bent.Unset))
            .OrderByDescending(e => e.P).FirstOrDefault();
        if (hit is null) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var state = Self.BentRules.State(hit.Who.Name, hit.Read) is { } note ? $"{note}\n\n{transcript}" : transcript;
            var json = await llm.For(hit.Who.Id).CompleteJsonAsync(JobComplexity.General,
                $"You read a conversation and say plainly what {hit.Who.Name} came away wanting, caught from {hit.From.Name}: something {hit.From.Name} has, or something {hit.From.Name} wants. Life-sized and concrete, nothing poetic. Let what gets to them guide which want took hold, without quoting the note or labelling them. Having is wanting to get something; being is wanting to change or grow.\nOutput ONLY JSON: {Shape}",
                state, cts.Token, 0.6, ["kind", "want", "about"]);
            var kind = json?["kind"]?.ToString()?.Contains("being", StringComparison.OrdinalIgnoreCase) == true ? DesireKind.Being : DesireKind.Having;
            if (probability < MimesisRules.Threshold(hit.Read?.Bent ?? Bent.Unset, kind)) return;
            if (DesireRules.Parse(json?["want"]?.ToString(), kind, DesireSource.Mimesis, DateTimeOffset.UtcNow) is not { } desire) return;
            if (!await grains.GetGrain<IMimesisGrain>(partyId).TryCatchAsync(hit.Who.Id)) return;
            desire.FromId = hit.From.Id;
            desire.TargetId = present.Where(p => p.Id != hit.Who.Id && MimesisRules.Names(json?["about"]?.ToString(), p.Name)).Select(p => (Guid?)p.Id).FirstOrDefault();
            await grains.GetGrain<IDesiresGrain>(WorldKeys.Life(partyId, hit.Who.Id)).AddAsync(desire);
            logger.LogInformation("Mimesis: {Who} caught \"{Want}\" from {From} (p={P:F2})", hit.Who.Name, desire.Text, hit.From.Name, probability);
            await RivalryAsync(partyId, hit, desire);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Mimesis failed for {Who}", hit.Who.Name);
        }
    }

    private async Task RivalryAsync(Guid partyId, Candidate hit, Desire desire)
    {
        if (desire.TargetId is not { } target) return;
        var (who, from, read) = hit;
        var theirs = await grains.GetGrain<IDesiresGrain>(WorldKeys.Life(partyId, from.Id)).GetAsync();
        if (!theirs.All.Any(d => d.Status == DesireStatus.Active && d.TargetId == target && !DesireRules.IsPromise(d))) return;
        if (!await grains.GetGrain<IMimesisGrain>(partyId).TryRivalryAsync(who.Id, from.Id)) return;
        var other = from.Driver == DriverKind.LLM ? await Self.Bents.EnsureKnownAsync(grains, from.Id) : null;
        await grains.GetGrain<Self.IPersonaTiesGrain>(WorldKeys.Life(partyId, who.Id)).ShiftWarmthAsync(from.Id, MimesisRules.Friction(read?.Bent ?? Bent.Unset));
        await grains.GetGrain<Self.IPersonaTiesGrain>(WorldKeys.Life(partyId, from.Id)).ShiftWarmthAsync(who.Id, MimesisRules.Friction(other?.Bent ?? Bent.Unset));
        logger.LogInformation("Rivalry: {Who} and {From} want the same person's attention", who.Name, from.Name);
    }
}

public static class MimesisRules
{
    public const double KnowsAt = 10;
    public static readonly TimeSpan CatchEvery = TimeSpan.FromDays(3);
    public static readonly TimeSpan RivalryLasts = TimeSpan.FromDays(3);

    public static double Threshold(Bent bent, DesireKind kind = DesireKind.Having) => bent switch
    {
        Bent.Narcissist => 0.55,
        Bent.Normie => 0.6,
        Bent.Schizo or Bent.Autist => 0.85,
        Bent.Psycho => kind == DesireKind.Having ? 0.65 : 0.9,
        _ => 0.7,
    };

    public static double Friction(Bent bent) => bent switch
    {
        Bent.Narcissist or Bent.Psycho => 0.25,
        Bent.Empath or Bent.Schizo => 0.45,
        _ => 0.35,
    };

    public static bool Knows(double exchanges) => exchanges >= KnowsAt;

    public static bool MayCatch(long? lastCaughtAt, DateTimeOffset now)
        => lastCaughtAt is not { } at || now.ToUnixTimeMilliseconds() - at >= CatchEvery.TotalMilliseconds;

    public static bool IsMimetic(Desire d) => d.Source == DesireSource.Mimesis && d.Status == DesireStatus.Active;

    public static bool Names(string? about, string name)
        => !string.IsNullOrWhiteSpace(about) && about.Contains(name.Split(' ')[0], StringComparison.OrdinalIgnoreCase);
}

public sealed class MimesisGrain(
    [PersistentState(stateName: "mimesis", storageName: "parties")]
    IPersistentState<MimesisState> state)
    : Grain, IMimesisGrain
{
    public Task<Dictionary<Guid, long>> GetCaughtAtAsync() => Task.FromResult(new Dictionary<Guid, long>(state.State.CaughtAt));

    public async Task<bool> TryCatchAsync(Guid who)
    {
        var now = DateTimeOffset.UtcNow;
        if (!MimesisRules.MayCatch(state.State.CaughtAt.TryGetValue(who, out var at) ? at : null, now)) return false;
        state.State.CaughtAt[who] = now.ToUnixTimeMilliseconds();
        await state.WriteStateAsync();
        return true;
    }

    public async Task<bool> TryRivalryAsync(Guid a, Guid b)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (now - state.State.RivalryAt < MimesisRules.RivalryLasts.TotalMilliseconds) return false;
        state.State.RivalryAt = now;
        state.State.Rivals = new List<Guid> { a, b };
        await state.WriteStateAsync();
        return true;
    }

    public Task<List<Guid>> GetRivalsAsync()
        => Task.FromResult(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - state.State.RivalryAt < MimesisRules.RivalryLasts.TotalMilliseconds
            ? state.State.Rivals.ToList()
            : new List<Guid>());
}

[Alias("PartyTown.World.Desires.IMimesisGrain")]
public interface IMimesisGrain : IGrainWithGuidKey
{
    [Alias("GetCaughtAtAsync")] Task<Dictionary<Guid, long>> GetCaughtAtAsync();
    [Alias("TryCatchAsync")] Task<bool> TryCatchAsync(Guid who);
    [Alias("TryRivalryAsync")] Task<bool> TryRivalryAsync(Guid a, Guid b);
    [Alias("GetRivalsAsync")] Task<List<Guid>> GetRivalsAsync();
}

[GenerateSerializer, Alias("PartyTown.World.Desires.MimesisState")]
public sealed class MimesisState
{
    [Id(0)] public Dictionary<Guid, long> CaughtAt { get; set; } = new();
    [Id(1)] public long RivalryAt { get; set; }
    [Id(2)] public List<Guid> Rivals { get; set; } = new();
}
