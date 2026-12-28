using System.Globalization;
using System.Text.Json;
using PartyTown.Services.SystemOne;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class DepthProbes
{
    private sealed record Pair(string Key, string Name, string Toward, bool Lasting, string Aside, string Line);

    private sealed record PairFile(List<Pair> Pairs, Dictionary<string, string> Questions);

    private static async Task PairsAsync(Bench bench, ISystemOneJudge judge, Tally tally, string file)
    {
        var read = JsonSerializer.Deserialize<PairFile>(await File.ReadAllTextAsync(file, bench.Cancellation), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("No pairs to weigh.");
        var labels = read.Questions.Keys.ToList();
        var nouls = labels.ToDictionary(l => l, _ => new List<(Pair Pair, double Noul)>());
        foreach (var p in read.Pairs)
        {
            var questions = labels.Select((l, i) => (Key: $"q{i}", Text: read.Questions[l].Replace("{name}", KnotRules.First(p.Name)).Replace("{toward}", KnotRules.First(p.Toward))))
                .ToDictionary(q => q.Key, SystemOneQuestion (q) => new NoulQuestion(q.Text));
            questions["built"] = Carrying.KeptQuestion(p.Name, p.Toward);
            var answers = await Within(bench, tally, p.Key, async c => (SystemOneAnswers?)await judge.AskAsync(
                Carrying.State(p.Name, p.Line, p.Aside, null, p.Toward), questions, c));
            if (answers is null) continue;
            for (var i = 0; i < labels.Count; i++) nouls[labels[i]].Add((p, answers.Noul($"q{i}", double.NaN)));
            Console.WriteLine($"{p.Key,-18} {(p.Lasting ? "holds" : "-"),-6} {string.Join("  ", labels.Select((l, i) => $"{l.Split(' ')[0]}={answers.Noul($"q{i}", double.NaN).ToString("F2", CultureInfo.InvariantCulture)}"))}  built={answers.Noul("built", double.NaN).ToString("F2", CultureInfo.InvariantCulture)}");
        }
        foreach (var (label, rows) in nouls)
        {
            var best = Enumerable.Range(1, 19).Select(t => t * 0.05).Select(t => (At: t, Hit: rows.Count(r => r.Pair.Lasting && r.Noul >= t), False: rows.Count(r => !r.Pair.Lasting && r.Noul >= t)))
                .MaxBy(t => t.Hit / (double)Math.Max(1, rows.Count(r => r.Pair.Lasting)) - t.False / (double)Math.Max(1, rows.Count(r => !r.Pair.Lasting)));
            var holds = rows.Where(r => r.Pair.Lasting).Select(r => r.Noul).DefaultIfEmpty(double.NaN).Average();
            var passes = rows.Where(r => !r.Pair.Lasting).Select(r => r.Noul).DefaultIfEmpty(double.NaN).Average();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{label,-20} holds {holds:F2} passes {passes:F2}  best at {best.At:F2}: {best.Hit}/{rows.Count(r => r.Pair.Lasting)} kept, {best.False}/{rows.Count(r => !r.Pair.Lasting)} false"));
        }
        bench.Observe("pairs", nouls.ToDictionary(kv => kv.Key, kv => kv.Value.Select(v => new { v.Pair.Key, v.Pair.Lasting, noul = Math.Round(v.Noul, 3) }).ToList()));
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }
}
