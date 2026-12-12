using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.SystemOne;

namespace PartyTown.World.Self;

public sealed class FollowThrough(ISystemOneJudge judge, IGrainFactory grains, ILogger<FollowThrough> logger, OffStage? offStage = null)
{
    private const int Lines = 4;
    private static readonly TimeSpan ArrivalWait = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan PendingFor = TimeSpan.FromMinutes(20);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _considered = new();

    public async Task ConsiderPendingAsync(Guid partyId, Guid personaId)
    {
        try
        {
            var dms = (await grains.GetGrain<IPartyGrain>(partyId).GetChatGroups())
                .Where(r => r.Kind == ChatGroupKinds.Direct && r.MemberIds?.Contains(personaId) == true);
            foreach (var dm in dms)
            {
                var last = (await grains.GetGrain<IChatGroupGrain>(dm.Id).GetRecentMessagesAsync(1)).LastOrDefault();
                if (last?.SenderId == personaId && !string.IsNullOrWhiteSpace(last.Content) && DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(last.SendAt ?? 0) < PendingFor)
                    Consider(partyId, dm.Id, personaId);
            }
            await KeepUpAsync(partyId, personaId);
        }
        catch (Exception ex) { logger.LogDebug(ex, "Pending follow-through check failed for {Persona}", personaId); }
    }

    public void Consider(Guid partyId, Guid roomId, Guid speakerId, bool initiated = false)
        => _ = Task.Run(async () =>
        {
            try { await ConsiderAsync(partyId, roomId, speakerId, initiated); }
            catch (Exception ex) { logger.LogDebug(ex, "Follow-through failed for {Speaker}", speakerId); }
        });

    private Desires.IDesiresGrain DesiresOf(Guid partyId, Guid personaId) => grains.GetGrain<Desires.IDesiresGrain>(WorldKeys.Life(partyId, personaId));

    private Reflex.IPersonaReflexGrain ReflexOf(Guid partyId, Guid personaId) => grains.GetGrain<Reflex.IPersonaReflexGrain>(WorldKeys.Life(partyId, personaId));

