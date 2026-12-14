using System.Globalization;
using PartyTown.Services.Memory;
using PartyTown.Services.SystemOne;
using PartyTown.World.Mind;

namespace PartyTown.World.Self;

public static class Residue
{
    public const string Nothing = "none";
    public const double Temperature = 0.8;
    public const double Floor = 0.05;
    public const int LineClip = 160;
    public static readonly TimeSpan Refractory = TimeSpan.FromMinutes(90);

    public static string Key(Guid personaId) => $"stay-{personaId:N}";

    public static ChoiceQuestion Question(string name, IReadOnlyList<string> lines)
    {
        var first = BentRules.First(name);
        var options = new Dictionary<string, string?> { [Nothing] = $"nothing in particular: for {first} it was just talk" };
        for (var i = 0; i < lines.Count; i++)
            options[(i + 1).ToString(CultureInfo.InvariantCulture)] = lines[i];
        return new ChoiceQuestion($"Which one line of this, if any, is still with {first} a while afterwards?", options);
    }

    public static string Option(string speaker, string text) => $"{speaker}: {WorldStream.Clip(text, LineClip)}";

    public static bool May(long lastAt, DateTimeOffset now, BentAxes axes = default)
    {
        if (lastAt <= 0) return true;
        var unmoved = Math.Max(0, -axes.Regard) * Math.Max(0, -axes.Feeling);
        var hold = Math.Max(BentRules.Inward(axes), BentRules.Fed(axes)) - unmoved;
        return now.ToUnixTimeMilliseconds() - lastAt >= Refractory.TotalMilliseconds * (1 - 0.2 * hold);
    }

    public static int? Pick(SystemOneAnswers answers, string key, int count, Random? random = null, BentAxes axes = default)
    {
        if (count == 0 || !answers.Choices.TryGetValue(key, out var dist) || dist.Count == 0) return null;
        answers.Damp(key, option => dist[option] < Floor ? 0 : 1);
        var pick = answers.SampleChoice(key, BentRules.ChoiceTemperature(Temperature, axes), random);
        return pick != Nothing && int.TryParse(pick, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= count ? n - 1 : null;
    }

    public static string Text(string where, string speaker, bool own, string line)
    {
        var said = WorldStream.Clip(line.Trim(), LineClip).Replace('"', '\'');
        return own
            ? $"Still with you from {where}: what you said yourself, \"{said}\""
            : $"Still with you from {where}: {BentRules.First(speaker)} saying \"{said}\"";
    }

    public static MindEntry Entry(Moment moment, MomentLine line, string where, string speaker, bool own, long ts)
        => MindEntries.Stayed(moment.ThreadId, where, Text(where, speaker, own, line.Text), ts, $"stayed:{moment.ThreadId:N}:{Appraisal.Key(line)}");
}
