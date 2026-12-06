using PartyTown.Model;
using PartyTown.World.Apps;
using PartyTown.World.Mind;

namespace PartyTown.Services.ResponsePipeline;

public static class MindSpeech
{
    public static readonly TimeSpan IntentFresh = TimeSpan.FromMinutes(2);

    public const string InTheirHead = $"Whatever is inside {ThoughtGate.Open}…{ThoughtGate.Close} above only went through your head: nobody heard or read it.";

    public const string LineOnly = $"Write only the line now, with no {ThoughtGate.Open}.";

    public static string MayThinkFirst(bool inPerson)
        => $"This one is worth a moment, so don't answer straight away. First write what goes through your head, inside {ThoughtGate.Open}…{ThoughtGate.Close}: a sentence or two that only you see. Then, after the closing tag, what you {(inPerson ? "say out loud" : "send")}.";

    public static long? HeldFrom(IEnumerable<ChatMessage> held)
        => held.Where(m => !string.IsNullOrWhiteSpace(m.Content)).Select(m => m.SendAt).FirstOrDefault(at => at is not null);

    public static bool IntentIsOwn(MindSnapshot mind, IReadOnlyList<MindTurn> turns, string? intent, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(intent)) return false;
        var since = (now - IntentFresh).ToUnixTimeMilliseconds();
        if (MindView.LastIntent(mind, since) is not { } last || last.Trim() != intent.Trim()) return false;
        var thought = mind.Entries.Where(e => e.Kind == MindKinds.Thought && e.Ts >= since).MaxBy(e => e.Ts);
        return thought is not null && turns.Any(t => t.Own && t.Ts == thought.Ts);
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

    public static MindEntry[] Left(Guid roomId, string? where, string? privy, string line, string? heard, string? aside, string? recalled, long ts)
    {
        var entries = new List<MindEntry>();
        if (!string.IsNullOrWhiteSpace(recalled)) entries.Add(MindEntries.Recalled(roomId, recalled, privy ?? MindRules.PrivyOf(roomId), ts - 2));
        if (!string.IsNullOrWhiteSpace(aside)) entries.Add(MindEntries.Aside(roomId, where, aside, privy, ts - 1));
        entries.Add(MindEntries.Said(roomId, where, line, heard, privy, ts));
        return entries.ToArray();
    }
}
