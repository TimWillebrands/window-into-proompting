using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.SystemOne;

namespace PartyTown.World.Self;

public sealed class MomentAppraisal(
    ISystemOneJudge judge, IGrainFactory grains, ILogger<MomentAppraisal> logger, Desires.Mimesis? mimesis = null, Mind.Minds? minds = null)
{
    private const int MaxLines = 14;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, string> appraised = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(Guid Party, Guid Persona), long> stayed = new();

    private async Task<(List<string> Lines, Dictionary<Guid, BentAxes> Axes)> StandpointsAsync(Guid partyId, IReadOnlyList<ParticipantView> personas)
    {
        var lines = new List<string>();
        var axes = new Dictionary<Guid, BentAxes>();
        try
        {
            var cast = (await grains.GetGrain<IPartyGrain>(partyId).GetCastAsync()).ToDictionary(c => c.Id);
            foreach (var p in personas)
            {
                if (!cast.TryGetValue(p.Id, out var who)) continue;
                if (await Bents.EnsureKnownAsync(grains, who) is not { } read) continue;
                lines.Add(BentRules.State(p.Name, read.Standpoint));
                axes[p.Id] = read.Axes;
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Standpoints unread for {PartyId}", partyId);
        }
        return (lines, axes);
    }

    private async Task<(Func<Guid, string> Where, string Room, Guid? PlaceId)> WhereAsync(Moment moment)
    {
        if (moment.Source == MomentSources.Board) return (_ => "the Board", "the Board", null);
        var room = (await grains.GetGrain<IPartyGrain>(moment.PartyId).GetChatGroups()).FirstOrDefault(r => r.Id == moment.ThreadId);
        if (room is null) return (_ => "a conversation", "a conversation", null);
        var placeId = room.Kind == ChatGroupKinds.Place
            ? await grains.GetGrain<Places.IPlacesGrain>(moment.PartyId).GetPlaceOfTalkRoomAsync(room.Id)
            : null;
        return (self => Appraisal.Where(room.Kind, room.Name, self, moment.Present), $"#{room.Name}", placeId);
    }

    public async Task AppraiseAsync(Moment moment, IReadOnlySet<Guid> who)
    {
        var personas = moment.Present.Where(p => p.Driver == DriverKind.LLM && who.Contains(p.Id)).ToList();
        if (personas.Count == 0) return;
        var lines = Appraisal.Unseen(moment.Lines, appraised.GetValueOrDefault(moment.ThreadId));
        if (lines.Count < Appraisal.MinNewLines) return;
        appraised[moment.ThreadId] = Appraisal.Key(moment.Lines[^1]);
        try
        {
            var (where, room, placeId) = await WhereAsync(moment);
            var names = moment.Present.ToDictionary(p => p.Id, p => p.Name);
            var shown = lines.TakeLast(MaxLines).ToList();
            var transcript = string.Join("\n", shown
                .Select(l => $"{names.GetValueOrDefault(l.SenderId, "Someone")}: {WorldStream.Clip(l.Text, 240)}"));
            var (standpoints, axes) = await StandpointsAsync(moment.PartyId, personas);
            var state = Appraisal.State(standpoints, transcript);
            var speakers = lines.Select(l => l.SenderId).ToHashSet();
            var pairs = personas
                .SelectMany(p => moment.Present.Where(q => q.Id != p.Id && speakers.Contains(q.Id) && q.Driver != DriverKind.System).Select(q => (p, q)))
                .ToList();
            var questions = personas.ToDictionary(
                p => p.Id.ToString("N"),
                p => (SystemOneQuestion)Appraisal.Mood(p.Name));
            foreach (var (p, q) in pairs)
                questions[$"{p.Id:N}-{q.Id:N}"] = Appraisal.Toward(p.Name, q.Name);
            foreach (var p in personas)
                if (axes.GetValueOrDefault(p.Id) is { Regard: > 0, Feeling: > 0 } && pairs.Any(pair => pair.p.Id == p.Id))
                    questions[Appraisal.ToneKey(p.Id)] = Appraisal.Tone(p.Name);
            var mimetic = mimesis is null ? new() : await mimesis.EligibleAsync(moment.PartyId, pairs, DateTimeOffset.UtcNow);
            foreach (var (p, q, _) in mimetic) questions[Desires.Mimesis.Key(p, q)] = Desires.Mimesis.Question(p, q);
            var now = DateTimeOffset.UtcNow;
            var sayable = shown.Where(l => moment.Present.Any(q => q.Id == l.SenderId && q.Driver != DriverKind.System)).ToList();
            var staying = minds is not null && sayable.Count > 0 && await minds.OnAsync(moment.PartyId)
                ? personas.Where(p => Residue.May(stayed.GetValueOrDefault((moment.PartyId, p.Id)), now, axes.GetValueOrDefault(p.Id))).ToList()
                : new List<ParticipantView>();
            var said = sayable.Select(l => Residue.Option(names.GetValueOrDefault(l.SenderId, "Someone"), l.Text)).ToList();
            foreach (var p in staying) questions[Residue.Key(p.Id)] = Residue.Question(p.Name, said);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var answers = await judge.AskAsync(state, questions, cts.Token);
            var shifts = personas.Select(p => (p, Better: Appraisal.Better(answers.Choices.GetValueOrDefault(p.Id.ToString("N"))))).ToList();
            foreach (var (p, better) in shifts)
            {
                var self = grains.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(moment.PartyId, p.Id));
                if (placeId is { } at) await self.FeelAtAsync(at, where(p.Id), better, better);
                else await self.ShiftValenceAsync(better, where(p.Id));
                if (answers.Choices.TryGetValue(Appraisal.ToneKey(p.Id), out var tone))
                {
                    var delta = Appraisal.BatteryChange(axes.GetValueOrDefault(p.Id), tone);
                    if (delta != 0) await self.RechargeAsync(delta);
                }
                if (await grains.GetGrain<IPersonaCarriedGrain>(WorldKeys.Life(moment.PartyId, p.Id)).AppraisedAsync(better) is { } give)
                    logger.LogInformation("{Persona} let something show and it went {How}: give now {Give:F2}", p.Name, better >= 0.5 ? "well" : "badly", give);
            }
            foreach (var (p, q) in pairs)
                await grains.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(moment.PartyId, p.Id))
                    .ShiftWarmthAsync(q.Id, Appraisal.Better(answers.Choices.GetValueOrDefault($"{p.Id:N}-{q.Id:N}")));
            logger.LogInformation("Appraisal in {Where}: {Values}{Read}", room, string.Join(", ", shifts.Select(x => $"{x.p.Name}={x.Better:F2}")),
                standpoints.Count == 0 ? string.Empty : $" ({standpoints.Count} standpoints read)");
            if (staying.Count > 0) await StayAsync(moment, staying, sayable, names, axes, answers, where, now);
            if (mimetic.Count > 0) await mimesis!.CatchAsync(moment.PartyId, transcript, mimetic, answers, moment.Present);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Moment appraisal failed in {ThreadId}", moment.ThreadId);
        }
    }

    private async Task StayAsync(
        Moment moment, IReadOnlyList<ParticipantView> staying, IReadOnlyList<MomentLine> sayable, IReadOnlyDictionary<Guid, string> names,
        IReadOnlyDictionary<Guid, BentAxes> axes, SystemOneAnswers answers, Func<Guid, string> where, DateTimeOffset now)
    {
        foreach (var p in staying)
        {
            if (Residue.Pick(answers, Residue.Key(p.Id), sayable.Count, axes: axes.GetValueOrDefault(p.Id)) is not { } at) continue;
            var line = sayable[at];
            stayed[(moment.PartyId, p.Id)] = now.ToUnixTimeMilliseconds();
            var entry = Residue.Entry(moment, line, where(p.Id), names.GetValueOrDefault(line.SenderId, "Someone"), line.SenderId == p.Id, now.ToUnixTimeMilliseconds());
            await minds!.NoteAsync(moment.PartyId, p.Id, entry);
            logger.LogInformation("Residue for {Persona}: {Text}", p.Name, entry.Text);
        }
    }
}

