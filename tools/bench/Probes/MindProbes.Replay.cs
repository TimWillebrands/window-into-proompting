using System.Text.Json;
using PartyTown.Grains.Generation;

namespace PartyTown.Bench.Probes;

public static partial class MindProbes
{
    private sealed record ReplayTurn(string Role, string Content);

    private sealed record ReplayCase(string Trace, string Variant, List<ReplayTurn> Messages);

    private sealed record ReplayRun(string Trace, string Variant, bool Declined, string Outcome);

    [Probe("Recorded voice prompts sent again (ADR 0073): BENCH_MIND_REPLAY_FILE is a JSON list of {trace, variant, messages: [{role, content}]}, each sent BENCH_MIND_REPLAY times (default 2) on the CharacterVoice tier. Counts per variant how many Claude declines, and with what category.")]
    public static async Task Mind_Replay(Bench bench)
    {
        var path = Environment.GetEnvironmentVariable("BENCH_MIND_REPLAY_FILE")
            ?? throw new InvalidOperationException("BENCH_MIND_REPLAY_FILE is not set.");
        var times = int.TryParse(Environment.GetEnvironmentVariable("BENCH_MIND_REPLAY"), out var n) && n > 0 ? n : 2;
        var cases = JsonSerializer.Deserialize<List<ReplayCase>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? new List<ReplayCase>();

        var endpoint = await bench.Router.RouteAsync(JobComplexity.CharacterVoice, null, bench.Cancellation);
        using var gate = new SemaphoreSlim(4);
        var runs = await Task.WhenAll(cases.SelectMany(c => Enumerable.Range(0, times).Select(_ => SendAsync(c))));

        async Task<ReplayRun> SendAsync(ReplayCase c)
        {
            await gate.WaitAsync(bench.Cancellation);
            try
            {
                var job = new LlmGenerationJob
                {
                    Messages = c.Messages.Select(m => new LlmChatMessage { Role = m.Role, Content = m.Content }).ToList(),
                    JobComplexity = JobComplexity.CharacterVoice,
                };
                var text = await endpoint.CompleteOneShotAsync(job, bench.Cancellation);
                return new ReplayRun(c.Trace, c.Variant, false, text.Length <= 160 ? text : text[..160] + "…");
            }
            catch (Exception ex)
            {
                return new ReplayRun(c.Trace, c.Variant, ex.Message.Contains("declined", StringComparison.OrdinalIgnoreCase), ex.Message);
            }
            finally
            {
                gate.Release();
            }
        }

        bench.Observe("by variant", runs
            .GroupBy(r => r.Variant)
            .Select(g => new
            {
                variant = g.Key,
                sent = g.Count(),
                declined = g.Count(r => r.Declined),
                failedOtherwise = g.Count(r => !r.Declined && r.Outcome.StartsWith("Claude", StringComparison.Ordinal)),
                categories = g.Where(r => r.Declined).GroupBy(r => r.Outcome).Select(o => $"{o.Count()}× {o.Key}").ToList(),
                declinedTraces = g.Where(r => r.Declined).GroupBy(r => r.Trace).Select(t => $"{t.Key[..8]}×{t.Count()}").ToList(),
            })
            .ToList());
        bench.Observe("runs", runs.OrderBy(r => r.Variant).ThenBy(r => r.Trace).ToList());
    }
}
