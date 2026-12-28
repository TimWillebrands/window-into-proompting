using System.Text.Json;
using PartyTown.Grains.Generation;
using PartyTown.Services.ResponsePipeline;
using PartyTown.World;
using PartyTown.World.Mind;

namespace PartyTown.Bench.Probes;

public static partial class MindProbes
{
    private sealed record ReplayCase(string Trace, string Variant, List<LlmChatMessage> Messages);

    private sealed record ReplayRun(string Trace, string Variant, bool Failed, bool Declined, string Outcome);

    private static bool Declined(string message) => message.Contains("Claude declined", StringComparison.OrdinalIgnoreCase);

    private static bool ReasoningExtraction(string message) => message.Contains("reasoning_extraction", StringComparison.OrdinalIgnoreCase);

    private static List<ReplayCase> EveningReplay()
    {
        var e = Stage(withResidue: true);
        var name = e.Self.Name;
        var system = $"{WorldLlm.Identity(e.Self)}\n{e.Presence}\n{LivedSelf.ChatStyle}";
        var cases = new List<ReplayCase>();
        foreach (var stayed in new[] { false, true })
        {
            var mind = Snapshot(e.Entries.Where(x => stayed || x.Kind != MindKinds.Stayed));
            var turns = MindView.Speech(mind, e.Dm, heldFrom: null, e.Now);
            foreach (var (scene, text) in ReplyScenes)
            {
                var full = scene == "pointed";
                var messages = new List<LlmChatMessage> { new() { Role = "system", Content = system } };
                var line = new LlmChatMessage { Role = MindView.User, Content = $"Sanne: {text}" };
                messages.AddRange(MindView.Weave(turns, new (long?, LlmChatMessage)[] { (e.Now.ToUnixTimeMilliseconds(), line) }));
                messages.Add(new LlmChatMessage
                {
                    Role = "system",
                    Content = string.Join("\n", MindSpeech.InTheirHead(name),
                        UtteranceRhythm.Cue(full ? UtteranceRhythm.Length.Full : UtteranceRhythm.Length.Short),
                        SpeakingSession.OnlyTheLine(name, inPerson: false),
                        full ? MindSpeech.MayThinkFirst(name, inPerson: false, Angle.Picture) : MindSpeech.LineOnly),
                });
                cases.Add(new ReplayCase(scene, stayed ? "with residue" : "without residue", messages));
            }
        }
        return cases;
    }

    [Probe("Voice replay (ADR 0073/0075): Noor's evening in the Speech view, with and without the line that stayed, for a short and a full reply. Or set BENCH_MIND_REPLAY_FILE to replay a JSON list of {trace, variant, messages: [{role, content}]}. Each sent BENCH_MIND_REPLAY times (default 2) on CharacterVoice. Counts declines, reasoning_extraction and other failures separately.")]
    public static async Task Mind_Replay(Bench bench)
    {
        var path = Environment.GetEnvironmentVariable("BENCH_MIND_REPLAY_FILE");
        var times = Count("BENCH_MIND_REPLAY", 2);
        var cases = string.IsNullOrWhiteSpace(path)
            ? EveningReplay()
            : JsonSerializer.Deserialize<List<ReplayCase>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (cases is not { Count: > 0 }) throw new InvalidDataException("No voice prompts to replay.");
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        bench.Observe("replay inputs", cases.Select(c => new
        {
            c.Trace, c.Variant,
            cameToMind = c.Messages.Where(m => m.Role == MindView.User && m.Content.Contains("<came-to-mind")).ToList(),
        }).ToList());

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
                    Messages = c.Messages,
                    JobComplexity = JobComplexity.CharacterVoice,
                };
                var text = await endpoint.CompleteOneShotAsync(job, bench.Cancellation);
                return new ReplayRun(c.Trace, c.Variant, false, false, text.Length <= 700 ? text : text[..700] + "…");
            }
            catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
            {
                return new ReplayRun(c.Trace, c.Variant, true, ex is LlmRefusalException || Declined(ex.Message), ex.Message);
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
                reasoningExtraction = g.Count(r => r.Declined && ReasoningExtraction(r.Outcome)),
                failedOtherwise = g.Count(r => r.Failed && !r.Declined),
                categories = g.Where(r => r.Declined).GroupBy(r => r.Outcome).Select(o => $"{o.Count()}× {o.Key}").ToList(),
                declinedTraces = g.Where(r => r.Declined).GroupBy(r => r.Trace).Select(t => $"{t.Key}×{t.Count()}").ToList(),
            })
            .ToList());
        bench.Observe("runs", runs.OrderBy(r => r.Variant).ThenBy(r => r.Trace).ToList());
    }
}