    private async Task ConsiderAsync(Guid partyId, Guid roomId, Guid speakerId, bool initiated)
    {
        var weigh = judge.For(speakerId);
        var room = (await grains.GetGrain<IPartyGrain>(partyId).GetChatGroups()).FirstOrDefault(r => r.Id == roomId);
        if (room is null) return;
        var recent = (await grains.GetGrain<IChatGroupGrain>(roomId).GetRecentMessagesAsync(Lines * 2))
            .Where(m => !string.IsNullOrWhiteSpace(m.Content)).TakeLast(Lines).ToList();
        if (recent.Count == 0 || recent[^1].SenderId != speakerId) return;
        var direct = room.Kind == ChatGroupKinds.Direct;
        var otherId = direct ? room.MemberIds?.FirstOrDefault(id => id != speakerId) : PromiseRules.Addressee(recent, speakerId);
        if (otherId is not { } other || other == Narrator.PersonaId) return;
        if (!_considered.TryAdd($"{roomId:N}:{recent[^1].MessageId}", 0)) return;

        var cast = await grains.GetGrain<IPartyGrain>(partyId).GetCastAsync();
        string Name(Guid id) => cast.FirstOrDefault(c => c.Id == id)?.Name ?? "Someone";
        var transcript = string.Join("\n", recent.Select(m => $"{Name(m.SenderId)}: {WorldStream.Clip(m.Content, 240)}"));
        var desires = DesiresOf(partyId, speakerId);
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var open = (await desires.GetAsync()).Acquired
            .Where(d => Desires.DesireRules.IsPromise(d) && d.Status == Desires.DesireStatus.Active && d.TargetId == other && !Desires.DesireRules.Lapsed(d, nowMs)).ToList();
        var local = DateTimeOffset.Now;
        var questions = PromiseRules.Questions(Name(speakerId), Name(other), open, local);
        if (direct)
            questions["coming"] = new NoulQuestion($"In their last message, {Name(speakerId)} says they will come over to where {Name(other)} is, now or very soon (for example 'on my way', 'coming down', 'be right there', 'see you in a sec').");

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var answers = await weigh.AskAsync(transcript, questions, cts.Token);
        var promised = answers.Noul("promise", 0);
        var coming = answers.Noul("coming", 0);
        logger.LogInformation("Follow-through {Speaker} → {Other}: promise={Promise:F2} coming={Coming:F2} open={Open}", Name(speakerId), Name(other), promised, coming, open.Count);

        var reflex = ReflexOf(partyId, speakerId);
        var answerSettled = false;
        for (var i = 0; i < open.Count; i++)
        {
            var settled = answers.Noul($"kept{i}", 0) >= PromiseRules.Settled ? Desires.DesireStatus.Fulfilled
                : answers.Noul($"off{i}", 0) >= PromiseRules.Settled ? Desires.DesireStatus.Abandoned
                : (Desires.DesireStatus?)null;
            if (settled is not { } status) continue;
            await desires.MarkAsync(open[i].Id, status);
            await reflex.SettledAsync(open[i].Id);
            answerSettled |= open[i].Answer;
        }
        var said = recent[^1].Content ?? string.Empty;
        if (promised >= PromiseRules.Made)
        {
            var when = PromiseRules.Top(answers, "when", PromiseRules.Soon);
            var come = coming >= Coming.Threshold || PromiseRules.Top(answers, "kind", PromiseRules.Do) == PromiseRules.Come;
            var meetup = come && when == PromiseRules.SetDay
                ? PromiseRules.Meetup(PromiseRules.TopShare(answers, "day", string.Empty), PromiseRules.TopShare(answers, "part", PromiseRules.Evening),
                    PromiseRules.TopShare(answers, "where", PromiseRules.Elsewhere), local)
                : null;
            if (!come && await reflex.IsAckAsync(roomId, recent[^1].MessageId))
                logger.LogInformation("Follow-through {Speaker} → {Other}: already meaning to get back to them", Name(speakerId), Name(other));
            else if (meetup is not { } plan || !await PlanMeetupAsync(partyId, speakerId, other, plan.StartsAt, plan.Where, Name))
            {
                var asked = recent.LastOrDefault(m => m.SenderId == other)?.Content;
                var answer = direct && PromiseRules.Top(answers, "kind", PromiseRules.Do) == PromiseRules.Answer;
                var at = PromiseRules.TopShare(answers, "at", PromiseRules.Anywhere) is { Share: >= PromiseRules.Sure } cue ? cue.Key : null;
                var made = PromiseRules.Make(other, come, said, asked, when, local, answer, at);
                var held = await desires.AddAsync(made);
                var day = PromiseRules.Day(PromiseRules.TopShare(answers, "day", string.Empty));
                if (held.Id != made.Id)
                {
                    if (initiated) await reflex.SettledAsync(held.Id);
                }
                else if (made.Answer && !answerSettled && PromiseRules.GetBackAt(when, local, Random.Shared.NextDouble(), day) is { } due)
                {
                    if (await ReflexOf(partyId, other).GotBackAsync(roomId))
                        logger.LogInformation("Follow-through {Speaker} → {Other}: they just got back to them here, so this is the talk, not one more get-back", Name(speakerId), Name(other));
                    else
                        await reflex.PromisedAsync(new Reflex.Promised(roomId, other, Name(other),
                            asked is null ? string.Empty : WorldStream.Clip(asked, 160), made.Id, due, recent[^1].MessageId));
                }
            }
        }
        if (direct && coming >= Coming.Threshold) await ComeOverAsync(partyId, speakerId, other, said, Name);
    }

    public async Task<bool> PlanMeetupAsync(Guid partyId, Guid speakerId, Guid otherId, long startsAt, string where, Func<Guid, string> name)
    {
        var hostId = where == PromiseRules.TheirHome ? speakerId : otherId;
        var guestId = hostId == speakerId ? otherId : speakerId;
        var places = (await grains.GetGrain<Places.IPlacesGrain>(partyId).GetSnapshotAsync()).Places;
        if (PromiseRules.HomeOf(places, hostId) is not { } home) return false;
        var calendar = grains.GetGrain<ICalendarGrain>(partyId);
        if (PromiseRules.Already(await calendar.GetGatheringsAsync(), speakerId, otherId, startsAt) is { } already)
        {
            logger.LogInformation("Follow-through {Speaker} → {Other}: already planned as \"{Title}\"", name(speakerId), name(otherId), already.Title);
            return true;
        }
        var planned = await calendar.PlanAsync(hostId, name(hostId), PromiseRules.Title(name(guestId), name(hostId)), home.Id, home.Name, startsAt);
        await calendar.RsvpAsync(planned.Id, guestId, true);
        await grains.GetGrain<IWorldClockGrain>(partyId).RecordAsync(new WorldActivity
        {
            PersonaId = speakerId, PersonaName = name(speakerId), App = "calendar", Action = "plan",
            Summary = $"agreed with {name(otherId)} on \"{planned.Title}\" {home.At} {home.Name}", WithPersonaId = otherId,
        });
        logger.LogInformation("Follow-through {Speaker} → {Other}: planned \"{Title}\" at {Place}", name(speakerId), name(otherId), planned.Title, home.Name);
        return true;
    }

