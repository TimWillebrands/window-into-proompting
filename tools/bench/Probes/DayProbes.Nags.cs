using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.World;
using PartyTown.World.Places;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class DayProbes
{
    private sealed record NagSheet(string Name, string Sheet);

    private const string BeforeThreads = "2-4 lines, one per line: what's ongoing in their life across days (a project, a worry, a plan, an errand they keep putting off, something they look forward to). Life-sized and concrete, not themes. Carry over the ongoing ones you're given that fit who they are, unless today settles them; write a settled one as \"done: …\". One marked as dragging on gets done today or quietly dropped. Each is their own side of it (what they do, wait on or keep putting off), never what someone else did or decided.";

    private static string BeforeAsk => SelfMath.DayAsk
        .Replace("one plain sentence about them, with no \"I\" and no \"you\": what nags at them today (see What nags at them today)", "one plain sentence, a practical thing from their own life nagging at them today")
        .Replace(PersonaSelfGrain.ThreadsSpec, BeforeThreads);

    [GeneratedRegex(@"\b(plumber|landlord|boiler|leak\w*|drain|tap|pipe|radiator|repair\w*|fix(?:ed|ing)?|bill|invoice|receipt|form|paperwork|letter|parcel|post office|bank|tax\w*|insurance|appointment|booking|book(?:ed|ing)? (?:a|the)|deadline|contract|delivery|courier|permit|council|inspection|meter|fridge|washing machine|bike|tyre|key|keys|lock|quote|estimate|loodgieter|huisbaas|formulier|rekening)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Chore();

    [Probe("What nags (ADR 0081): the Day's preoccupation and threads for each sheet, before (always \"a practical thing\", the old threads spec) against after with what nags drawn each way (a chore, a person, a want). BENCH_NAGS Days an arm (default 2) on General; BENCH_NAG_ARMS keeps the arms whose name holds one of its comma-separated words. Sheets from BENCH_SHEETS_FILE ([{name, sheet}]), or Justin's. Each sheet starts from the same errand-heavy yesterday. Counts preoccupations and threads that read as an errand, repair or paperwork, and beats, threads or preoccupations that say what a cast member did, preoccupations written as I or you, and lines the grain would leave out for naming someone in the World that nothing they were given names (SelfMath.Stranger); what a cast member did is counted in the lines that are kept. Prints every line to read.")]
    public static async Task Day_WhatNags(Bench bench)
    {
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>());
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var per = int.TryParse(Environment.GetEnvironmentVariable("BENCH_NAGS"), out var n) && n > 0 ? n : 2;
        var path = Environment.GetEnvironmentVariable("BENCH_SHEETS_FILE");
        var sheets = string.IsNullOrWhiteSpace(path)
            ? new List<NagSheet> { new(Name, Sheet) }
            : JsonSerializer.Deserialize<List<NagSheet>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        var now = new DateTimeOffset(2026, 12, 19, 7, 30, 0, TimeSpan.FromHours(1));
        var only = Environment.GetEnvironmentVariable("BENCH_NAG_ARMS");
        var arms = new (string Arm, int? Kind)[] { ("before", null), ("after: a chore", 0), ("after: a person", 1), ("after: a want", 2) }
            .Where(a => string.IsNullOrWhiteSpace(only) || only.Split(',').Any(o => a.Arm.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))).ToArray();
        var rows = new List<object>();
        var tally = arms.ToDictionary(a => a.Arm, _ => new int[7]);
        using var gate = new SemaphoreSlim(6);

        await Task.WhenAll(sheets.SelectMany(sheet => arms.SelectMany(arm => Enumerable.Range(0, per).Select(_ => OneAsync(sheet, arm.Arm, arm.Kind)))));

        async Task OneAsync(NagSheet sheet, string arm, int? kind)
        {
            await gate.WaitAsync(bench.Cancellation);
            try
            {
                var id = Guid.NewGuid();
                var self = new CastMember { Id = id, Name = sheet.Name, DefaultDriver = DriverKind.LLM, SystemPrompt = sheet.Sheet };
                var cast = People.Where(p => !sheet.Name.StartsWith(p.Split(' ')[0], StringComparison.Ordinal))
                    .Select(p => new CastMember { Id = Guid.NewGuid(), Name = p, DefaultDriver = DriverKind.LLM }).Prepend(self).ToList();
                var before = new SelfState
                {
                    DayKey = "2026-12-18", Mood = "tired, steady", Preoccupation = "Whether the plumber comes before Monday.",
                    Beats = SelfMath.ParseBeats("21:30 reads two pages and turns the lamp off"),
                    Threads = new List<string> { "Waiting on the bank to confirm the reference numbers.", "The boiler quote still needs an answer.", "The tax letter on the hall table, due Friday." },
                    ThreadAges = new List<int> { 2, 1, 1 },
                };
                var seen = SelfMath.PlacesYouGo(new DayPlaces { OnScreen = OnScreen.ToList(), OffScreen = OffScreen.ToList() }, new[] { "the centre", "Noord", "De Pijp" });
                var places = seen + SelfMath.People(cast, id);
                var identity = WorldLlm.Identity(self);
                var known = $"{identity}\n{sheet.Sheet}{seen}";
                var system = kind is null ? $"{SelfMath.DayBrief(identity, sheet.Name)}\n{BeforeAsk}" : SelfMath.DayPrompt(identity, sheet.Name);
                var material = SelfMath.DayState(before, now, id, false, places, "", "", "", kind ?? 0);
                if (kind is null) material = material.Replace(SelfMath.WhatNags(0), string.Empty);
                var json = await llm.CompleteJsonAsync(JobComplexity.General, system, material, bench.Cancellation, 0.9,
                    new[] { "mood", "energy", "preoccupation", "beats", "openers", "threads", "whereabouts" });
                var nag = json?["preoccupation"]?.ToString()?.Trim() ?? string.Empty;
                var (open, done) = SelfMath.ParseThreads(json?["threads"]?.ToString());
                var beats = SelfMath.ParseBeats(json?["beats"]?.ToString()).Select(b => b.Text).ToList();
                var strangers = open.Append(nag).Select(l => (l, who: SelfMath.Stranger(l, cast, id, known))).Where(x => x.who is not null).ToList();
                var named = cast.Skip(1).Select(c => c.Name.Split(' ')[0]).ToList();
                var castActs = beats.Concat(open.Append(nag).Where(l => strangers.All(x => x.l != l))).Count(l => named.Any(p => Regex.IsMatch(l, $@"\b{Regex.Escape(p)}(?: [A-Z]\w+)?(?:'s)?(?: (?:has|had|have|keeps?|kept|is|was|been|just|already|still|never|not))* (?:call|messag|text|writ|wrote|sa(?:y|id)|ask|sen[dt]|c[ao]me|want|decid|repl|drop|hint|invit|told|tell|offer|message|letter|question|email|note)\w*\b")));
                lock (rows)
                {
                    var t = tally[arm];
                    t[0]++;
                    if (Chore().IsMatch(nag)) t[1]++;
                    t[2] += open.Count;
                    t[3] += open.Count(l => Chore().IsMatch(l));
                    t[4] += castActs;
                    if (Regex.IsMatch(nag, @"\b(?:I|I'm|I've|my|you|you're|you've|your)\b", RegexOptions.IgnoreCase)) t[5]++;
                    t[6] += strangers.Count;
                    foreach (var (l, who) in strangers) Console.WriteLine($"left out ({sheet.Name}, {arm}, {who}): {l}");
                    rows.Add(new { sheet = sheet.Name, arm, preoccupation = nag, threads = open, done, beats, leftOut = strangers.Select(x => x.l).ToList() });
                    Console.WriteLine($"| {sheet.Name} | {arm} | {nag} | {string.Join(" / ", open)} |");
                }
            }
            finally
            {
                gate.Release();
            }
        }

        bench.Observe("days", rows);
        bench.Observe("tally", arms.Select(a => new
        {
            arm = a.Arm, days = tally[a.Arm][0], choreOnTheirMind = tally[a.Arm][1], threads = tally[a.Arm][2], choreThreads = tally[a.Arm][3],
            linesSayingWhatACastMemberDid = tally[a.Arm][4], onTheirMindSaidAsIOrYou = tally[a.Arm][5], linesLeftOutForNamingAStranger = tally[a.Arm][6],
        }).ToList());
    }
}
