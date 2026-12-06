using System.Text.Encodings.Web;
using System.Text.Json;
using PartyTown.Grains.Generation;

namespace PartyTown.World.Mind;

public sealed record MindTurn(long Ts, bool Own, string Text);

public static class MindView
{
    public const string Assistant = "assistant";
    public const string User = "user";
    public const string EarlierHere = "earlier here";

    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private const string Stops = ".!?…:;,";

    private sealed record Placed(int Index, MindTurn Turn);

    public static IReadOnlyList<MindTurn> Speech(MindSnapshot mind, Guid roomId, string? audience, long? heldFrom, DateTimeOffset now)
    {
        var slack = (long)MindRules.SaidSlack.TotalMilliseconds;
        var shown = MindRules.Shown(mind, audience, MindRules.SpeechShown, now)
            .Where(e => !(e.Kind == MindKinds.Said && e.RoomId == roomId && heldFrom is { } from && e.Ts >= from - slack))
            .Where(e => !(e.Kind == MindKinds.Thought && e.Declined))
            .ToList();
        return Assemble(mind, shown, now, e => e.RoomId == roomId ? EarlierHere : e.Where, e => e.Kind switch
        {
            MindKinds.Thought => Own(e, $"<thought>{Escape(Joined(e.Text, e.Intent))}</thought>"),
            MindKinds.Mull or MindKinds.Stock or MindKinds.Aside => Own(e, $"<thought>{Escape(e.Text)}</thought>"),
            _ => WorldSide(e, now),
        });
    }

    public static List<LlmChatMessage> Weave(IReadOnlyList<MindTurn> turns, IReadOnlyList<(long? At, bool Own, LlmChatMessage Message)> history)
    {
        var times = Times(history);
        var mind = turns.OrderBy(t => t.Ts).ToList();
        var woven = new List<(MindTurn? Turn, bool Own, LlmChatMessage? Message)>();
        var next = 0;
        for (var i = 0; i < history.Count; i++)
        {
            while (next < mind.Count && mind[next].Ts <= times[i]) woven.Add((mind[next], mind[next++].Own, null));
            woven.Add((null, history[i].Own, history[i].Message));
        }
        while (next < mind.Count) woven.Add((mind[next], mind[next++].Own, null));

        var messages = new List<LlmChatMessage>();
        var pending = new List<MindTurn>();
        foreach (var (turn, own, message) in woven)
        {
            if (turn is not null)
            {
                if (pending.Count > 0 && pending[0].Own != turn.Own) Flush(messages, pending);
                pending.Add(turn);
                continue;
            }
            if (pending.Count > 0 && pending[0].Own && own)
            {
                messages.Add(message! with { Content = $"{string.Join("\n", pending.Select(p => p.Text))}\n{message!.Content}" });
                pending.Clear();
                continue;
            }
            Flush(messages, pending);
            messages.Add(message!);
        }
        Flush(messages, pending);
        return messages;
    }

    public static List<LlmChatMessage> Life(MindSnapshot mind, string? audience, DateTimeOffset now)
    {
        var shown = MindRules.Shown(mind, audience, MindRules.LifeShown, now)
            .Where(e => !(e.Kind == MindKinds.Thought && e.Declined))
            .ToList();
        return Merge(Assemble(mind, shown, now, e => e.Where, e => e.Kind switch
        {
            MindKinds.Thought => Own(e, Voiced(e)),
            MindKinds.Mull or MindKinds.Stock or MindKinds.Aside => new MindTurn(e.Ts, false, Tag("you-thought", e.Ts, now, e.Text)),
            _ => WorldSide(e, now),
        }), now);
    }

    public static List<LlmChatMessage> Mull(MindSnapshot mind, DateTimeOffset now)
    {
        var shown = MindRules.Shown(mind, null, MindRules.MullShown, now).Where(e => e.Privy is null).ToList();
        return Merge(Assemble(mind, shown, now, e => e.Where, e => e.Kind switch
        {
            MindKinds.Thought => Own(e, Joined(e.Text, e.Intent)),
            MindKinds.Mull or MindKinds.Stock or MindKinds.Aside => Own(e, e.Text),
            _ => WorldSide(e, now),
        }), now);
    }

    public static string? Tail(MindSnapshot mind, DateTimeOffset now)
    {
        var from = (now - MindRules.TailFor).ToUnixTimeMilliseconds();
        var mull = mind.Entries.Where(e => e.Kind == MindKinds.Mull && e.Ts > from && !string.IsNullOrWhiteSpace(e.Text)).MaxBy(e => e.Ts);
        return mull is null
            ? null
            : $"What you were turning over when you last had a moment ({WorldStream.Ago(mull.Ts, now)}): {WorldStream.Clip(mull.Text, MindRules.TailMax)}";
    }

    public static string Reported(IEnumerable<MindEntry> entries, DateTimeOffset now)
        => string.Join("\n", entries.OrderBy(e => e.Ts).Select(e => $"- {MindRules.At(e.Ts, now)}, {Report(e)}"));

    public static string? LastIntent(MindSnapshot mind, long since)
        => mind.Entries.Where(e => e.Kind == MindKinds.Thought && e.Ts >= since).MaxBy(e => e.Ts)?.Intent;