    private async Task KeepUpAsync(Guid partyId, Guid personaId)
    {
        var desires = DesiresOf(partyId, personaId);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var acquired = (await desires.GetAsync()).Acquired;
        offStage?.SettleDue(partyId, personaId, acquired);
        var comings = acquired.Where(d => Desires.DesireRules.IsPromise(d) && d.Coming && Desires.DesireRules.Pressing(d, now)).ToList();
        if (comings.Count == 0) return;
        var bodies = (await grains.GetGrain<Places.IPlacesGrain>(partyId).GetSnapshotAsync()).Bodies;
        var me = bodies.FirstOrDefault(b => b.ParticipantId == personaId);
        foreach (var c in comings.Where(c => PromiseRules.Arrived(me, bodies.FirstOrDefault(b => b.ParticipantId == c.TargetId))))
            await desires.MarkAsync(c.Id, Desires.DesireStatus.Fulfilled);
    }

    private async Task ArrivedAsync(Guid partyId, Guid speakerId, Guid otherId)
    {
        var desires = DesiresOf(partyId, speakerId);
        if (PromiseRules.Open((await desires.GetAsync()).Acquired, otherId, coming: true, answer: false, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) is { } kept)
            await desires.MarkAsync(kept.Id, Desires.DesireStatus.Fulfilled);
    }

    private async Task ComeOverAsync(Guid partyId, Guid speakerId, Guid otherId, string said, Func<Guid, string> name)
    {
        var places = grains.GetGrain<Places.IPlacesGrain>(partyId);
        var snapshot = await places.GetSnapshotAsync();
        var me = snapshot.Bodies.FirstOrDefault(b => b.ParticipantId == speakerId);
        var them = snapshot.Bodies.FirstOrDefault(b => b.ParticipantId == otherId);
        if (me is null || them is null || me.Asleep || them.IsWalking || Coming.AlreadyThere(me, them)) return;

        await Task.Delay(Coming.Delay(said));
        snapshot = await places.GetSnapshotAsync();
        me = snapshot.Bodies.FirstOrDefault(b => b.ParticipantId == speakerId);
        them = snapshot.Bodies.FirstOrDefault(b => b.ParticipantId == otherId);
        if (me is null || them is null || me.Asleep || Coming.AlreadyThere(me, them)) return;
        if (await places.JoinAsync(speakerId, otherId) is null) return;
        await ArrivedAsync(partyId, speakerId, otherId);

        var where = snapshot.Places.FirstOrDefault(pl => pl.Id == them.PlaceId) is { } place
            ? place.Spots.FirstOrDefault(s => s.Id == them.SpotId) is { } spot ? $"{spot.At} {spot.Name}" : $"{place.At} {place.Name}"
            : "where they are";
        var clock = grains.GetGrain<IWorldClockGrain>(partyId);
        await clock.RecordAsync(new WorldActivity
        {
            PersonaId = speakerId, PersonaName = name(speakerId), App = "places", Action = "walk",
            Summary = $"heads over to {name(otherId)} {where}, like they said they would", WithPersonaId = otherId,
        });

        var until = DateTimeOffset.UtcNow + ArrivalWait;
        while (DateTimeOffset.UtcNow < until)
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            var body = (await places.GetSnapshotAsync()).Bodies.FirstOrDefault(b => b.ParticipantId == speakerId);
            if (body is { IsWalking: false }) break;
        }
        await clock.TickNowAsync(speakerId, $"You just got to {name(otherId)} {where}, like you said you would in your messages. You're here in person now: say hi out loud.");
    }
}

public static class Coming
{
    public const double Threshold = 0.6;

    public static bool AlreadyThere(Places.Body me, Places.Body them)
        => (me.DestPlaceId ?? me.PlaceId) == them.PlaceId && (me.DestSpotId ?? me.SpotId) == them.SpotId;

    public static TimeSpan Delay(string? said)
    {
        var t = (said ?? string.Empty).ToLowerInvariant();
        string[] later = { "in a bit", "in a minute", "in a sec", "in a moment", "few min", "after this", "once i", "when i" };
        return later.Any(t.Contains) ? TimeSpan.FromSeconds(45 + Random.Shared.Next(45)) : TimeSpan.FromSeconds(5 + Random.Shared.Next(10));
    }
}
