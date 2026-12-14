using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.World;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class MindProbes
{
    private sealed record ReplyArm(string Name, bool Mind, double? Gravity);

    private sealed record ReplyRun(
        string Scene, string Arm, string Length, string? Raw, string? Streamed, string? Message, string? Aside, bool OnlyThought, int Words,
        List<string> Evening, List<string> MindOnly);

    [System.Text.RegularExpressions.GeneratedRegex(@"&(apos|quot|amp|lt|gt);")]
    private static partial System.Text.RegularExpressions.Regex Entity();

    private static readonly (string Key, string Text)[] ReplyScenes =
    {
        ("evening", "heyy how was your evening?"),
        ("pointed", "ok random but serious: my cousin opens her wine bar on the 18th and wants 30 small plates from you. could you take it on? she'd pay properly"),
    };

    [Probe("The Mind in a reply (ADR 0073): Noor's evening (the kiln split the Lindeboom bowls, eel from Joop, Bas at Café De Ster, a mull) as Mind entries, one line from another DM; someone DMs 'how was your evening?' and a pointed question the evening bears on. Arms: no Mind; Mind woven in; each again with the longest line drawn (with the Mind that asks for a thought first). BENCH_MIND_REPLY samples per scene per arm (default 3, so 6 an arm). Counts lines naming the evening, lines naming what only the Mind holds, <thought past the gate, asides, mean words.")]
    public static async Task Mind_Reply(Bench bench)
    {
        var e = Stage();
        var per = Count("BENCH_MIND_REPLY", 3);
        var tally = new Tally();
        var snapshot = Snapshot(e.Entries);
        var voice = e.Self.ToSelfView(DriverKind.LLM);
        var logger = bench.Logger("Mind_Reply");
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        bench.Observe("presence (both arms)", e.Presence);

        var arms = new[]
        {
            new ReplyArm("no Mind", false, null),
            new ReplyArm("Mind woven in", true, null),
            new ReplyArm("no Mind, longest line drawn", false, 1.0),
            new ReplyArm("Mind, longest line drawn", true, 1.0),
        };
        var runs = new List<ReplyRun>();
        foreach (var scene in ReplyScenes)
        {
            var history = e.Earlier.Append(Line(3, SanneId, scene.Text, e.Now.AddMinutes(-1).ToUnixTimeMilliseconds(), e.Dm)).ToList();
            var turns = MindView.Speech(snapshot, e.Dm, MindSpeech.HeldFrom(history), e.Now);
            var view = string.Join("\n", turns.Select(t => $"[{(t.Own ? "own" : "world")}] {t.Text}"));
            bench.Observe($"{scene.Key} · speech view", new { turns = view, dmLineShown = view.Contains(DmMarker, StringComparison.OrdinalIgnoreCase) });
            string? baseline = null;
            foreach (var arm in arms)
            {
                for (var i = 0; i < per; i++)
                {
                    var raw = new StringBuilder();
                    var streamed = new StringBuilder();
                    var gate = arm.Mind ? new ThoughtGate(c => { streamed.Append(c); return Task.CompletedTask; }) : null;
                    var before = LastSeq();
                    var result = await Within(bench, tally, $"{scene.Key} {arm.Name}", async c => (SpeakingResult?)await new SpeakingSession(bench.Router, e.Present, logger)
                        .GenerateResponseOnlyAsync(voice, history, async (type, data, done) =>
                        {
                            if (done)
                            {
                                if (gate is not null) await gate.EndAsync();
                                return;
                            }
                            if (type != LlmGenerationEvent.ContentChunk || string.IsNullOrEmpty(data)) return;
                            raw.Append(data);
                            if (gate is not null) await gate.ChunkAsync(data);
                        }, c, presence: e.Presence, gravity: arm.Gravity, mind: arm.Mind ? turns : null));
                    if (!arm.Mind && string.IsNullOrEmpty(baseline)) baseline = LastPrompt(before);
                    if (string.IsNullOrEmpty(baseline)) baseline = $"{e.Presence}\n{string.Join("\n", history.Select(m => m.Content))}";
                    var only = MindOnly(baseline ?? string.Empty);
                    runs.Add(new ReplyRun(scene.Key, arm.Name, result?.Length.ToString() ?? "lost", raw.ToString(), gate is null ? null : streamed.ToString(),
                        result?.Message, result?.Aside, result?.OnlyThought ?? false, UtteranceRhythm.Words(result?.Message),
                        Mentions(result?.Message), Mentions(result?.Message, only)));
                }
            }
            bench.Observe($"{scene.Key} · evening markers absent from the no-Mind prompt (Mind-only)", MindOnly(baseline ?? string.Empty));
        }

        static bool Leaked(string? text) => text is not null && (text.Contains($"{ThoughtGate.Name}>", StringComparison.OrdinalIgnoreCase) || text.Contains("thought>", StringComparison.OrdinalIgnoreCase));
        object Totals(IEnumerable<ReplyRun> set)
        {
            var list = set.ToList();
            var said = list.Where(r => r.Message is not null).ToList();
            return new
            {
                samples = list.Count,
                lines = said.Count,
                evening = said.Count(r => r.Evening.Count > 0),
                mindOnly = said.Count(r => r.MindOnly.Count > 0),
                thoughtInRaw = list.Count(r => r.Raw is not null && r.Raw.Contains(ThoughtGate.Open, StringComparison.OrdinalIgnoreCase)),
                thoughtUnderOldName = list.Count(r => r.Raw is not null && r.Raw.Contains("<thought", StringComparison.OrdinalIgnoreCase)),
                thoughtPastGate = list.Count(r => Leaked(r.Message) || Leaked(r.Streamed)),
                xmlEntityInLine = list.Count(r => r.Message is not null && Entity().IsMatch(r.Message)),
                asides = list.Count(r => r.Aside is not null),
                onlyThought = list.Count(r => r.OnlyThought),
                meanWords = said.Count == 0 ? 0 : Math.Round(said.Average(r => r.Words), 1),
                lengths = list.GroupBy(r => r.Length).ToDictionary(g => g.Key, g => g.Count()),
            };
        }

        foreach (var group in runs.GroupBy(r => (r.Scene, r.Arm)))
            bench.Observe($"{group.Key.Scene} · {group.Key.Arm}", new { totals = Totals(group), runs = group.ToList() });
        var table = arms.ToDictionary(a => a.Name, a => Totals(runs.Where(r => r.Arm == a.Name)));
        foreach (var (name, row) in table) Console.WriteLine($"{name,-28} {System.Text.Json.JsonSerializer.Serialize(row)}");
        bench.Observe("table per arm, both scenes (evening = names something from the evening; mindOnly = names something only the Mind holds; thoughtPastGate must be 0)", table);
        bench.Observe("asides drawn (what the voice thought first)", runs.Where(r => r.Aside is not null).Select(r => new { r.Scene, r.Arm, r.Aside, r.Message }).ToList());
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private sealed record Voiced(string Arm, bool Valid, bool Declined, string? Thought, string? Intent, List<string> Runs, List<string> Evening, List<string> MindOnly);

    [Probe("The Mind in the Life voicing call (ADR 0073): Noor at home after her evening has decided to post on the Partyboard. Arms: today's user message alone (with 'What you did recently'); the Mind as turns (MindView.Life, earlier voicings as their JSON). BENCH_MIND_VOICING samples an arm (default 8). Counts valid JSON with all three fields, declines, thoughts sharing a three-word run with an earlier thought in the Mind, thoughts naming the evening and naming what only the Mind holds.")]
    public static async Task Mind_Voicing(Bench bench)
    {
        var e = Stage();
        var n = Count("BENCH_MIND_VOICING", 8);
        var tally = new Tally();
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>()).For(e.Self.Id);
        var snapshot = Snapshot(e.Entries);
        var voicing = LifeChoice.Voicing(WorldLlm.Identity(e.Self), BoardWhere, e.Self.Name);
        string Asked(bool mind) => $"{LifeWorld(e, recent: !mind)}\n# What you've decided\n{BoardLabel} ({BoardWhere})";
        var view = MindView.Life(snapshot, e.Now);
        var earlier = snapshot.Entries.Where(x => x.Kind == MindKinds.Thought).Select(x => x.Text).ToList();
        var baseline = $"{voicing}\n{Asked(false)}";
        var only = MindOnly(baseline);
        var viewText = string.Join("\n", view.Select(m => $"[{m.Role}] {m.Content}"));

        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        bench.Observe("voicing system prompt (LifeChoice.Voicing)", voicing);
        bench.Observe("asked, no Mind", Asked(false));
        bench.Observe("asked, with the Mind", Asked(true));
        bench.Observe("Life view (turns before the asked message)", new { viewText, dmLineShown = viewText.Contains(DmMarker, StringComparison.OrdinalIgnoreCase) });
        bench.Observe("evening markers absent from the no-Mind prompt (Mind-only)", only);

        var runs = new List<Voiced>();
        foreach (var (arm, mind) in new[] { ("no Mind", false), ("Mind as turns", true) })
        {
            for (var i = 0; i < n; i++)
            {
                var voiced = await Within(bench, tally, arm, c => mind
                    ? llm.CompleteJsonAsync(JobComplexity.General, voicing, view, Asked(true), c, 0.8, new[] { LifeChoice.Aside, "intent" }, new[] { "decline" }, LifeChoice.Refuse)
                    : llm.CompleteJsonAsync(JobComplexity.General, voicing, Asked(false), c, 0.8, new[] { LifeChoice.Aside, "intent" }, new[] { "decline" }, LifeChoice.Refuse));
                var thought = voiced?[LifeChoice.Aside]?.ToString();
                var valid = voiced is not null && voiced[LifeChoice.Aside] is JsonValue && voiced["intent"] is JsonValue && voiced["decline"] is JsonValue d && d.TryGetValue<bool>(out _);
                runs.Add(new Voiced(arm, valid, LifeChoice.Declined(voiced), thought, voiced?["intent"]?.ToString(),
                    SharedRuns(thought, earlier), Mentions(thought), Mentions(thought, only)));
            }
        }

        var table = runs.GroupBy(r => r.Arm).ToDictionary(g => g.Key, g => (object)new
        {
            samples = g.Count(),
            valid = g.Count(r => r.Valid),
            declined = g.Count(r => r.Declined),
            sharesThreeWordRun = g.Count(r => r.Runs.Count > 0),
            evening = g.Count(r => r.Evening.Count > 0),
            mindOnly = g.Count(r => r.MindOnly.Count > 0),
            meanThoughtChars = Math.Round(g.Where(r => r.Thought is not null).Select(r => (double)r.Thought!.Length).DefaultIfEmpty(0).Average(), 0),
        });
        foreach (var group in runs.GroupBy(r => r.Arm)) bench.Observe($"runs · {group.Key}", group.ToList());
        foreach (var (name, row) in table) Console.WriteLine($"{name,-16} {System.Text.Json.JsonSerializer.Serialize(row)}");
        bench.Observe("table per arm (sharesThreeWordRun = a three-word run in common with one of the Mind's earlier thoughts; evening = names something from the evening; mindOnly = names what only the Mind holds)", table);
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private sealed record Mulled(
        int Step, string At, string? New, List<string> Offers, double Ripe, bool Fresh, double Chance, string? Raw, string? Read,
        bool Same, double? OverlapWithLast, string Outcome);

    [Probe("Mulling chains (ADR 0073/0075): Noor's evening including a line that stayed, in a real PersonaMindGrain. One new world-side entry between mulls versus nothing new. BENCH_MIND_MULLS steps (default 5). Check the first offer and <came-to-mind>, repetition, chance, and provider declines including reasoning_extraction.")]
    public static async Task Mind_Mull(Bench bench)
    {
        var e = Stage(withResidue: true);
        var steps = Count("BENCH_MIND_MULLS", 5);
        var tally = new Tally();
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>()).For(e.Self.Id);
        var brief = Mulling.Brief(WorldLlm.Identity(e.Self));
        var seeded = e.Entries.Last(x => x.Kind == MindKinds.Mull);
        var residue = e.Entries.Single(x => x.Kind == MindKinds.Stayed);
        bench.Observe("what stayed", residue);
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        bench.Observe("brief", brief);

        MindEntry? Fresh(int step, long ts) => (step % 4) switch
        {
            1 => MindEntries.World("Right here, at home: the upstairs neighbour starts hoovering, at this hour.", ts, $"new:{step}"),
            2 => MindEntries.Body("You're getting cold; the heating has gone off.", ts),
            3 => MindEntries.Deed(new WorldActivity { Ts = ts, PersonaId = NoorId, PersonaName = e.Self.Name, App = "places", Action = "do", Summary = "makes a second pot of tea" }),
            _ => MindEntries.World("Nearby, over the IJ: someone sets off leftover fireworks and the ferry horn answers.", ts, $"new:{step}"),
        };

        var table = new Dictionary<string, object>();
        foreach (var (arm, news) in new[] { ("something new between mulls", true), ("nothing new between mulls", false) })
        {
            var grain = bench.Grains.GetGrain<IPersonaMindGrain>(WorldKeys.Life(Guid.NewGuid(), e.Self.Id));
            await grain.NoteAsync(e.Entries);
            await grain.MulledAsync(seeded.Ts, false, new List<string>());
            var chain = new List<Mulled>();
            var last = seeded.Text;
            for (var step = 1; step <= steps; step++)
            {
                var now = e.Now.AddMinutes(15 + 45 * (step - 1));
                string? added = null;
                if (news && step > 1 && Fresh(step - 1, now.AddMinutes(-20).ToUnixTimeMilliseconds()) is { } entry)
                {
                    await grain.NoteAsync(new List<MindEntry> { entry });
                    added = $"{entry.Kind}: {entry.Text}";
                }
                var mind = await grain.GetAsync();
                var offers = Mulling.Offers(e.Day, mind, now);
                var ripe = Mulling.Ripeness(mind, now);
                var fresh = Mulling.Fresh(mind);
                var view = MindView.Mull(mind, now);
                var ask = Mulling.Ask(now, "at home", offers);
                if (step == 1)
                    bench.Observe($"first mull · {arm}", new
                    {
                        worldSide = view.Where(m => m.Role == MindView.User && m.Content.Contains("<came-to-mind")).ToList(),
                        offeredFirst = offers.FirstOrDefault()?.Line == residue.Text,
                        ask,
                    });
                var raw = await Within(bench, tally, $"{arm} {step}", c => llm.CompleteAsync(JobComplexity.CharacterThoughts, brief,
                    view, ask, c, Mulling.Temperature));
                var read = Mulling.Read(raw);
                var same = read is not null && Mulling.Same(read, Mulling.Earlier(mind));
                var at = now.ToUnixTimeMilliseconds();
                var offered = offers.Select(o => o.Key).ToList();
                string outcome;
                if (read is null || same)
                {
                    await grain.MulledAsync(at, true, offered);
                    outcome = raw is null ? "lost (call failed): fruitless" : read is null ? "came to nothing" : "went over the same again: dropped";
                }
                else
                {
                    await grain.NoteAsync(new List<MindEntry> { MindEntries.Mull(read, at) });
                    await grain.MulledAsync(at, !fresh, offered);
                    outcome = fresh ? "noted" : "noted, nothing new: the wait doubles";
                }
                double? overlap = read is null ? null : Math.Round(TakingStock.Overlap(read, last), 2);
                if (read is not null) last = read;
                chain.Add(new Mulled(step, MindRules.At(at, e.Now), added, offers.Select(o => o.Line).ToList(), Math.Round(ripe, 2), fresh,
                    Math.Round(Mulling.Chance(ripe, Mulling.NoView, fresh), 3), raw, read, same, overlap, outcome));
            }
            var final = await grain.GetAsync();
            var row = new
            {
                mulls = chain.Count,
                noted = chain.Count(m => m.Outcome.StartsWith("noted", StringComparison.Ordinal)),
                sentences = chain.Where(m => m.Read is not null).Select(m => m.Read!.Split(new[] { ". ", "? ", "! ", ".\n", "?\n", "!\n" }, StringSplitOptions.RemoveEmptyEntries).Length).ToList(),
                cameToNothing = chain.Count(m => m.Outcome == "came to nothing"),
                droppedAsSame = chain.Count(m => m.Same),
                lost = chain.Count(m => m.Raw is null),
                overlaps = chain.Select(m => m.OverlapWithLast).ToList(),
                meanChars = Math.Round(chain.Where(m => m.Read is not null).Select(m => (double)m.Read!.Length).DefaultIfEmpty(0).Average(), 0),
                fruitlessAtEnd = final.MullFruitless,
            };
            table[arm] = row;
            Console.WriteLine($"{arm,-30} {System.Text.Json.JsonSerializer.Serialize(row)}");
            bench.Observe($"chain · {arm}", chain);
            bench.Observe($"last mull view · {arm}", string.Join("\n", MindView.Mull(final, e.Now.AddMinutes(15 + 45 * steps)).Select(m => $"[{m.Role}] {m.Content}")));
        }
        bench.Observe("table per arm (overlaps = TakingStock.Overlap with the mull before, the first against the seeded 21:20 mull)", table);
        var failures = LlmCallRecorder.Calls.Select(c => c.Failure).OfType<string>().ToList();
        bench.Observe("calls", new
        {
            tally.Total, tally.Lost,
            providerAttempts = LlmCallRecorder.Calls.Count,
            declined = failures.Count(Declined),
            reasoningExtraction = failures.Count(ReasoningExtraction),
            failures,
        });
    }

    [Probe("Folding (ADR 0073): a 60-entry Mind spanning six hours in a real PersonaMindGrain, one line from a DM carrying a marker word among the oldest (theirs like any other since ADR 0076). Tries Minds.TidyAsync at rest; when the bench can't read the World switch it makes the same calls TidyAsync makes. Reports the gist, its length, what was kept, and whether the marker reached the fold and the gist.")]
    public static async Task Mind_Fold(Bench bench)
    {
        const string marker = "marzipan";
        var tally = new Tally();
        var self = Noor;
        var party = Guid.NewGuid();
        var dmRoom = Guid.NewGuid();
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>());
        var grain = bench.Grains.GetGrain<IPersonaMindGrain>(WorldKeys.Life(party, self.Id));
        var day = FoldDay(DateTimeOffset.UtcNow, dmRoom, marker);
        await grain.NoteAsync(day);
        var before = await grain.GetAsync();
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        bench.Observe("before", new { entries = before.Entries.Count, bound = before.Entries.Count(MindRules.Bound), markerAt = before.Entries.FindIndex(x => x.Text.Contains(marker) || (x.Heard ?? string.Empty).Contains(marker)) });

        var start = LastSeq();
        var minds = new Minds(bench.Grains, llm, bench.LoggerFactory.CreateLogger<Minds>());
        await minds.TidyAsync(party, self, atRest: true, bench.Cancellation);
        var tidied = await grain.GetAsync();
        var throughTidy = tidied.Gist is not null || tidied.Entries.Count != before.Entries.Count;
        bench.Observe("Minds.TidyAsync", throughTidy ? "folded" : "did nothing: the World switch was unreadable here (no World clock in the bench), so the probe makes the same calls");

        string? said = null;
        string? material = null;
        long? upTo = null;
        if (!throughTidy)
        {
            var mind = await grain.GetAsync();
            var now = DateTimeOffset.UtcNow;
            upTo = MindRules.FoldUpTo(mind, true, now);
            if (upTo is { } cut)
            {
                var folded = mind.Entries.Where(x => x.Ts <= cut).ToList();
                var foldable = folded.Where(MindRules.Visible).ToList();
                material = MindRules.FoldMaterial(mind.Gist, foldable, now);
                said = await Within(bench, tally, "fold", c => llm.For(self.Id).CompleteAsync(JobComplexity.CharacterThoughts,
                    MindRules.FoldBrief(WorldLlm.Identity(self)), material, c, MindRules.FoldTemperature));
                var gist = MindRules.ClipGist(said);
                if (gist is not null || mind.Entries.Count >= MindRules.FoldAlways) await grain.FoldAsync(cut, gist, mind.Epoch);
                bench.Observe("fold point", new { folded = folded.Count, foldable = foldable.Count, droppedBound = folded.Count - foldable.Count });
            }
        }

        var after = await grain.GetAsync();
        var prompts = Prompts(start);
        var now2 = DateTimeOffset.UtcNow;
        var result = new
        {
            gist = after.Gist,
            gistChars = after.Gist?.Length ?? 0,
            gistWords = UtteranceRhythm.Words(after.Gist),
            rawChars = said?.Length,
            clipped = said is not null && after.Gist is not null && said.Trim().Length > after.Gist.Length,
            entriesAfter = after.Entries.Count,
            markerInGist = after.Gist?.Contains(marker, StringComparison.OrdinalIgnoreCase) ?? false,
            markerInMaterial = material?.Contains(marker, StringComparison.OrdinalIgnoreCase) ?? false,
            markerInAnyPrompt = prompts.Contains(marker, StringComparison.OrdinalIgnoreCase),
            promptsSeen = LlmCallRecorder.Calls.Count(c => c.Seq > start),
            markerStillInMind = after.Entries.Any(x => x.Text.Contains(marker) || (x.Heard ?? string.Empty).Contains(marker)),
            oldestKept = after.Entries.FirstOrDefault() is { } first ? $"{MindRules.At(first.Ts, now2)} {first.Kind}: {first.Text}" : null,
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(result));
        bench.Observe("fold", result);
        bench.Observe("Life view after the fold (first turns)", MindView.Life(after, now2).Take(2).Select(m => $"[{m.Role}] {m.Content}").ToList());
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }
}
