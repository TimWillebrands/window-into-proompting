using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using PartyTown.Grains.Generation;
using PartyTown.Logging;
using PartyTown.Model;
using PartyTown.Services.Streaming;
using PartyTown.World.Mind;

namespace PartyTown.Services.ResponsePipeline;

public sealed class SpeakingSession(ILlmRouterGrain router, IReadOnlyList<ParticipantView> allParticipants, ILogger? logger = null, IReadOnlyDictionary<Guid, string>? gone = null)
{
    public async Task<SpeakingResult> GenerateResponseOnlyAsync(
        SelfView persona,
        IReadOnlyList<ChatMessage> history,
        Func<string, string, bool, Task> onEvent,
        CancellationToken cancellationToken,
        string? turnInstruction = null,
        string? memoryToReference = null,
        IReadOnlyList<string>? stances = null,
        string? feeling = null,
        string? presence = null,
        IReadOnlyList<string>? avoidWords = null,
        bool inPerson = false,
        double? gravity = null,
        bool opening = false,
        RepairHint? repair = null,
        string? pass = null,
        IReadOnlyList<MindTurn>? mind = null,
        bool intentIsTheirs = false,
        bool mayThink = true,
        string? stirred = null,
        bool shows = false,
        string? lens = null,
        double? roll = null)
    {
        var others = allParticipants.Where(p => p.Id != persona.Id).ToList();
        var nameById = Speakers.Names(allParticipants, gone);
        var said = history.Where(m => !string.IsNullOrWhiteSpace(m.Content)).ToList();
        var pressed = !string.IsNullOrWhiteSpace(stirred);
        var body = inPerson && Gesture.Offered(gravity, pressed,
            Gesture.Recent(said.Where(m => m.SenderId == persona.Id).Select(m => m.Content)), roll ?? Random.Shared.NextDouble());
        var messages = new List<LlmChatMessage>
        {
            new()
            {
                Role = "system",
                Content = Instruction(World.Self.KnotRules.WithLens(ComposeIdentity(persona), lens), persona, others, memoryToReference, stances, presence, inPerson, body),
                Name = persona.Id.ToString()
            }
        };

        var lines = said.Select(message => new LlmChatMessage
        {
            Role = message.SenderId == persona.Id ? "assistant" : "user",
            Content = message.SenderId == persona.Id
                ? (message.Content ?? string.Empty)
                : ChatMessageRenderer.Render(
                    message,
                    nameById.TryGetValue(message.SenderId, out var n) ? n : Speakers.Unnamed),
            Name = message.SenderId.ToString()
        }).ToList();
        var thinking = mind is { Count: > 0 };
        messages.AddRange(thinking
            ? MindView.Weave(mind!, said.Select((m, i) => (m.SendAt, lines[i])).ToList())
            : lines);

        var intentIsOwn = thinking && intentIsTheirs;
        var guidanceParts = new List<string>();
        if (opening)
            guidanceParts.Add(Opening(inPerson));
        if (!intentIsOwn && !string.IsNullOrWhiteSpace(feeling))
            guidanceParts.Add($"How this moment hits you: {feeling.Trim()}");
        if (!intentIsOwn && !string.IsNullOrWhiteSpace(turnInstruction))
            guidanceParts.Add($"What you mean to get across: {turnInstruction.Trim()} Say it your own way, and leave out whatever you already said lately.");
        if (pressed)
            guidanceParts.Add(stirred!.Trim());
        if (!string.IsNullOrWhiteSpace(memoryToReference))
        {
            var subjects = PresentSubjectsIn(memoryToReference, others);
            var addressCue = subjects.Count == 0
                ? string.Empty
                : $" {JoinNames(subjects)} {(subjects.Count == 1 ? "is" : "are")} right here in the room — say it to {(subjects.Count == 1 ? subjects[0] : "them")} directly, not about them.";
            guidanceParts.Add($"A memory that may be on your mind: \"{memoryToReference.Trim()}\". Only if it fits what's being said now, work a specific from it in; otherwise leave it.{addressCue}");
        }
        if (repair is { } missed)
            guidanceParts.Add(Repair(missed));
        var lastOther = history.LastOrDefault(m => m.SenderId != persona.Id && !string.IsNullOrWhiteSpace(m.Content));
        if (avoidWords is { Count: > 0 })
            guidanceParts.Add($"Leave these words out this time, they've gone stale here: {string.Join(", ", avoidWords.Take(8))}.");
        var lastOtherName = lastOther is null ? null : nameById.GetValueOrDefault(lastOther.SenderId);
        var length = UtteranceRhythm.Pick(UtteranceRhythm.Words(SpeechCleanup.Spoken(lastOther?.Content)), Random.Shared.NextDouble(), gravity);
        var invited = thinking && mayThink && (pressed || length == UtteranceRhythm.Length.Full);
        if (thinking)
            guidanceParts.Add(MindSpeech.InTheirHead(persona.Name));
        guidanceParts.Add(UtteranceRhythm.Cue(length));
        guidanceParts.Add(OnlyTheLine(persona.Name, inPerson, opening));
        if (thinking)
            guidanceParts.Add(invited ? MindSpeech.MayThinkFirst(persona.Name, inPerson, Angles.Pick(pressed, shows, Random.Shared.NextDouble())) : MindSpeech.LineOnly);
        if (!string.IsNullOrWhiteSpace(pass))
            guidanceParts.Add(pass);
        if (guidanceParts.Count > 0)
        {
            messages.Add(new LlmChatMessage
            {
                Role = "system",
                Content = string.Join("\n", guidanceParts),
                Name = persona.Id.ToString()
            });
        }

        using var generateSpan = Tracing.Persona.StartActivity("persona.generate", ActivityKind.Internal);
        generateSpan?.SetTag("persona.id", persona.Id);
        generateSpan?.SetTag("persona.name", persona.Name);
        generateSpan?.SetTag("speech.gravity", gravity);
        generateSpan?.SetTag("speech.length", length.ToString());
        generateSpan?.SetTag("speech.stirred", pressed);
        generateSpan?.SetTag("speech.body", body);

        var declined = false;
        var result = await new LlmCall(router, persona: persona.Id).StreamAsync(
            new LlmGenerationJob { Messages = messages }, pressed ? LlmTiers.Depth : LlmTiers.Voice, cancellationToken,
            chunk =>
            {
                if (!LlmGenerationEvent.IsRefusal(chunk)) return onEvent(chunk.Type, chunk.Data, false);
                declined = true;
                return Task.CompletedTask;
            }, generateSpan);
        generateSpan?.SetTag("speech.declined", declined);

        generateSpan?.SetTag("output.length", result.Content.Length);
        await onEvent(MessageStreamEvent.GenerationComplete, "finished", true);

        var (content, thought) = mind is null ? (result.Content, null) : ThoughtGate.Split(result.Content);
        var aside = invited && !declined ? thought : null;
        if (thought is not null)
            logger?.LogInformation("Aside {Persona} {Outcome} ({Length} chars)", persona.Name, invited ? "kept" : "uninvited, dropped", thought.Length);
        if (mind is not null)
            generateSpan?.SetTag("speech.aside", aside is not null);
        var passed = !declined && Passing.IsMark(content);
        generateSpan?.SetTag("speech.passed", passed);
        return new SpeakingResult
        {
            Passed = passed,
            Message = passed || declined ? null : SpeechCleanup.DropObviousVocative(
                SpeechCleanup.DropEcho(SpeechCleanup.Clean(content, persona.Name, gestures: body), lastOther?.Content),
                lastOtherName),
            Reasoning = result.Reasoning,
            Metadata = result.Attribution,
            Length = length,
            Aside = aside,
            OnlyThought = !passed && !declined && thought is not null && string.IsNullOrWhiteSpace(content),
            Declined = declined,
            Body = body,
        };
    }

