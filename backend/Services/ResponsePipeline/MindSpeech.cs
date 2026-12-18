using PartyTown.Model;
using PartyTown.World.Apps;
using PartyTown.World.Mind;

namespace PartyTown.Services.ResponsePipeline;

public static class MindSpeech
{
    public static readonly TimeSpan IntentFresh = TimeSpan.FromMinutes(2);

    public const string LineOnly = "Write only the line itself now.";

    public static string InTheirHead(string name)
        => $"Whatever is inside {ThoughtGate.Open}…{ThoughtGate.Close} above is {First(name)}'s inner voice: nobody in the scene heard or read it.";

    public static string MayThinkFirst(string name, bool inPerson, bool pressed = false)
    {
        var first = First(name);
        var what = pressed
            ? $"what {first} doesn't say: the thing under the line, in the first person, the way a novel would give it"
            : $"what crosses {first}'s mind right now, in the first person, the way a novel would give it";
        return $"This one is worth a moment. Before the line, write one or two sentences of {first}'s inner voice inside {ThoughtGate.Open}…{ThoughtGate.Close}: {what}. Nobody in the scene hears it. Then, after the closing tag, what {first} {(inPerson ? "says out loud" : "sends")}.";
    }

    public static string First(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;

    public static long? HeldFrom(IEnumerable<ChatMessage> held)
        => held.Where(m => !string.IsNullOrWhiteSpace(m.Content)).Select(m => m.SendAt).FirstOrDefault(at => at is not null);

    public static bool IntentIsOwn(MindSnapshot mind, IReadOnlyList<MindTurn> turns, string? intent, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(intent)) return false;
        var since = (now - IntentFresh).ToUnixTimeMilliseconds();
        if (MindView.LastIntent(mind, since) is not { } last || last.Trim() != intent.Trim()) return false;
        var thought = mind.Entries.Where(e => e.Kind == MindKinds.Thought && e.Ts >= since).MaxBy(e => e.Ts);
        return thought is not null && turns.Any(t => t.Ts == thought.Ts && MindView.IsThought(t));
    }

    public static string? Where(string roomKind, Guid self, IReadOnlyList<ParticipantView> present, string? roomName)
    {
        string NameOf(Guid id) => present.Where(p => p.Id == id).Select(p => p.Name).FirstOrDefault() ?? "someone";
        var others = present.Where(p => p.Id != self).ToList();
        return roomKind switch
        {
            ChatGroupKinds.Direct when others.Count > 0 => $"DM with {others[0].Name}",
            ChatGroupKinds.Place => string.IsNullOrWhiteSpace(roomName) ? null : roomName.Trim(),
            _ when others.Count > 0 => Conversations.With(present.Select(p => p.Id), self, NameOf),
            _ => string.IsNullOrWhiteSpace(roomName) ? null : roomName.Trim(),
        };
    }

    public static string? Heard(ChatMessage? answering, IReadOnlyList<ParticipantView> present)
        => answering is { Content: { } said } && !string.IsNullOrWhiteSpace(said)
            ? $"{present.Where(p => p.Id == answering.SenderId).Select(p => p.Name).FirstOrDefault() ?? "Someone"}: {said.Trim()}"
            : null;

    public static MindEntry[] Left(Guid roomId, string? where, string line, string? heard, string? aside, string? recalled, long ts)
    {
        var entries = new List<MindEntry>();
        if (!string.IsNullOrWhiteSpace(recalled)) entries.Add(MindEntries.Recalled(roomId, recalled, ts - 2));
        if (!string.IsNullOrWhiteSpace(aside)) entries.Add(MindEntries.Aside(roomId, where, aside, ts - 1));
        entries.Add(MindEntries.Said(roomId, where, line, heard, ts));
        return entries.ToArray();
    }
}