    private static string Report(MindEntry e) => e.Kind switch
    {
        MindKinds.Deed => $"did: {e.Text}",
        MindKinds.Thought => $"thought: {e.Text}" + (string.IsNullOrWhiteSpace(e.Intent) ? string.Empty : $" (meaning to: {e.Intent})")
            + (e.Declined ? " (and thought better of it)" : string.Empty),
        MindKinds.Mull => $"mulled: {e.Text}",
        MindKinds.Stock => $"took stock: {e.Text}",
        MindKinds.Aside => $"thought: {e.Text}",
        MindKinds.Said => $"in {e.Where ?? "a conversation"}: " + (string.IsNullOrWhiteSpace(e.Heard) ? string.Empty : $"{e.Heard} / ") + $"you: {e.Text}",
        MindKinds.Lived => $"happened to you: {e.Text}",
        MindKinds.World => $"happened: {e.Text}",
        MindKinds.Body => $"felt: {e.Text}",
        MindKinds.Recalled => $"came to mind: {e.Text}",
        _ => $"{e.Kind}: {e.Text}",
    };

    private static List<MindTurn> Assemble(MindSnapshot mind, IReadOnlyList<MindEntry> shown, DateTimeOffset now,
        Func<MindEntry, string?> elsewhere, Func<MindEntry, MindTurn> single)
    {
        var placed = new List<Placed>();
        var blocks = new List<(Guid? Room, string? Where, List<int> Lines)>();
        for (var i = 0; i < shown.Count; i++)
        {
            var e = shown[i];
            if (e.Kind != MindKinds.Said)
            {
                placed.Add(new Placed(i, single(e)));
                continue;
            }
            var where = elsewhere(e);
            var open = blocks.FindLastIndex(b => b.Room == e.RoomId && b.Where == where);
            if (open >= 0 && e.Ts - shown[blocks[open].Lines[^1]].Ts <= (long)MindRules.ElsewhereWithin.TotalMilliseconds)
            {
                blocks[open].Lines.Add(i);
                continue;
            }
            blocks.Add((e.RoomId, where, new List<int> { i }));
        }
        foreach (var block in blocks)
        {
            var last = block.Lines[^1];
            placed.Add(new Placed(last, new MindTurn(shown[last].Ts, false, Elsewhere(block.Where, block.Lines.Select(l => shown[l]).ToList(), now))));
        }
        var turns = placed.OrderBy(p => p.Index).Select(p => p.Turn).ToList();
        if (!string.IsNullOrWhiteSpace(mind.Gist)) turns.Insert(0, new MindTurn(0, false, $"<earlier>{Escape(mind.Gist.Trim())}</earlier>"));
        return turns;
    }

    private static string Elsewhere(string? where, IReadOnlyList<MindEntry> lines, DateTimeOffset now)
    {
        var kept = lines.TakeLast(MindRules.ElsewhereExchanges).ToList();
        var said = kept.SelectMany(l => string.IsNullOrWhiteSpace(l.Heard)
            ? new[] { $"you: {Escape(l.Text)}" }
            : new[] { Escape(l.Heard), $"you: {Escape(l.Text)}" });
        var label = where is null ? string.Empty : $" where=\"{Escape(where).Replace('"', '\'')}\"";
        return $"<elsewhere at=\"{MindRules.At(kept[0].Ts, now)}\"{label}>\n{string.Join("\n", said)}\n</elsewhere>";
    }

    private static MindTurn WorldSide(MindEntry e, DateTimeOffset now) => new(e.Ts, false, e.Kind switch
    {
        MindKinds.Deed => Tag("did", e.Ts, now, e.Text),
        MindKinds.Lived or MindKinds.World => Tag("happened", e.Ts, now, e.Text),
        MindKinds.Body => Tag("body", e.Ts, now, e.Text),
        MindKinds.Recalled => Tag("came-to-mind", e.Ts, now, e.Text),
        _ => Tag(e.Kind, e.Ts, now, e.Text),
    });

    private static string Tag(string tag, long ts, DateTimeOffset now, string text)
        => $"<{tag} at=\"{MindRules.At(ts, now)}\">{Escape(text)}</{tag}>";

    private static MindTurn Own(MindEntry e, string text) => new(e.Ts, true, text);

    private static string Voiced(MindEntry e)
        => $"{{\"thought\": {JsonSerializer.Serialize(e.Text, Plain)}, \"intent\": {JsonSerializer.Serialize(e.Intent ?? string.Empty, Plain)}, \"decline\": false}}";

    private static string Joined(string text, string? intent)
    {
        var thought = text.Trim();
        if (string.IsNullOrWhiteSpace(intent)) return thought;
        if (thought.Length == 0) return intent.Trim();
        return $"{thought}{(Stops.Contains(thought[^1]) ? " " : ". ")}{intent.Trim()}";
    }

    private static string Escape(string? text) => (text ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static long[] Times(IReadOnlyList<(long? At, bool Own, LlmChatMessage Message)> history)
    {
        var first = history.Select(h => h.At).FirstOrDefault(a => a is not null) ?? long.MaxValue;
        var times = new long[history.Count];
        var before = first;
        for (var i = 0; i < history.Count; i++)
        {
            before = history[i].At ?? before;
            times[i] = before;
        }
        return times;
    }

    private static List<LlmChatMessage> Merge(IEnumerable<MindTurn> turns, DateTimeOffset now)
    {
        var messages = new List<LlmChatMessage>();
        var pending = new List<MindTurn>();
        foreach (var turn in turns)
        {
            if (pending.Count > 0 && (turn.Own || pending[0].Own != turn.Own)) Flush(messages, pending);
            if (turn.Own && messages.Count > 0 && messages[^1].Role == Assistant)
                messages.Add(new LlmChatMessage { Role = User, Content = $"<later at=\"{MindRules.At(turn.Ts, now)}\"/>" });
            pending.Add(turn);
        }
        Flush(messages, pending);
        return messages;
    }

    private static void Flush(List<LlmChatMessage> messages, List<MindTurn> pending)
    {
        if (pending.Count == 0) return;
        messages.Add(new LlmChatMessage { Role = pending[0].Own ? Assistant : User, Content = string.Join("\n", pending.Select(p => p.Text)) });
        pending.Clear();
    }
}
