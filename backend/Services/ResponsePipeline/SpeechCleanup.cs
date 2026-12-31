using System.Text.RegularExpressions;

namespace PartyTown.Services.ResponsePipeline;

public static partial class SpeechCleanup
{
    [GeneratedRegex(@"^\s*[\[<({]+[^\]>)}\n]{0,200}[\]>)}]+\s*$")]
    private static partial Regex Wrapped();

    [GeneratedRegex(@"\b(?:error|exception|failed|failure|can'?t parse|cannot parse|unparseable|invalid|timeout|timed out|refused|unavailable)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FailureWord();

    [GeneratedRegex(@"^\s*(?:ERROR|Error|error)\s*:")]
    private static partial Regex ErrorPrefix();

    [GeneratedRegex(@"^[ \t]*#?[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}(?::[ \t]*|[ \t]*$)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex SpeakerId();

    [GeneratedRegex(@"(?:^|[.!?]\s+|\n\s*)(?:the|this) (?:text|prompt) above is (?:a (?:set|list|series) of |a prompt with |just |the )?instructions?\b", RegexOptions.IgnoreCase)]
    private static partial Regex TalksOfThePrompt();

    private static bool StepsOut(string text, string? selfName)
        => TalksOfThePrompt().IsMatch(text)
            || (!string.IsNullOrWhiteSpace(selfName) && Regex.IsMatch(text, $@"\bI(?:['’]ll| will| can) (?:write|voice) (?:it|this|that|one|a line|the (?:next )?line) as {Regex.Escape(selfName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0])}\s*(?:[.!?]|$)", RegexOptions.IgnoreCase));

    public static bool IsFailureMarker(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (Wrapped().IsMatch(t)) return FailureWord().IsMatch(t);
        return ErrorPrefix().Match(t) is { Success: true } prefix && FailureWord().IsMatch(t[prefix.Length..]);
    }

    [GeneratedRegex(@"\b(?:under|max(?:imum)?|at most|below|fewer than) \d+ words\b|\b\d+ words\b|\bstale words?\b|\bthe draft\b|\bstage direction|\b(?:reply|respond|answer|write|keep it|send it)\b[^.\n]{0,30}\bin (?:english|dutch|french|german|spanish|portuguese)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StrongNote();

    [GeneratedRegex(@"^\s*[A-Z][\w'-]+ (?:asks|says|wants|wrote|writes|mentions|mentioned|is asking|just asked|replied)\b|\bI(?:'ll| will| need to| have to| want to| should) (?:send|reply|respond|answer|write|keep)\b|\b(?:short|light|brief|one line|private line|keep it|avoid|leave out|in english|in dutch|in french|reply|respond)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WeakNote();

    [GeneratedRegex(@"^\s*(?:send(?:ing)? to [^\n:]{1,40}|reply|message|line|final|answer|my reply|text|draft)\s*:\s*", RegexOptions.IgnoreCase)]
    private static partial Regex LineLabel();

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex ParagraphBreak();

    private static int NoteScore(string paragraph)
        => 2 * StrongNote().Matches(paragraph).Count + WeakNote().Matches(paragraph).Count;

    public static event Action<string, string>? NoteDropped;

    public static string DropPlanningNote(string text)
    {
        var cut = CutPlanningNote(text);
        if (!ReferenceEquals(cut, text) && cut != text) NoteDropped?.Invoke(text, cut);
        return cut;
    }

    private static string CutPlanningNote(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        var paragraphs = ParagraphBreak().Split(text.Trim()).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (paragraphs.Count == 1)
            return NoteScore(paragraphs[0]) >= 4 && StrongNote().IsMatch(paragraphs[0]) ? string.Empty : text;
        var kept = paragraphs.SkipWhile(p => StrongNote().IsMatch(p) || NoteScore(p) >= 3).ToList();
        if (kept.Count == paragraphs.Count) return text;
        if (kept.Count == 0) return string.Empty;
        var line = LineLabel().Replace(string.Join("\n\n", kept), string.Empty).Trim();
        return line.Length > 1 && line[0] is '"' or '“' && line[^1] is '"' or '”' ? line[1..^1].Trim() : line;
    }

    public static string DropEcho(string text, string? answering)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(answering)) return text;
        var echo = answering.Trim();
        if (echo.Length < 12) return text;
        var t = text.TrimStart();
        if (!t.StartsWith(echo, StringComparison.OrdinalIgnoreCase)) return text;
        return t[echo.Length..].TrimStart(' ', ',', '-', '—', '–', ':', '\n').Trim();
    }

    [GeneratedRegex(@"<\|[^|>]{1,40}\|>")]
    private static partial Regex TemplateToken();

    [GeneratedRegex(@"(?<!\*)\*(?!\*)([^*\n]+)\*(?!\*)")]
    private static partial Regex Action();

    public static string StripStageDirections(string text)
    {
        var stripped = Action().Replace(text, m => IsNarration(m.Groups[1].Value) ? " " : m.Value);
        stripped = Regex.Replace(stripped, @"[ \t]{2,}", " ");
        stripped = Regex.Replace(stripped, @"^\s*[—–]\s+", "");
        return string.IsNullOrWhiteSpace(stripped) ? text : stripped.Trim();
    }

    private static bool IsNarration(string inner)
        => inner.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4 && char.IsLower(inner.TrimStart()[0]);

    public static string DropObviousVocative(string text, string? lastSpeakerName)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(lastSpeakerName)) return text;
        var first = lastSpeakerName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        var m = Regex.Match(text, $@"^\s*(?:{Regex.Escape(lastSpeakerName)}|{Regex.Escape(first)})(?:\s*[,:]\s*|\s+[—–-]\s+)(?=\S)", RegexOptions.IgnoreCase);
        if (!m.Success) return text;
        var rest = text[m.Length..];
        if (rest.Length < 3 || Regex.IsMatch(rest, @"^[A-Z][\w'-]*\s+and\b")) return text;
        return char.IsUpper(text.TrimStart()[0]) ? char.ToUpperInvariant(rest[0]) + rest[1..] : rest;
    }

    [GeneratedRegex(@"(?<![\w_])_(?!_)([^_\n]{3,300}?)_(?![\w_])")]
    private static partial Regex Underscored();

    [GeneratedRegex(@"[""“”]")]
    private static partial Regex QuoteMark();

    public const int GestureMax = 200;
    public const int GesturesPerLine = 2;

    [GeneratedRegex(@"^(?:she|he|they|her|his|their)\s", RegexOptions.IgnoreCase)]
    private static partial Regex ThirdPerson();

    [GeneratedRegex(@"^(?:I|I'[a-z]+|I’[a-z]+|my|we|you|your|no|not|never|so|very|really)\s", RegexOptions.IgnoreCase)]
    private static partial Regex FirstPerson();

    public static bool IsGesture(string inner, string? selfName = null)
    {
        var t = inner.Trim();
        var words = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return false;
        if (ThirdPerson().IsMatch(t)) return true;
        if (char.IsLower(t[0]) && words.Length >= 4) return true;
        return (char.IsLower(t[0]) || words.Length >= 3) && !FirstPerson().IsMatch(t);
    }

    public static bool HasGesture(string? text)
        => !string.IsNullOrWhiteSpace(text) && Action().Matches(text).Any(m => IsGesture(m.Groups[1].Value));

    public static string Gestures(string text, string? selfName = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        var s = Underscored().Replace(text, m => $"*{m.Groups[1].Value.Trim()}*");
        var gestures = new List<string>();
        var marked = Action().Replace(s, m =>
        {
            var inner = m.Groups[1].Value.Trim().Trim('[', ']').Trim();
            if (!IsGesture(inner, selfName)) return m.Value;
            if (gestures.Count >= GesturesPerLine) return " ";
            gestures.Add(inner.Length <= GestureMax ? inner : inner[..GestureMax].TrimEnd() + "…");
            return $"\u0001{gestures.Count - 1}\u0001";
        });
        if (gestures.Count == 0) return s.Trim();
        var spoken = QuoteMark().Replace(marked, string.Empty);
        spoken = Regex.Replace(spoken, @"\u0001(\d)\u0001", m => $"*{gestures[m.Groups[1].Value[0] - '0']}*");
        spoken = Regex.Replace(spoken, @"[ \t]{2,}", " ");
        spoken = Regex.Replace(spoken, @"[ \t]*\n\s*", "\n");
        return spoken.Trim();
    }

    private static string OutsideGestures(string text, Func<string, string> change)
    {
        var starred = Underscored().Replace(text, m => $"*{m.Groups[1].Value}*");
        var sb = new System.Text.StringBuilder();
        var last = 0;
        foreach (Match m in Action().Matches(starred))
        {
            sb.Append(change(starred[last..m.Index])).Append(m.Value);
            last = m.Index + m.Length;
        }
        return sb.Append(change(starred[last..])).ToString();
    }

    public static string Spoken(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return text ?? string.Empty;
        var spoken = Action().Replace(text, m => IsGesture(m.Groups[1].Value) ? " " : m.Value);
        return Regex.Replace(spoken, @"\s{2,}", " ").Trim();
    }

    public static string Clean(string? text, string? selfName, bool gestures = false)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        if (IsFailureMarker(text)) return string.Empty;
        var s = DropPlanningNote(Regex.Replace(Passing.StripToken(TemplateToken().Replace(text, " ")), @"[ \t]{2,}", " ").Trim());
        if (IsFailureMarker(s)) return string.Empty;
        if (s.StartsWith("private ", StringComparison.Ordinal) && text.Contains("<|channel|>")) s = s[8..].TrimStart();
        s = SpeakerId().Replace(Regex.Replace(s, @"(^|\s)#[A-Za-z][\w-]*:\s*", "$1"), string.Empty).Trim();
        if (StepsOut(s, selfName)) return string.Empty;
        if (!string.IsNullOrWhiteSpace(selfName))
        {
            var prefix = new Regex($@"^\**{Regex.Escape(selfName)}\**\s*:\s*{(gestures ? @"(?:\*\*)?" : @"\**")}\s*", RegexOptions.IgnoreCase);
            s = prefix.Replace(s, string.Empty);
            var first = selfName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            var self = Regex.Match(s, $@"^(?:{Regex.Escape(selfName)}|{Regex.Escape(first)})\s*,\s*(?=\S)", RegexOptions.IgnoreCase);
            if (self.Success && s.Length - self.Length >= 3)
                s = char.ToUpperInvariant(s[self.Length]) + s[(self.Length + 1)..];
            var possessive = $@"(?<!\b(?:the|this|that|a|an|last|next|every|my|your|our)\s)\b(?:{Regex.Escape(selfName)}|{Regex.Escape(first)})['’]s\b(?!\s+(?:here|there|not|going|gonna|been|got|fine|right|ok|okay|back|done|just|still)\b)";
            string Mine(string part) => Regex.Replace(Regex.Replace(part, $@"(^|[.!?]\s+){possessive}", "$1My"), possessive, "my");
            s = gestures ? OutsideGestures(s, Mine) : Mine(s);
        }
        return gestures ? Gestures(s.Trim(), selfName) : StripStageDirections(s.Trim());
    }
}
