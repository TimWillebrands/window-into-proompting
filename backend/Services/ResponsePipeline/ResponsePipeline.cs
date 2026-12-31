using System.Diagnostics;
using System.Text.Json;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Logging;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.Papertrail;
using PartyTown.Services.Streaming;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace PartyTown.Services.ResponsePipeline;

public sealed class ResponsePipeline(
    IGrainFactory grainFactory,
    IMemoryRepository memoryRepository,
    ILoggerFactory loggerFactory,
    ILogger<ResponsePipeline> logger,
    ISystemOneJudge judge,
    World.Self.FollowThrough? followThrough = null,
    World.Work.Responsibilities? responsibilities = null,
    World.Reflex.ReflexGate? reflex = null,
    SpeakingBackoff? backoff = null,
    World.Mind.Minds? minds = null,
    World.Self.Carrying? carrying = null,
    World.Work.Cdu.WorksSite? works = null)
{
    private static readonly JsonSerializerOptions WebOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan ThermostatBound = TimeSpan.FromMilliseconds(300);

    public async Task HandleAsync(
        Persona persona,
        Guid chatGroupId,
        ChatMessage triggeringMessage,
        IChatGroupGrain chatGroupGrain,
        InFlightStore store,
        CancellationToken ct)
    {
        if (triggeringMessage.SenderId == persona.Id)
            return;

        var partyId = await chatGroupGrain.GetPartyIdAsync();
        var roomCast = await chatGroupGrain.GetCastAsync();

        if (roomCast.Speaker(persona.Id) is not { } self)
        {
            logger.LogDebug(
                "Persona {PersonaName} is {Driver}-Effective in chat group {ChatGroupId}; skipping pipeline",
                persona.Name, roomCast.EffectiveOf(persona.Id)?.ToString() ?? "absent", chatGroupId);
            return;
        }

        using var turnSpan = Tracing.Persona.StartActivity("persona.turn", ActivityKind.Internal);
        turnSpan?.SetTag("persona.id", persona.Id);
        turnSpan?.SetTag("persona.name", persona.Name);
        turnSpan?.SetTag("chat_group.id", chatGroupId);
        turnSpan?.AddBaggage("posthog.ai.session_id", $"chat-{chatGroupId}");
        turnSpan?.SetTag("triggered_by.message_id", triggeringMessage.MessageId);
        turnSpan?.SetTag("triggered_by.sender_id", triggeringMessage.SenderId);

        logger.LogInformation(
            "Persona {PersonaName} notified of message {MessageId} in chat group {ChatGroupId}",
            persona.Name, triggeringMessage.MessageId, chatGroupId);

        var preHistory = UpTo(await chatGroupGrain.GetMessagesUntilAsync(int.MaxValue, listener: persona.Id), triggeringMessage);
        var isDirect = roomCast.IsDirect;
        var preRounds = UrgeMath.RoundsBefore(triggeringMessage, isDirect, self.Id, preHistory);
        var preUrge = UrgeMath.CalculateResponseUrge(self, preHistory, preRounds, directlyAddressed: UrgeMath.Addressed(triggeringMessage, isDirect, self.Id, preRounds));
        var preRecentSelf = UrgeMath.CountRecentSelfMessages(preHistory, persona.Id);
        turnSpan?.SetTag("urge.total", preUrge.Total);
        turnSpan?.SetTag("urge.mention", preUrge.MentionScore);
        turnSpan?.SetTag("urge.question", preUrge.QuestionScore);
        turnSpan?.SetTag("urge.silence_streak", preUrge.SilenceStreakScore);
        turnSpan?.SetTag("urge.cold_open", preUrge.ColdOpenScore);
        turnSpan?.SetTag("rounds.total_assistant", preRounds);
        turnSpan?.SetTag("rounds.recent_self", preRecentSelf);

        var capped = UrgeMath.Capped(triggeringMessage, isDirect, self.Id, preRounds);
        if (capped || UrgeMath.IsObviousSkip(preUrge, preRounds, preRecentSelf))
        {
            turnSpan?.SetTag("decision", capped ? "skip-cap" : "skip-obvious");
            var skipReason = capped
                ? $"{(isDirect ? "dm" : "alone")}-cap (rounds={preRounds}, max={UrgeMath.Rounds(isDirect)})"
                : $"obvious-skip (rounds={preRounds}, recentSelf={preRecentSelf})";
            logger.LogDebug(
                "Persona {PersonaName} silently skipped (urge={Urge:F2}, rounds={Rounds}, recentSelf={Self})",
                persona.Name, preUrge.Total, preRounds, preRecentSelf);
            await RecordSkipAsync(chatGroupGrain, persona, triggeringMessage, preUrge.Total, skipReason);
            return;
        }

        var weighing = new Reply(Torn: false, Named: UrgeMath.Addressed(triggeringMessage, isDirect, self.Id, preRounds) || UrgeMath.Names(self.Name, triggeringMessage.Content), Note: null);
        if (reflex is not null)
        {
            var thermostat = await ThermostatAsync(chatGroupId);
            var verdict = await reflex.PerceiveAsync(partyId, persona.Id, PerceptOf(triggeringMessage, roomCast, self, preHistory, chatGroupId, thermostat));
            turnSpan?.SetTag("reflex.proceed", verdict.Proceed);
            turnSpan?.SetTag("reflex.note", verdict.Note);
            if (!verdict.Proceed)
            {
                await RecordSkipAsync(chatGroupGrain, persona, triggeringMessage, preUrge.Total, $"reflex: {verdict.Note}");
                return;
            }
            if (verdict.LagMs > 0 && !await store.ReadAsync(chatGroupId, TimeSpan.FromMilliseconds(verdict.LagMs), ct))
            {
                await RecordSkipAsync(chatGroupGrain, persona, triggeringMessage, preUrge.Total, "reflex: read on to a newer line");
                return;
            }
            weighing = weighing with { Torn = verdict.Deliberate, Note = string.IsNullOrWhiteSpace(verdict.Note) ? null : $"reflex: {verdict.Note}" };
        }

        await TurnAsync(persona, chatGroupId, triggeringMessage, chatGroupGrain, store, partyId, roomCast, self, turnSpan, weighing, ct);
    }

    private sealed record Reply(bool Torn, bool Named, string? Note);

    public const string AsleepReason = "Asleep.";
    public const string UnsayableReason = "Nothing sayable came out.";
    private const string RaceReason = "Race-cancelled before speaking.";

    internal static List<ChatMessage> UpTo(IReadOnlyList<ChatMessage> all, ChatMessage trigger)
    {
        var before = all.Where(m => m.MessageId < trigger.MessageId && !string.IsNullOrWhiteSpace(m.Content)).ToList();
        before.Add(trigger);
        return before;
    }

    private async Task TurnAsync(
        Persona persona,
        Guid chatGroupId,
        ChatMessage triggeringMessage,
        IChatGroupGrain chatGroupGrain,
        InFlightStore store,
        Guid partyId,
        RoomCast roomCast,
        SelfView self,
        Activity? turnSpan,
        Reply weighing,
        CancellationToken ct)
    {
        var participantViews = roomCast.Views();
        var messageId = await chatGroupGrain.BeginTurnAsync(persona.Id, triggeringMessage.MessageId);
        turnSpan?.SetTag("result.message_id", messageId);

        var newCts = new CancellationTokenSource();
        var inFlight = store.Register(chatGroupId, messageId, newCts);

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, newCts.Token);
        var linkedCt = linkedCts.Token;
        var reason = weighing.Note;

        try
        {
            var history = await chatGroupGrain.GetMessagesUntilAsync(messageId, listener: persona.Id);

            await NotifyStreamAsync(chatGroupGrain, chatGroupId, messageId,
                MessageStreamEvent.PersonaEvaluatingResponse, persona.Id.ToString(), false);

            RepairHint? repairHint = store.ConsumeRepairHint(chatGroupId);
            if (repairHint is not null)
                turnSpan?.SetTag("repair.missed_message_id", repairHint.Value.MissedMessageId);

            if (await SleepsThroughAsync(chatGroupGrain, self, history, participantViews))
            {
                turnSpan?.SetTag("decision", "asleep");
                await DeclineAsync(chatGroupGrain, chatGroupId, messageId, persona.Id, AsleepReason, recall: null);
                return;
            }

            var presentPersonaIds = participantViews.Select(p => p.Id).ToList();
            var beat = await PersonaRecall.ForBeatAsync(memoryRepository, grainFactory,
                new BeatAnchors(persona.Id, partyId, presentPersonaIds, triggeringMessage.Content ?? string.Empty,
                    await PlaceOfAsync(roomCast, partyId, chatGroupId)),
                memoryLimit: 10, stanceLimit: 5, logger, linkedCt, roomCast.Member(persona.Id));
            var recollections = beat.Memories;
            turnSpan?.SetTag("recall.candidate_count", recollections.Count);

            if (recollections.Count > 0)
            {
                logger.LogInformation(
                    "Recall for persona {PersonaName} in party {PartyId}: {Candidates}",
                    persona.Name, partyId,
                    string.Join(", ", recollections.Select((r, i) =>
                        $"#{i + 1} {r.EdgeId:N}={r.Salience:F3} ({ArmTag(r.Arm)})")));
            }

            IReadOnlyList<string> stanceLines = beat.Stances.Select(StanceBlock.FormatLine).ToList();
            var ambivalenceCount = beat.Stances.Count(s => !string.IsNullOrEmpty(s.Contrast));
            turnSpan?.SetTag("stance.line_count", stanceLines.Count);
            turnSpan?.SetTag("stance.ambivalence_count", ambivalenceCount);

            var mayPass = Passing.Allowed(roomCast.IsDirect, weighing.Named, weighing.Torn, windingDown: false)
                || await WindingDownAsync(chatGroupId);
            turnSpan?.SetTag("speech.may_pass", mayPass);

            var replyingTo = $"{participantViews.Where(p => p.Id == triggeringMessage.SenderId).Select(p => p.Name).FirstOrDefault() ?? "Someone"}: {WorldStream.Clip(triggeringMessage.Content, 300)}";
            var spoken = await RunSpeakingPhaseAsync(
                chatGroupGrain, chatGroupId, messageId, self, participantViews, history,
                null, null, recollections, stanceLines, persona.Name, inFlight, linkedCt,
                async () =>
                {
                    await NotifyStreamAsync(chatGroupGrain, chatGroupId, messageId,
                        MessageStreamEvent.PersonaEvaluationComplete,
                        JsonSerializer.Serialize(new { personaId = persona.Id, instruction = (string?)null, reason, stop = false }, WebOptions),
                        false);
                    inFlight.MarkGenerationStarted(null, null, replyingTo);
                },
                roomCast.Kind == ChatGroupKinds.Place, triggeringMessage, repairHint, mayPass, roomCast.Kind);
            var result = spoken.Result;

            var pickedIndex = spoken.Memory is null
                ? (int?)null
                : recollections.ToList().IndexOf(spoken.Memory) + 1;
            turnSpan?.SetTag("recall.picked_index", pickedIndex);
            turnSpan?.SetTag("recall.auto_deployed", spoken.AutoDeployed);
            var recallLog = recollections.Count == 0 ? null : new RecallSummary
            {
                Candidates = recollections.Select((r, i) => new RecallCandidateSummary
                {
                    Index = i + 1,
                    Id = r.EdgeId,
                    Score = Math.Round(r.Salience, 4),
                    Weight = r.Weight,
                    RecallCount = r.RecallCount,
                    Arm = ArmTag(r.Arm),
                }).ToList(),
                Picked = pickedIndex,
                PickedId = spoken.Memory?.EdgeId,
                AutoDeployed = spoken.AutoDeployed ? true : null,
            };

            if (result.Passed)
            {
                turnSpan?.SetTag("decision", "passed");
                logger.LogInformation("Persona {PersonaName} let message {MessageId} go by", persona.Name, triggeringMessage.MessageId);
                await DeclineAsync(chatGroupGrain, chatGroupId, messageId, persona.Id, Passing.Reason, recallLog, passed: true);
                return;
            }

            if (string.IsNullOrWhiteSpace(result.Message))
            {
                turnSpan?.SetTag("decision", "unsayable");
                logger.LogWarning("Persona {PersonaName} produced no sayable line for message {MessageId}; declining", persona.Name, messageId);
                await DeclineAsync(chatGroupGrain, chatGroupId, messageId, persona.Id, UnsayableReason, recallLog);
                return;
            }

            turnSpan?.SetTag("decision", "respond");
            var appraisalJson = JsonSerializer.Serialize(new
            {
                personaId = persona.Id,
                instruction = (string?)null,
                reason,
                stop = false,
                recall = recallLog
            }, WebOptions);
            await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Spoke(
                result.Message ?? string.Empty, result.Reasoning, appraisalJson, result.Metadata, result.Aside, spoken.OpenedTo));
            spoken.Remember?.Invoke();
            if (reflex is not null) await reflex.NoteSpokeAsync(partyId, persona.Id, chatGroupId, messageId, initiated: false);
            followThrough?.Consider(partyId, chatGroupId, persona.Id);

            if (result.Metadata is not null)
            {
                turnSpan?.SetTag("llm.provider", result.Metadata.Provider);
                turnSpan?.SetTag("llm.model", result.Metadata.ModelName);
            }
            logger.LogInformation("Persona {PersonaName} completed response for message {MessageId}", persona.Name, messageId);
        }
        catch (OperationCanceledException)
        {
            var snap = inFlight.Snapshot();
            if (snap.RaceCancelled)
            {
                turnSpan?.SetTag("decision", "race-cancelled");
                logger.LogInformation(
                    "Persona {PersonaName} race-cancelled (msg {MessageId}, drafted {Chars} chars)",
                    persona.Name, messageId, snap.GeneratedText.Length);

                var raceAppraisal = JsonSerializer.Serialize(new
                {
                    personaId = persona.Id,
                    instruction = (string?)null,
                    reason = reason ?? RaceReason,
                    stop = false,
                    raceCancelled = true
                }, WebOptions);

                if (string.IsNullOrWhiteSpace(snap.GeneratedText))
                {
                    await EndDeclinedAsync(chatGroupGrain, chatGroupId, messageId, persona.Id, reason ?? RaceReason, raceAppraisal);
                    return;
                }

                string emote;
                try
                {
                    var emoteService = new PersonaEmoteService(
                        grainFactory.GetGrain<ILlmRouterGrain>(0),
                        loggerFactory.CreateLogger<PersonaEmoteService>());
                    emote = await emoteService.GenerateAbandonmentEmoteAsync(
                        self,
                        snap.GeneratedText,
                        snap.InterruptingMessage,
                        snap.InterruptingSenderName,
                        ct);
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Persona {PersonaName} emote generation threw — using literal fallback", persona.Name);
                    emote = PersonaEmoteService.GenerationFailureFallback;
                }

                await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Interrupted(emote, raceAppraisal));
                await NotifyStreamAsync(chatGroupGrain, chatGroupId, messageId, MessageStreamEvent.GenerationComplete, "interrupted", true);
            }
            else
            {
                turnSpan?.SetTag("decision", "cancelled");
                logger.LogDebug("Persona {PersonaName} generation cancelled (external)", persona.Name);
                await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Failed("cancelled"));
            }
        }
        catch (Exception ex)
        {
            turnSpan?.SetStatus(ActivityStatusCode.Error, ex.Message);
            turnSpan?.SetTag("decision", "error");
            logger.LogError(ex, "Persona {PersonaName} generation failed", persona.Name);
            await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Failed(ex.ToString()));
        }
        finally
        {
            store.Remove(chatGroupId, messageId);
        }
    }

    private static async Task DeclineAsync(
        IChatGroupGrain chatGroupGrain, Guid chatGroupId, int messageId, Guid personaId, string reason, RecallSummary? recall, bool passed = false)
    {
        var appraisal = JsonSerializer.Serialize(new
        {
            personaId,
            instruction = (string?)null,
            reason,
            stop = true,
            passed = passed ? true : (bool?)null,
            recall
        }, WebOptions);
        await EndDeclinedAsync(chatGroupGrain, chatGroupId, messageId, personaId, reason, appraisal);
    }

    private static async Task EndDeclinedAsync(
        IChatGroupGrain chatGroupGrain, Guid chatGroupId, int messageId, Guid personaId, string reason, string appraisal)
    {
        await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Declined(appraisal));
        await NotifyStreamAsync(chatGroupGrain, chatGroupId, messageId,
            MessageStreamEvent.PersonaDeclinedResponse,
            JsonSerializer.Serialize(new { personaId, reason }, WebOptions),
            true);
    }

    public async Task<string?> InitiateAsync(
        Persona persona,
        Guid chatGroupId,
        IChatGroupGrain chatGroupGrain,
        InFlightStore store,
        string intent,
        string? feeling,
        CancellationToken ct)
    {
        var partyId = await chatGroupGrain.GetPartyIdAsync();
        var roomCast = await chatGroupGrain.GetCastAsync();
        if (roomCast.Speaker(persona.Id) is not { } self)
            return null;

        var participantViews = roomCast.Views();

        using var turnSpan = Tracing.Persona.StartActivity("persona.initiate", ActivityKind.Internal);
        turnSpan?.SetTag("persona.id", persona.Id);
        turnSpan?.SetTag("persona.name", persona.Name);
        turnSpan?.SetTag("chat_group.id", chatGroupId);
        turnSpan?.AddBaggage("posthog.ai.session_id", $"chat-{chatGroupId}");

        var messageId = await chatGroupGrain.BeginTurnAsync(persona.Id);
        var newCts = new CancellationTokenSource();
        var inFlight = store.Register(chatGroupId, messageId, newCts);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, newCts.Token);
        var linkedCt = linkedCts.Token;

        var appraisalJson = JsonSerializer.Serialize(new
        {
            personaId = persona.Id,
            instruction = intent,
            reason = feeling,
            stop = false,
            initiative = true
        }, WebOptions);

        try
        {
            var history = await chatGroupGrain.GetMessagesUntilAsync(messageId, listener: persona.Id);
            var presentIds = participantViews.Select(p => p.Id).ToList();

            var beat = await PersonaRecall.ForBeatAsync(memoryRepository, grainFactory,
                new BeatAnchors(persona.Id, partyId, presentIds, intent, await PlaceOfAsync(roomCast, partyId, chatGroupId)),
                memoryLimit: 0, stanceLimit: 5, logger, linkedCt, roomCast.Member(persona.Id));
            IReadOnlyList<string> stanceLines = beat.Stances.Select(StanceBlock.FormatLine).ToList();

            var spoken = await RunSpeakingPhaseAsync(
                chatGroupGrain, chatGroupId, messageId, self, participantViews, history,
                intent, feeling, Array.Empty<RecalledMemory>(), stanceLines, persona.Name, inFlight, linkedCt,
                () =>
                {
                    inFlight.MarkGenerationStarted(feeling, intent);
                    return Task.CompletedTask;
                },
                roomCast.Kind == ChatGroupKinds.Place, roomKind: roomCast.Kind);
            var result = spoken.Result;

            if (string.IsNullOrWhiteSpace(result.Message))
            {
                logger.LogWarning("Persona {PersonaName} initiative in {ChatGroupId} produced no sayable line", persona.Name, chatGroupId);
                await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Declined(appraisalJson));
                return null;
            }

            await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Spoke(
                result.Message ?? string.Empty, result.Reasoning, appraisalJson, result.Metadata, result.Aside, spoken.OpenedTo));
            spoken.Remember?.Invoke();
            if (reflex is not null) await reflex.NoteSpokeAsync(partyId, persona.Id, chatGroupId, messageId, initiated: true);
            followThrough?.Consider(partyId, chatGroupId, persona.Id, initiated: true);
            return result.Message;
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Persona {PersonaName} initiative in {ChatGroupId} was cut off", persona.Name, chatGroupId);
            await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Declined(appraisalJson));
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Persona {PersonaName} initiative failed", persona.Name);
            await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Failed(ex.Message));
            throw;
        }
        finally
        {
            store.Remove(chatGroupId, messageId);
        }
    }

    public async Task<bool> SayAsync(Persona persona, Guid chatGroupId, IChatGroupGrain chatGroupGrain, string line)
    {
        var partyId = await chatGroupGrain.GetPartyIdAsync();
        var roomCast = await chatGroupGrain.GetCastAsync();
        if (roomCast.Speaker(persona.Id) is null) return false;
        var messageId = await chatGroupGrain.BeginTurnAsync(persona.Id);
        try
        {
            await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Spoke(line, null, null, null));
        }
        catch (Exception ex)
        {
            await chatGroupGrain.EndTurnAsync(messageId, new TurnOutcome.Failed(ex.Message));
            throw;
        }
        if (minds is not null)
            await minds.NoteAsync(partyId, persona.Id, MindSpeech.Left(
                chatGroupId, MindSpeech.Where(roomCast.Kind, persona.Id, roomCast.Views(), null), line, null, null, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        if (reflex is not null) await reflex.NoteSpokeAsync(partyId, persona.Id, chatGroupId, messageId, initiated: true);
        followThrough?.Consider(partyId, chatGroupId, persona.Id, initiated: true);
        return true;
    }

    private async Task RecordSkipAsync(IChatGroupGrain chatGroupGrain, Persona persona, ChatMessage trigger, double urge, string reason)
    {
        try
        {
            await chatGroupGrain.RecordSkippedTurnAsync(persona.Id, persona.Name ?? string.Empty, trigger.MessageId, urge, reason);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to record skip for persona {PersonaName}", persona.Name);
        }
    }

    public const int RecentLines = 8;

    public static World.Reflex.Percept PerceptOf(
        ChatMessage m, RoomCast cast, SelfView self, IReadOnlyList<ChatMessage> history, Guid roomId, ThermostatRead? thermostat = null)
    {
        var views = cast.Views();
        string Name(Guid id) => views.Where(v => v.Id == id).Select(v => v.Name).FirstOrDefault() ?? "Someone";
        var kind = cast.IsDirect ? World.Reflex.PerceptKind.Direct
            : cast.Kind == ChatGroupKinds.Place ? World.Reflex.PerceptKind.Speech
            : World.Reflex.PerceptKind.Line;
        var said = history.Where(h => !string.IsNullOrWhiteSpace(h.Content)).ToList();
        var context = said.Where(h => h.MessageId != m.MessageId).TakeLast(5)
            .Select(h => $"{Name(h.SenderId)}: {WorldStream.Clip(h.Content, 160)}").ToList();
        var traded = UrgeMath.CountTraded(said);
        var traders = said.TakeLast(traded).Select(h => Name(h.SenderId)).Distinct().ToList();
        var recent = said.TakeLast(RecentLines).ToList();
        return new World.Reflex.Percept(kind, m.SenderId, Name(m.SenderId),
            m.Content ?? string.Empty, roomId, Named: !cast.IsDirect && UrgeMath.Names(self.Name, m.Content), Context: context,
            Traded: traded, Traders: traders, Own: recent.Count(h => h.SenderId == self.Id), Recent: recent.Count,
            Thermostat: thermostat is { } read ? Thermostat.Cue(read.HeavyStreak, read.Circling, read.Fizzling, read.Reconfirming) : null,
            WindingDown: thermostat?.Stale == true, JustUs: UrgeMath.JustUs(m, cast.IsDirect, self.Id), OpenedUp: m.OpenedTo == self.Id);
    }

    private async Task<ThermostatRead?> ThermostatAsync(Guid chatGroupId)
    {
        try
        {
            return await grainFactory.GetGrain<IConversationThermostatGrain>(chatGroupId).PeekAsync().WaitAsync(ThermostatBound);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Thermostat read unavailable for Reflex in {ChatGroupId}", chatGroupId);
            return null;
        }
    }

    private static string ArmTag(RecallArm arm)
        => arm == RecallArm.Relevant ? "relevant" : "recent";

    private async Task StrengthenPickedMemoryAsync(Guid recollectionId, string? personaName)
    {
        try
        {
            await memoryRepository.StrengthenRecollectionAsync(recollectionId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex,
                "Strengthening write failed for recollection {RecollectionId} (persona {PersonaName})",
                recollectionId, personaName);
        }
    }

    private sealed record Spoken(SpeakingResult Result, RecalledMemory? Memory, bool AutoDeployed, Action? Remember = null, Guid? OpenedTo = null);

    private async Task<Spoken> RunSpeakingPhaseAsync(
        IChatGroupGrain chatGroupGrain,
        Guid chatGroupId,
        int messageId,
        SelfView self,
        IReadOnlyList<ParticipantView> fullParticipants,
        IReadOnlyList<ChatMessage> history,
        string? turnInstruction,
        string? feeling,
        IReadOnlyList<RecalledMemory> recalled,
        IReadOnlyList<string> stances,
        string personaName,
        InFlightGeneration inFlight,
        CancellationToken ct,
        Func<Task> voiceStarts,
        bool inPerson = false,
        ChatMessage? answering = null,
        RepairHint? repair = null,
        bool mayPass = false,
        string roomKind = ChatGroupKinds.Group)
    {
        var router = grainFactory.GetGrain<ILlmRouterGrain>(0);
        var gone = await GoneAsync(chatGroupGrain, fullParticipants, history);
        var session = new SpeakingSession(router, fullParticipants, logger, gone);
        var minding = MindOfAsync(chatGroupGrain, self.Id, chatGroupId);
        var bent = Bents.Of(self.Id);
        var livedSheet = LivedSheets.Lived(self.Id, self.SystemPrompt);
        var carriedPartyId = carrying is null ? Guid.Empty : await chatGroupGrain.GetPartyIdAsync();
        var knot = Knots.Of(self.Id);
        var held = carrying is null ? CarriedSnapshot.None : await carrying.ReadAsync(carriedPartyId, self.Id);
        var pressable = carrying is null
            ? new List<LettingOn.Item>()
            : LettingOn.Items(knot?.Knot, held, fullParticipants, self.Id)
                .Concat(Crossing.Items(answering is null ? Array.Empty<Want>() : await carrying.WantsAsync(carriedPartyId, self.Id, fullParticipants), held)).ToList();
        var company = pressable.Count == 0 ? null : await CompanyAsync(carriedPartyId, self.Id, fullParticipants);
        var weighing = Gravity.WeighAsync(judge.For(self.Id), self.Name,
            Gravity.State(self.Name, Gravity.Bio(self, livedSheet), self.Id, fullParticipants, history, answering, turnInstruction, inPerson,
                bent?.Standpoint, LettingOn.State(self.Name, knot?.Knot, pressable, DateTimeOffset.UtcNow, company), gone),
            recalled.Select(r => r.Snippet).ToList(), logger, ct, axes: Bents.Axes(self.Id),
            carrying: new Gravity.Carrying(knot?.Knot, pressable, held.Give, held.Spent));
        var skill = await KnowHowAsync(chatGroupGrain, self.Id, history);
        var presence = await PresenceAsync(chatGroupGrain, self, fullParticipants, World.Skills.SkillRules.Render(skill));
        if (livedSheet is { } lived)
            self = self with { Bio = null, SystemPrompt = lived };
        var avoidWords = await StaleWordsAsync(chatGroupGrain, self.Id);
        var window = ChatAttention.Window(history, await ReadFromAsync(chatGroupGrain, chatGroupId, self.Id)).Held;
        var weighed = await weighing;
        var gravity = weighed.Gravity;
        var stirred = weighed.Stirred;
        if (stirred is not null)
            logger.LogInformation("Persona {PersonaName} is pressed on {What} and {Outcome} (odds {Odds:F2}, give {Give:F2}, spent {Spent:F2})",
                personaName, stirred.Kind == CarriedKind.Unsaid ? $"something unsaid to {stirred.What.Toward}" : LettingOn.Name(stirred.Kind),
                stirred.Show ? "lets it show" : "covers it", stirred.Odds, held.Give, held.Spent);
        var mind = await minding;
        var (turns, intentIsTheirs) = Woven(mind, chatGroupId, window, turnInstruction);

        var (memory, autoDeployed) = recalled.Count == 0 ? (null, false) : RecallDeployment.ResolvePick(weighed, recalled);
        if (memory is not null)
        {
            logger.LogInformation(
                "Persona {PersonaName} {PickSource} memory #{Index} ({EdgeId}, salience {Salience:F3})",
                personaName, autoDeployed ? "auto-deployed (salience floor)" : "has on their mind",
                recalled.ToList().IndexOf(memory) + 1, memory.EdgeId, memory.Salience);
            if (memory.EdgeId != Guid.Empty)
                _ = StrengthenPickedMemoryAsync(memory.EdgeId, personaName);
        }
        else if (recalled.Count > 0)
        {
            logger.LogInformation("Persona {PersonaName} has none of {Count} memories on their mind ({Source})",
                personaName, recalled.Count, weighed.RecallWeighed ? "weighed" : "no view, nothing over the floor");
        }

        var gate = new Passing.Gate(chunk =>
        {
            inFlight.AppendChunk(chunk);
            return NotifyStreamAsync(chatGroupGrain, chatGroupId, messageId, LlmGenerationEvent.ContentChunk, chunk, false);
        });
        var thoughts = mind is null ? null : new ThoughtGate(gate.ChunkAsync);

        async Task TrackingOnEvent(string eventType, string data, bool done)
        {
            if (eventType == LlmGenerationEvent.ContentChunk)
            {
                if (string.IsNullOrEmpty(data)) return;
                if (thoughts is not null) await thoughts.ChunkAsync(data);
                else await gate.ChunkAsync(data);
                return;
            }
            if (eventType == MessageStreamEvent.GenerationComplete)
            {
                if (thoughts is not null) await thoughts.EndAsync();
                await gate.EndAsync();
            }
            await NotifyStreamAsync(chatGroupGrain, chatGroupId, messageId, eventType, data, done);
        }

        await voiceStarts();

        const int maxRetries = 2;
        var mayThink = true;
        SpeakingResult? result = null;
        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            try
            {
                if (attempt > 0)
                {
                    inFlight.ResetGeneratedText();
                    thoughts?.Reset();
                    gate.Reset();
                }

                result = await session.GenerateResponseOnlyAsync(
                    self,
                    window,
                    onEvent: TrackingOnEvent,
                    ct,
                    turnInstruction,
                    memory?.Snippet,
                    stances,
                    feeling,
                    presence,
                    avoidWords,
                    inPerson,
                    gravity,
                    opening: answering is null,
                    repair: repair,
                    pass: mayPass ? Passing.Cue : null,
                    mind: turns,
                    intentIsTheirs: intentIsTheirs,
                    mayThink: mayThink,
                    stirred: stirred is null ? null : LettingOn.Cue(stirred, knot?.Knot),
                    shows: stirred is { Show: true },
                    lens: knot?.Lens);
                logger.LogInformation("Persona {PersonaName} speaks with gravity {Gravity} and drew a {Length} line for message {MessageId}{Passed}",
                    personaName, gravity is { } g ? g.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) : "unweighed", result.Length, messageId,
                    result.Passed ? " (passed)" : string.Empty);
                if (result.Passed && !mayPass)
                {
                    logger.LogWarning("Persona {PersonaName} wrote a pass where none was offered (attempt {Attempt})", personaName, attempt + 1);
                    result = result with { Passed = false, Message = null };
                    if (attempt < maxRetries)
                    {
                        await RetryWaitAsync(chatGroupGrain, chatGroupId, messageId, attempt, ct);
                        continue;
                    }
                }
                if (result.Declined && attempt < maxRetries)
                {
                    logger.LogWarning("Persona {PersonaName} was declined a line{WithMind} (attempt {Attempt}); asking again without", personaName,
                        turns is null ? string.Empty : " with their Mind in it", attempt + 1);
                    turns = null;
                    intentIsTheirs = false;
                    await RetryWaitAsync(chatGroupGrain, chatGroupId, messageId, attempt, ct);
                    continue;
                }
                if (result.OnlyThought && attempt < maxRetries)
                {
                    logger.LogWarning("Persona {PersonaName} thought and wrote no line (attempt {Attempt})", personaName, attempt + 1);
                    mayThink = false;
                    await RetryWaitAsync(chatGroupGrain, chatGroupId, messageId, attempt, ct);
                    continue;
                }
                break;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (attempt < maxRetries)
            {
                logger.LogWarning(ex, "Persona {PersonaName} generation attempt {Attempt} failed, retrying", personaName, attempt + 1);
                await RetryWaitAsync(chatGroupGrain, chatGroupId, messageId, attempt, ct);
            }
        }

        Action? remember = null;
        Guid? openedTo = null;
        if (result is { Passed: false } && !string.IsNullOrWhiteSpace(result.Message))
        {
            var effort = bent is { Tack: not Bent.Unset } && skill?.Id == World.Skills.TackSkills.Id(bent.Tack)
                ? BentRules.CrossGrainEffort(bent.Bent, bent.Tack) : 0;
            _ = NoteSpokeAsync(chatGroupGrain, self, fullParticipants, history, bent, skill is not null, weighed.Ideas, effort);
            var at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var said = result;
            var towardId = Carrying.Toward(self.Id, answering, fullParticipants);
            if (stirred is { Show: true }) openedTo = stirred.What.Unsaid?.TowardId ?? towardId;
            var towardName = fullParticipants.Where(p => p.Id == towardId).Select(p => p.Name).FirstOrDefault();
            remember = () =>
            {
                if (mind is not null)
                    _ = NoteMindAsync(mind, self.Id, chatGroupId, roomKind, fullParticipants, answering, memory?.Snippet, said, at, stirred, knot?.Knot);
                carrying?.After(carriedPartyId, self.Id, self.Name, towardId, towardName, stirred, said.Message!, said.Aside);
            };
        }
        return new Spoken(result!, memory, autoDeployed, remember, openedTo);
    }

    private async Task<IReadOnlyDictionary<Guid, string>?> GoneAsync(IChatGroupGrain chatGroupGrain, IReadOnlyList<ParticipantView> present, IReadOnlyList<ChatMessage> history)
    {
        var gone = Speakers.Gone(history, present);
        if (gone.Count == 0) return null;
        try
        {
            var cast = await grainFactory.GetGrain<IPartyGrain>(await chatGroupGrain.GetPartyIdAsync()).GetCastAsync();
            return cast.Where(c => gone.Contains(c.Id)).ToDictionary(c => c.Id, c => c.Name);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "No names for {Count} speakers who left", gone.Count);
            return null;
        }
    }

    private async Task<string?> CompanyAsync(Guid partyId, Guid selfId, IReadOnlyList<ParticipantView> present)
    {
        try
        {
            return await grainFactory.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(partyId, selfId))
                .RenderAsync(present.Select(p => p.Id).ToList()).WaitAsync(ThermostatBound);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Ties unread for {PersonaId}; weighing without who the people are", selfId);
            return null;
        }
    }

    private sealed record SpeechMind(Guid PartyId, MindSnapshot Snapshot);

    private async Task<SpeechMind?> MindOfAsync(IChatGroupGrain chatGroupGrain, Guid personaId, Guid chatGroupId)
    {
        if (minds is null) return null;
        try
        {
            var partyId = await chatGroupGrain.GetPartyIdAsync();
            if (!await minds.OnAsync(partyId)) return null;
            return await minds.ReadAsync(partyId, personaId) is { } snapshot ? new SpeechMind(partyId, snapshot) : null;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Mind unavailable for {PersonaId}; speaking without it", personaId);
            return null;
        }
    }

    private (IReadOnlyList<MindTurn>? Turns, bool IntentIsTheirs) Woven(SpeechMind? mind, Guid chatGroupId, IReadOnlyList<ChatMessage> held, string? intent)
    {
        if (mind is null) return (null, false);
        try
        {
            var now = DateTimeOffset.UtcNow;
            var turns = MindView.Speech(mind.Snapshot, chatGroupId, MindSpeech.HeldFrom(held), now);
            return (turns, MindSpeech.IntentIsOwn(mind.Snapshot, turns, intent, now));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Mind view failed for room {ChatGroupId}; speaking without it", chatGroupId);
            return (Array.Empty<MindTurn>(), false);
        }
    }

    private async Task NoteMindAsync(
        SpeechMind mind, Guid personaId, Guid chatGroupId, string roomKind, IReadOnlyList<ParticipantView> present,
        ChatMessage? answering, string? recalled, SpeakingResult result, long ts, LettingOn.Stirred? stirred = null, Knot? knot = null)
    {
        try
        {
            var roomName = roomKind == ChatGroupKinds.Place ? await RoomNameAsync(mind.PartyId, chatGroupId) : null;
            var where = MindSpeech.Where(roomKind, personaId, present, roomName);
            var entries = MindSpeech.Left(
                chatGroupId, where, result.Message!, MindSpeech.Heard(answering, present), result.Aside, recalled, ts);
            if (stirred is not null && LettingOn.Remembered(stirred, result.Aside))
                entries = entries.Append(LettingOn.Note(chatGroupId, where, stirred, knot, null, ts + 1)).ToArray();
            await minds!.NoteAsync(mind.PartyId, personaId, entries);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Noting a line in the Mind of {PersonaId} failed", personaId);
        }
    }

    private async Task<string?> RoomNameAsync(Guid partyId, Guid chatGroupId)
    {
        try
        {
            return (await grainFactory.GetGrain<IPartyGrain>(partyId).GetChatGroups()).FirstOrDefault(g => g.Id == chatGroupId)?.Name;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Room name unknown for {ChatGroupId}", chatGroupId);
            return null;
        }
    }

    private async Task RetryWaitAsync(IChatGroupGrain chatGroupGrain, Guid chatGroupId, int messageId, int attempt, CancellationToken ct)
    {
        var wait = (backoff ?? SpeakingBackoff.Default).After(attempt + 1);
        await NotifyStreamAsync(chatGroupGrain, chatGroupId, messageId,
            MessageStreamEvent.GenerationRetry,
            JsonSerializer.Serialize(new { attempt = attempt + 1, nextAttemptInSeconds = (int)wait.TotalSeconds }, WebOptions),
            false);
        await Task.Delay(wait, ct);
    }

    private const int SkillWindow = 4;

    private async Task<string?> PresenceAsync(IChatGroupGrain chatGroupGrain, SelfView self, IReadOnlyList<ParticipantView> present, string knowHow)
    {
        try
        {
            var partyId = await chatGroupGrain.GetPartyIdAsync();
            var key = WorldKeys.Life(partyId, self.Id);
            var presenceTask = grainFactory.GetGrain<IPersonaSelfGrain>(key)
                .GetPresenceAsync(withDay: true);
            var tiesTask = grainFactory.GetGrain<IPersonaTiesGrain>(key).RenderAsync(present.Select(p => p.Id).ToList());
            var cueTask = grainFactory.GetGrain<IConversationThermostatGrain>(chatGroupGrain.GetPrimaryKey()).GetCueAsync();
            var (presence, ties, cue) = (await presenceTask, await tiesTask, await cueTask);
            presence += World.Economy.Money.Render(await grainFactory.GetGrain<World.Economy.IWalletGrain>(key).GetAsync(), DateTimeOffset.UtcNow);
            presence += await grainFactory.GetGrain<World.Places.IPlacesGrain>(partyId).GetKeyLinesAsync(self.Id);
            if (responsibilities is not null)
                presence += await responsibilities.RoleAsync(partyId, self.Id) + await responsibilities.RenderAsync(partyId, self.Id, DateTimeOffset.UtcNow);
            var block = string.IsNullOrWhiteSpace(ties) ? presence : $"{presence}\n{ties}";
            if (reflex is not null) block += await reflex.MindAsync(partyId, self.Id);
            if (works is not null) block += await works.ChannelFactsAsync(partyId, chatGroupGrain.GetPrimaryKey(), self.Id, self.Name, DateTimeOffset.UtcNow, CancellationToken.None);
            block += knowHow;
            return string.IsNullOrWhiteSpace(cue) ? block : $"{block}\n# The conversation\n{cue}\n";
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Presence failed for {PersonaName}; speaking without it", self.Name);
            return string.IsNullOrEmpty(knowHow) ? null : knowHow;
        }
    }

    private async Task<World.Skills.SkillView?> KnowHowAsync(IChatGroupGrain chatGroupGrain, Guid personaId, IReadOnlyList<ChatMessage> history)
    {
        try
        {
            var live = string.Join("\n", history.TakeLast(SkillWindow).Select(m => m.Content).Where(c => !string.IsNullOrWhiteSpace(c)));
            if (live.Length == 0) return null;
            var key = WorldKeys.Life(await chatGroupGrain.GetPartyIdAsync(), personaId);
            var skills = await grainFactory.GetGrain<World.Skills.ISkillsGrain>(key).GetAsync();
            return World.Skills.SkillRules.Match(skills, live);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Skills lookup failed for {PersonaId}", personaId);
            return null;
        }
    }

    private async Task<bool> SleepsThroughAsync(
        IChatGroupGrain chatGroupGrain, SelfView self, IReadOnlyList<ChatMessage> history, IReadOnlyList<ParticipantView> participants)
    {
        try
        {
            var trigger = history.LastOrDefault(m => m.SenderId != self.Id && !string.IsNullOrWhiteSpace(m.Content));
            if (trigger is null) return false;
            var partyId = await chatGroupGrain.GetPartyIdAsync();
            return await grainFactory.GetGrain<World.Places.IPlacesGrain>(partyId).IsAsleepAsync(self.Id);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Sleep check failed for {PersonaName}", self.Name);
            return false;
        }
    }

    private async Task<IReadOnlyList<string>> StaleWordsAsync(IChatGroupGrain chatGroupGrain, Guid personaId)
    {
        try
        {
            var partyId = await chatGroupGrain.GetPartyIdAsync();
            return await grainFactory.GetGrain<IWorldVoiceGrain>(partyId).GetStaleWordsAsync(personaId);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Stale words lookup failed");
            return Array.Empty<string>();
        }
    }


    private async Task<bool> WindingDownAsync(Guid chatGroupId)
    {
        try { return await grainFactory.GetGrain<IConversationThermostatGrain>(chatGroupId).IsWindingDownAsync(); }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Thermostat read failed for {ChatGroupId}", chatGroupId);
            return false;
        }
    }

    private async Task<int?> ReadFromAsync(IChatGroupGrain chatGroupGrain, Guid chatGroupId, Guid personaId)
    {
        try
        {
            var partyId = await chatGroupGrain.GetPartyIdAsync();
            var looks = await grainFactory.GetGrain<IPersonaAttentionGrain>(WorldKeys.Life(partyId, personaId)).GetLooksAsync();
            return ChatAttention.ReadFrom(looks.GetValueOrDefault(chatGroupId), DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Attention lookup failed for {PersonaId}", personaId);
            return null;
        }
    }

    private async Task NoteSpokeAsync(IChatGroupGrain chatGroupGrain, SelfView self, IReadOnlyList<ParticipantView> present,
        IReadOnlyList<ChatMessage> history, BentRead? bent, bool skilled, bool ideas, double effort)
    {
        try
        {
            var partyId = await chatGroupGrain.GetPartyIdAsync();
            var key = WorldKeys.Life(partyId, self.Id);
            var spoke = history.TakeLast(10).Where(m => !string.IsNullOrWhiteSpace(m.Content)).Select(m => m.SenderId).ToHashSet();
            var others = present.Where(p => p.Id != self.Id && p.Driver != DriverKind.System && spoke.Contains(p.Id)).Select(p => p.Id).ToList();
            var direct = present.Count == 2;
            var attended = bent?.Bent == Bent.Narcissist && history.TakeLast(SkillWindow).Any(m =>
                m.SenderId != self.Id && (direct || UrgeMath.Names(self.Name, m.Content)));
            var context = new SocialContext(Attended: attended, Direct: direct, Noisy: others.Count >= 3, Skilled: skilled, Ideas: ideas);
            var wear = BentRules.Wear(BentRules.Axes(bent?.Bent ?? Bent.Unset, Bent.Unset, bent?.Degree ?? BentDegree.Plain), context, effort);
            await grainFactory.GetGrain<IPersonaSelfGrain>(key).NoteSpokeAsync(self.Chattiness, wear);
            if (others.Count > 0)
                await grainFactory.GetGrain<IPersonaTiesGrain>(key).NoteExchangeAsync(others, direct: present.Count == 2);
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Social battery update failed for {PersonaName}", self.Name);
        }
    }

    private static Task NotifyStreamAsync(
        IChatGroupGrain chatGroupGrain,
        Guid chatGroupId,
        int messageId,
        string eventType,
        string data,
        bool done)
        => chatGroupGrain.NotifyStreamChunkAsync(messageId, new MessageStreamEvent
        {
            ChatGroupId = chatGroupId,
            Event = eventType,
            Data = data,
            Done = done
        });

    private async Task<Guid?> PlaceOfAsync(RoomCast roomCast, Guid partyId, Guid chatGroupId)
    {
        if (roomCast.Kind != ChatGroupKinds.Place) return null;
        try
        {
            return await grainFactory.GetGrain<World.Places.IPlacesGrain>(partyId).GetPlaceOfTalkRoomAsync(chatGroupId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Place lookup failed for chat group {ChatGroupId}; recalling without it", chatGroupId);
            return null;
        }
    }
}

public sealed record SpeakingBackoff(Func<int, TimeSpan> After)
{
    public static readonly SpeakingBackoff Default = new(failed => TimeSpan.FromSeconds(2 * failed));
    public static readonly SpeakingBackoff None = new(_ => TimeSpan.Zero);
}