    public static string Repair(RepairHint missed)
        => $"Just before you spoke, {missed.MissedSenderName} said: \"{missed.MissedContent.Trim()}\". You hadn't seen it when you wrote your last line; pick it up if that's natural.";

    public static string Opening(bool inPerson) => inPerson
        ? "Nobody just spoke to you. You're the one bringing this up now, so open it yourself: don't answer what they said last."
        : "Nobody just wrote to you. You're the one bringing this up now, so open it yourself: don't answer their last message.";

    public static string OnlyTheLine(string name, bool inPerson, bool opening = false)
    {
        return $"Now {(opening ? "write" : "reply with")} only what {MindSpeech.First(name)} {(inPerson ? "says out loud" : "sends")}, word for word: no plan, no notes on length, language or wording, no summary of what others said.";
    }

    private static string ComposeIdentity(SelfView self)
    {
        var parts = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(self.Bio))
            parts.Add(self.Bio.Trim());
        if (!string.IsNullOrWhiteSpace(self.SystemPrompt))
            parts.Add(self.SystemPrompt.Trim());
        return string.Join("\n\n", parts);
    }

    private static List<string> PresentSubjectsIn(string memory, IEnumerable<ParticipantView> others)
        => others
            .Where(p => !string.IsNullOrWhiteSpace(p.Name) && Regex.IsMatch(
                memory,
                $@"\b{Regex.Escape(p.Name)}\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .Select(p => p.Name)
            .ToList();

    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        1 => names[0],
        2 => $"{names[0]} and {names[1]}",
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
    };

    private static string Instruction(string personaPrompt, SelfView self, List<ParticipantView> others, string? memoryToReference, IReadOnlyList<string>? stances, string? presence = null, bool inPerson = false, bool body = false)
    {
        var othersSection = others.Count == 0
            ? "(no other participants)"
            : string.Join("\n", others.Select(p => Roster.Line(p)));

        var presentSubjects = string.IsNullOrWhiteSpace(memoryToReference)
            ? new List<string>()
            : PresentSubjectsIn(memoryToReference, others);
        var addressLine = presentSubjects.Count == 0
            ? string.Empty
            : $"\n{JoinNames(presentSubjects)} {(presentSubjects.Count == 1 ? "is" : "are")} here in the room with you. A memory about someone present is something you say to their face — \"you\", not \"she\" or \"he\".";
        var memorySection = string.IsNullOrWhiteSpace(memoryToReference)
            ? string.Empty
            : $"""


                # A memory surfacing for you
                {memoryToReference.Trim()}

                It may be on your mind. Only if it fits what's being said right now, let it drop in
                the way a callback does in real conversation: in passing, with its own specifics
                (names, places, plans), never recited. The conversation in front of you comes first;
                if it doesn't fit, leave it.{addressLine}
                """;

        var stanceSection = StanceBlock.Render(stances);
        var presenceSection = string.IsNullOrWhiteSpace(presence) ? string.Empty : presence.Trim() + "\n";

        return $"""
# You are: {self.Name} (ID: {self.Id})
{LivedSelf.SheetFraming}
{personaPrompt}

# Other participants
{othersSection}
{stanceSection}
{presenceSection}
# Style
{(inPerson ? LivedSelf.InPerson(body) : LivedSelf.ChatStyle)}
{memorySection}
""";
    }
}

public static class Speakers
{
    public const string Unnamed = "Unknown";

    public static Dictionary<Guid, string> Names(IEnumerable<ParticipantView> present, IReadOnlyDictionary<Guid, string>? gone)
    {
        var names = present.ToDictionary(p => p.Id, p => p.Name);
        foreach (var (id, name) in gone ?? new Dictionary<Guid, string>())
            if (!string.IsNullOrWhiteSpace(name)) names.TryAdd(id, name);
        return names;
    }

    public static List<Guid> Gone(IEnumerable<ChatMessage> history, IEnumerable<ParticipantView> present)
    {
        var here = present.Select(p => p.Id).ToHashSet();
        return history.Where(m => !string.IsNullOrWhiteSpace(m.Content) && !here.Contains(m.SenderId)).Select(m => m.SenderId).Distinct().ToList();
    }
}

public sealed record class SpeakingResult
{
    public bool Passed { get; init; }
    public string? Message { get; init; }
    public string? Reasoning { get; init; }
    public ChatMessageMetadata? Metadata { get; init; }
    public UtteranceRhythm.Length Length { get; init; }
    public string? Aside { get; init; }
    public bool OnlyThought { get; init; }
    public bool Declined { get; init; }
    public bool Body { get; init; }
}
