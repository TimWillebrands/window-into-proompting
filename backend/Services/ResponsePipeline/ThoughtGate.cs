using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using PartyTown.World.Mind;

namespace PartyTown.Services.ResponsePipeline;

public sealed partial class ThoughtGate(Func<string, Task> release)
{
    public const string Name = MindView.Aside;
    public const string Open = $"<{Name}>";
    public const string Close = $"</{Name}>";

    private const string Names = $"(?:{Name}|thought)";

    [GeneratedRegex($@"<{Names}(?:\s[^<>\n]{{0,200}})?>|</{Names}\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    private static readonly string[] Held = { Name, "thought" };

    private readonly Sieve _sieve = new();

    public string? Thought => _sieve.Thought;

    public async Task ChunkAsync(string chunk)
    {
        var said = _sieve.Feed(chunk);
        if (said.Length > 0) await release(said);
    }

    public async Task EndAsync()
    {
        var said = _sieve.End();
        if (said.Length > 0) await release(said);
    }

    public void Reset() => _sieve.Reset();

    public static (string Line, string? Thought) Split(string? text)
    {
        var sieve = new Sieve();
        var line = sieve.Feed(text ?? string.Empty) + sieve.End();
        return (line, sieve.Thought);
    }

    private sealed class Sieve
    {
        private readonly StringBuilder _held = new();
        private readonly StringBuilder _thinking = new();
        private readonly List<string> _thoughts = new();
        private int _depth;
        private bool _spoke;
        private bool _trim;

        public string? Thought => _thoughts.Count == 0 ? null : string.Join("\n", _thoughts);

        public string Feed(string chunk)
        {
            _held.Append(chunk);
            var said = new StringBuilder();
            while (true)
            {
                var text = _held.ToString();
                var tag = Tag().Match(text);
                if (!tag.Success)
                {
                    if (_depth > 0) return said.ToString();
                    var hold = HoldFrom(text);
                    said.Append(Say(text[..hold]));
                    _held.Clear().Append(text[hold..]);
                    return said.ToString();
                }
                var before = text[..tag.Index];
                var closing = tag.Value[1] == '/';
                _held.Clear().Append(text[(tag.Index + tag.Length)..]);
                if (_depth == 0)
                {
                    said.Append(Say(before));
                    if (closing) _trim = !_spoke;
                    else _depth = 1;
                    continue;
                }
                _thinking.Append(before);
                if (!closing)
                {
                    _depth++;
                    continue;
                }
                if (--_depth > 0) continue;
                Think(_thinking.ToString());
                _thinking.Clear();
                _trim = !_spoke;
            }
        }

        public string End()
        {
            var text = _held.ToString();
            _held.Clear();
            if (_depth == 0) return Say(text);
            Think(_thinking.Append(text).ToString());
            _thinking.Clear();
            _depth = 0;
            return string.Empty;
        }

        public void Reset()
        {
            _held.Clear();
            _thinking.Clear();
            _thoughts.Clear();
            _depth = 0;
            _spoke = false;
            _trim = false;
        }

        private static int HoldFrom(string text)
        {
            var at = text.LastIndexOf('<');
            return at >= 0 && MayBeTag(text[at..]) ? at : text.Length;
        }

        private static bool MayBeTag(string tail)
        {
            var closing = tail.Length > 1 && tail[1] == '/';
            var rest = tail[(closing ? 2 : 1)..];
            foreach (var name in Held)
            {
                if (name.StartsWith(rest, StringComparison.OrdinalIgnoreCase)) return true;
                if (!rest.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
                var after = rest[name.Length..];
                if (closing ? after.All(char.IsWhiteSpace) : char.IsWhiteSpace(after[0]) && after.Length <= 201 && after.AsSpan(1).IndexOfAny('<', '>', '\n') < 0) return true;
            }
            return false;
        }

        private string Say(string text)
        {
            if (_trim)
            {
                text = text.TrimStart();
                if (text.Length == 0) return text;
                _trim = false;
            }
            if (!string.IsNullOrWhiteSpace(text)) _spoke = true;
            return text;
        }

        private void Think(string text)
        {
            var thought = WebUtility.HtmlDecode(text).Trim();
            if (thought.Length > 0) _thoughts.Add(thought);
        }
    }
}
