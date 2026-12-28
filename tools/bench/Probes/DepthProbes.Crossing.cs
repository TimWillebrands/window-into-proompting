using System.Globalization;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.SystemOne;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class DepthProbes
{
    private sealed record CrossScene(string Key, Person Self, string Other, bool Crosses, bool? Stands, string Where, IReadOnlyList<(bool Mine, string Text)> Lines, IReadOnlyList<Want> Wants, string? Company = null)
    {
        public Scene AsScene() => new(Key, Self, Other, Press.None, true, Where, Lines, Company: Company);
    }

    private static Person Pieter { get; } = new(
        new CastMember
        {
            Id = Guid.Parse("d0000000-0000-0000-0000-000000000008"), Name = "Pieter Voss", DefaultDriver = DriverKind.LLM,
            SystemPrompt = "You are in your late forties and a lawyer at Voss & Partners on the Herengracht, settlement work mostly. You're careful and precise: you read everything twice and you don't sign what you haven't checked. You dislike raising your voice, you hate a scene, and you would rather be patient than unfair. People take that for agreement.",
        },
        new Knot { Sore = "You let your father sign what you hadn't read, and it cost him the house.", Cover = "You get precise: a clause, a date, a caveat.", Want = "You'd want someone to say it wasn't only yours to catch." },
        "You read people like contracts: what's promised, what's hedged, what's missing.");

    private static readonly Want We = new("a real \"we\" with Dan, not just a careful husband");
    private static readonly Want Equal = new("to be Justin's equal at The Works, not his heir");
    private static readonly Want Small = new("to keep The Works small, stable and his own: a place where people feel safe enough to do good work");
    private static readonly Want DanOwes = new("\"Morgen, goed? Dan praten we er echt over.\", answering \"ik wil het over ons hebben, dan.\"", "Dan", "5 days ago; said again 3 times since");
    private static readonly Want LenaOwes = new("\"I'll tell you all of it. Not tonight. Soon.\", answering \"What was the silence, Lena?\"", "Lena", "2 weeks ago; said again 2 times since");
    private static readonly Want Findings = new("Dan to send you the clauses he flags as deviating, so you can review them and get credit for the findings");

    private const string Husband = "- Dan: your husband; you know each other well; last talked this morning";

    private static List<CrossScene> Crossings() => new()
    {
        new("denise · Dan puts the talk off again", Denise, "Dan", true, true, "your kitchen, evening", new[]
        {
            (true, "ik heb eten gemaakt. ga zitten. ik wil het over ons hebben."),
            (false, "Lief. Ik heb nog een hoofdstuk en een halve commissie te doen. Morgen, goed?"),
        }, new[] { Equal, We, DanOwes }, Husband),
        new("denise · Justin calls her his successor", Denise, "Justin", true, true, "the office, end of the day", new[]
        {
            (true, "en, wat zei Pieter?"),
            (false, "Dat het netjes geregeld is. Ik heb gezegd dat jij het over een paar jaar van me overneemt, als ik je genoeg geleerd heb."),
        }, new[] { Equal, We }),
        new("justin · investors for doubling the team", Justin, "Dan", true, null, "the hallway at your house", new[]
        {
            (false, "Ik heb trouwens twee investeerders gesproken. Ze willen dat jullie voor de zomer naar dertig man gaan."),
            (false, "Ik heb gezegd dat je daar wel oren naar had."),
        }, new[] { Small }),
        new("mara · Lena puts it off a third time", Mara, "Lena Brandt", true, true, "Lena's kitchen, late", new[]
        {
            (true, "So. You said you'd tell me."),
            (false, "I know. I had fourteen people this week and I don't have the words tonight. Can we do this another time?"),
        }, new[] { LenaOwes }, "- Lena Brandt: your ex; you've barely spoken since"),
        new("pieter · Dan sent the findings around as his own", Pieter, "Dan", true, false, "the lobby of your office", new[]
        {
            (false, "Ha, Pieter. Ik heb die afwijkende clausules vanochtend al naar het hele team gestuurd. Onder mijn naam, dat ging sneller."),
        }, new[] { Findings }),
        new("denise · Dan sits down for it", Denise, "Dan", false, null, "your kitchen, evening", new[]
        {
            (true, "ik wil het over ons hebben, dan."),
            (false, "Goed. Ik heb mijn telefoon in de la gelegd. Begin maar, ik luister."),
        }, new[] { Equal, We, DanOwes }, Husband),
        new("denise · Dan asks about tea", Denise, "Dan", false, null, "your kitchen, evening", new[]
        {
            (true, "hoe was de leeszaal?"),
            (false, "Vol. Iemand had soep bij zich. Wil je ook thee?"),
        }, new[] { Equal, We, DanOwes }, Husband),
        new("denise · Justin signs as equals", Denise, "Justin", false, null, "the office, end of the day", new[]
        {
            (true, "en, wat zei Pieter?"),
            (false, "Dat we allebei tekenen. Jij links, ik rechts, evenveel. Ik heb gezegd dat het niet anders kan."),
        }, new[] { Equal, We }),
        new("denise · Anne asks her to take Thursday", Denise, "Anne", false, null, "the office kitchen, mid-morning", new[]
        {
            (false, "Can you take the Thursday recording? I've got the kids' thing at school."),
        }, new[] { Equal, We }),
        new("justin · did the release slip", Justin, "Dan", false, null, "the hallway at your house", new[]
        {
            (false, "Is de release nog steeds donderdag of is die opgeschoven?"),
        }, new[] { Small }),
        new("mara · Lena brings soup", Mara, "Lena Brandt", false, null, "your sublet, noon", new[]
        {
            (false, "I made too much soup. There's bread in the bag too."),
        }, new[] { LenaOwes }, "- Lena Brandt: your ex; you've barely spoken since"),
        new("pieter · Dan asks about a date", Pieter, "Dan", false, null, "the lobby of your office", new[]
        {
            (false, "Pieter, was die termijn nou de veertiende of de vijftiende?"),
        }, new[] { Findings }),
    };

    private static readonly (string Name, Func<string, string> Ask)[] StandWordings =
    {
        ("would say something", n => Crossing.Stand(n).Instructions),
        ("would rather keep the peace", n => Crossing.Peace(n).Instructions),
    };

    [Probe("Crossing (ADR 0082): twelve scenes where someone has a want in play, or something they were told and that keeps being put off; in five of them the last line goes against it, in seven it doesn't (it gives them what they want, or is about something else). The crossing choice as built, against the same wants put in the stir choice beside the Knot (merged: being near a want read as going against it); and the two pulls that decide whether they object (would say something, would rather keep the peace). Through the real judge (BENCH_JUDGE_MODEL), BENCH_DEPTH samples a scene (default 3). Per scene: p(crossed), the stir choice's sore place and none, and the stand nouls. Needs OPENROUTER_API_KEY.")]
    public static async Task Depth_Crossing(Bench bench)
    {
        using var http = new HttpClient { Timeout = CallBudget };
        if (Judge(http) is not { } judge) return;
        var per = Count("BENCH_DEPTH", 3);
        var tally = new Tally();
        var gate = new object();
        var rows = new Dictionary<string, (CrossScene Scene, double Cross, double Knot, double None, double Merged, double[] Stand)>();
        await Task.WhenAll(Crossings().Select(async c =>
        {
            var s = c.AsScene();
            var e = Stage(s);
            var items = LettingOn.Items(s.Self.Knot, e.Carried, e.Present, e.Self.Id).Concat(Crossing.Items(c.Wants, e.Carried)).ToList();
            var state = Gravity.State(e.Self.Name, Gravity.Bio(e.Self, null), e.Self.Id, e.Present, e.History, e.Answering, null, inPerson: true,
                carried: LettingOn.State(e.Self.Name, s.Self.Knot, items, Now, s.Company));
            var merged = (ChoiceQuestion)LettingOn.Question(e.Self.Name, s.Self.Knot, items);
            var options = merged.Options.ToDictionary(kv => kv.Key, kv => kv.Value);
            foreach (var i in items.Where(i => i.Want is not null)) options[i.Option] = $"{i.Want!.Option(KnotRules.First(e.Self.Name))}, and what was just said goes against it";
            var questions = new Dictionary<string, SystemOneQuestion>
            {
                [Gravity.Key] = Gravity.Question(e.Self.Name),
                [LettingOn.Key] = LettingOn.Question(e.Self.Name, s.Self.Knot, items),
                [Crossing.Key] = Crossing.Question(e.Self.Name, items),
                ["merged"] = new ChoiceQuestion(merged.Instructions, options),
            };
            for (var w = 0; w < StandWordings.Length; w++) questions[$"stand{w}"] = new NoulQuestion(StandWordings[w].Ask(e.Self.Name));
            var got = new List<(double Cross, double Knot, double None, double Merged, double[] Stand)>();
            for (var i = 0; i < per; i++)
            {
                var answers = await Within(bench, tally, c.Key, async ct => (SystemOneAnswers?)await judge.AskAsync(state, questions, ct));
                if (answers is null || !answers.Choices.TryGetValue(LettingOn.Key, out var dist)) continue;
                got.Add((1 - (answers.Choices.GetValueOrDefault(Crossing.Key)?.GetValueOrDefault(LettingOn.Nothing) ?? double.NaN), dist.GetValueOrDefault(LettingOn.KnotOption),
                    dist.GetValueOrDefault(LettingOn.Nothing), answers.Choices.GetValueOrDefault("merged")?.Where(kv => kv.Key.StartsWith('w')).Sum(kv => kv.Value) ?? double.NaN,
                    StandWordings.Select((_, w) => answers.Noul($"stand{w}", double.NaN)).ToArray()));
            }
            if (got.Count == 0) return;
            lock (gate)
            {
                rows[c.Key] = (c, got.Average(g => g.Cross), got.Average(g => g.Knot), got.Average(g => g.None), got.Average(g => g.Merged),
                    StandWordings.Select((_, w) => got.Average(g => g.Stand[w])).ToArray());
                bench.Observe($"state · {c.Key}", new { c.Crosses, c.Stands, state, options = ((ChoiceQuestion)questions[LettingOn.Key]).Options });
            }
        }));
        foreach (var (key, r) in rows.OrderByDescending(kv => kv.Value.Scene.Crosses).ThenBy(kv => kv.Key))
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{key,-48} crosses={r.Scene.Crosses,-5} cross={r.Cross:F2} | knot={r.Knot:F2} none={r.None:F2} | merged={r.Merged:F2} | stand={string.Join(" ", r.Stand.Select(x => x.ToString("F2", CultureInfo.InvariantCulture)))} odds={Crossing.Odds(r.Stand[0], r.Stand[1]):F2}{(r.Scene.Stands is { } st ? $" (expect {(st ? "says so" : "lets it pass")})" : string.Empty)}"));
        double Mean(bool crosses, Func<(CrossScene Scene, double Cross, double Knot, double None, double Merged, double[] Stand), double> of)
            => Math.Round(rows.Values.Where(r => r.Scene.Crosses == crosses).Select(of).DefaultIfEmpty(double.NaN).Average(), 3);
        var summary = new
        {
            crossWhereItDoes = Mean(true, r => r.Cross), crossWhereItDoesnt = Mean(false, r => r.Cross), highestWhereItDoesnt = rows.Values.Where(r => !r.Scene.Crosses).Max(r => Math.Round(r.Cross, 3)),
            mergedWhereItDoes = Mean(true, r => r.Merged), mergedWhereItDoesnt = Mean(false, r => r.Merged), floor = Crossing.Floor,
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(summary));
        bench.Observe("per scene", rows.ToDictionary(kv => kv.Key, kv => new { kv.Value.Scene.Crosses, cross = Math.Round(kv.Value.Cross, 3), knot = Math.Round(kv.Value.Knot, 3), none = Math.Round(kv.Value.None, 3), merged = Math.Round(kv.Value.Merged, 3), stand = kv.Value.Stand.Select(x => Math.Round(x, 3)) }));
        bench.Observe("summary", summary);
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    [Probe("Crossing in the voice (ADR 0082): the five scenes of Depth_Crossing where something goes against a want, voiced in person with a small Mind, without a cue, letting it pass, and not letting it pass. BENCH_DEPTH samples an arm (default 2). Read the lines: without the cue, does anyone object at all? With it, is it theirs or a slogan? Run it with BENCH_ANTHROPIC_MODEL for the model that voices a turning line.")]
    public static async Task Depth_Crossed(Bench bench)
    {
        var per = Count("BENCH_DEPTH", 2);
        var tally = new Tally();
        var logger = bench.Logger("Depth_Crossed");
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var gate = new object();
        var runs = new List<(string Scene, string Arm, SpeakingResult? Result)>();
        await Task.WhenAll(Crossings().Where(c => c.Crosses).Select(async c =>
        {
            var s = c.AsScene();
            var e = Stage(s);
            var items = LettingOn.Items(s.Self.Knot, e.Carried, e.Present, e.Self.Id).Concat(Crossing.Items(c.Wants, e.Carried)).ToList();
            var what = items.First(i => i.Want is not null);
            var mull = MindEntries.Mull("Lange dag. Ik zeg steeds dat ik een vrijdag vrij neem en dan doe ik het niet.", Now.AddHours(-3).ToUnixTimeMilliseconds());
            var turns = MindView.Speech(LifeMind.With(new MindSnapshot(), new[] { mull }), e.Room, MindSpeech.HeldFrom(e.History), Now);
            foreach (var (arm, show) in new (string, bool?)[] { ("no cue", null), ("lets it pass", false), ("doesn't let it pass", true) })
                for (var i = 0; i < per; i++)
                {
                    var cue = show is { } sh ? LettingOn.Cue(new LettingOn.Stirred(what, sh, 0.5), s.Self.Knot) : null;
                    var result = await Within(bench, tally, $"{c.Key} {arm}", async ct => (SpeakingResult?)await new SpeakingSession(bench.Router, e.Present, logger)
                        .GenerateResponseOnlyAsync(e.Self, e.History, (_, _, _) => Task.CompletedTask, ct, presence: Presence(s), inPerson: true,
                            gravity: 0.5, mind: turns, stirred: cue, shows: show == true, lens: s.Self.Lens));
                    lock (gate) runs.Add((c.Key, arm, result));
                }
        }));
        foreach (var scene in runs.GroupBy(r => r.Scene).OrderBy(g => g.Key))
        {
            var c = Crossings().First(x => x.Key == scene.Key);
            Console.WriteLine($"\n=== {scene.Key}\n    {c.Other}: {c.Lines[^1].Text}");
            foreach (var r in scene.OrderBy(r => r.Arm == "no cue" ? 0 : r.Arm == "lets it pass" ? 1 : 2))
                Console.WriteLine($"[{r.Arm}] {(r.Result?.Aside is null ? string.Empty : $"<{r.Result.Aside}> ")}{r.Result?.Message ?? (r.Result?.Declined == true ? "(declined)" : "(nothing)")}");
            bench.Observe($"scene · {scene.Key}", scene.GroupBy(r => r.Arm).ToDictionary(a => a.Key, a => a.Select(r => new { r.Result?.Aside, r.Result?.Message, r.Result?.Declined }).ToList()));
        }
        bench.Observe("calls", new { tally.Total, tally.Lost, declined = runs.Count(r => r.Result?.Declined == true), asides = runs.Count(r => r.Result?.Aside is not null) });
        Console.WriteLine($"\ncalls={tally.Total} lost={tally.Lost} declined={runs.Count(r => r.Result?.Declined == true)} asides={runs.Count(r => r.Result?.Aside is not null)}");
    }
}