public static class Appraisal
{
    public const int MinNewLines = 2;

    private static readonly IReadOnlyDictionary<string, string?> Moods = new Dictionary<string, string?>
    {
        ["better"] = "better than before",
        ["same"] = "about the same",
        ["worse"] = "worse than before",
    };

    private static readonly IReadOnlyDictionary<string, string?> Closeness = new Dictionary<string, string?>
    {
        ["better"] = "closer than before",
        ["same"] = "about the same",
        ["worse"] = "more distant or put off",
    };

    private static readonly IReadOnlyDictionary<string, string?> Tones = new Dictionary<string, string?>
    {
        ["distress"] = "someone else is hurting, upset or openly hostile",
        ["warmth"] = "the others are at ease and getting on warmly",
        ["neither"] = "neither comes through clearly",
    };

    public static string ToneKey(Guid personaId) => $"tone-{personaId:N}";

    public static ChoiceQuestion Tone(string name)
        => new($"What do the other people in this conversation show, leaving out {name}'s own feelings?", Tones);

    public static double BatteryChange(BentAxes axes, IReadOnlyDictionary<string, double> tone)
    {
        var room = new SocialContext(Tense: tone.GetValueOrDefault("distress") > 0.5, Warm: tone.GetValueOrDefault("warmth") > 0.5);
        return 0.05 * (BentRules.Wear(axes) - BentRules.Wear(axes, room));
    }

    public static ChoiceQuestion Mood(string name)
        => new($"How did this conversation leave {name}'s mood, compared to before it?", Moods);

    public static ChoiceQuestion Toward(string name, string other)
        => new($"By the end of this, how did {name} feel toward {other}?", Closeness);

    public static string Where(string kind, string roomName, Guid self, IReadOnlyList<ParticipantView> present)
    {
        var others = present.Where(p => p.Id != self && p.Driver != DriverKind.System).ToList();
        if (kind == ChatGroupKinds.Place || others.Count == 0) return kind == ChatGroupKinds.Direct ? "a chat" : $"#{roomName}";
        return kind == ChatGroupKinds.Direct
            ? $"your chat with {others[0].Name}"
            : Apps.Conversations.With(others.Select(p => p.Id), self, id => others.First(p => p.Id == id).Name);
    }

    public static string State(IReadOnlyList<string> standpoints, string transcript)
        => standpoints.Count == 0 ? transcript : $"{string.Join("\n", standpoints)}\n\n{transcript}";

    public static string Key(MomentLine line) => $"{line.SenderId:N}|{line.At}|{line.Text.GetHashCode()}";

    public static IReadOnlyList<MomentLine> Unseen(IReadOnlyList<MomentLine> lines, string? lastKey)
    {
        if (lastKey is null) return lines;
        var at = lines.ToList().FindLastIndex(l => Key(l) == lastKey);
        return at < 0 ? lines : lines.Skip(at + 1).ToList();
    }

    public static double Better(IReadOnlyDictionary<string, double>? choice)
    {
        if (choice is null || choice.Count == 0) return 0.5;
        var better = choice.GetValueOrDefault("better");
        var worse = choice.GetValueOrDefault("worse");
        return Math.Clamp(0.5 + (better - worse) / 2, 0, 1);
    }
}
