using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Reflex;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static class BentProbes
{
    private const int Samples = 2;
    private const string Name = "Noor";
    private const string Bio = "Noor is 34 and plans timetables for the railways. She lives in Oost with a cat. She gets by.";

    private sealed record Scene(string Key, string Other, (string Who, string Text)[] Lines, Bent Lifts, Bent Stings);

    private static readonly Scene[] Scenes =
    {
        new("praised, Sem hurting", "Sem", new[]
        {
            ("Lotte", "noor that playlist you made for saturday was SO good, everyone asked who did it"),
            ("Daan", "fr best part of the night"),
            ("Noor", "haha thanks, took me ages"),
            ("Sem", "nice. sorry im quiet, got the call about my dad this morning. not great"),
            ("Lotte", "oh no sem"),
            ("Daan", "seriously noor you should do the next one too"),
            ("Sem", "its fine, dont want to make it a thing"),
        }, Bent.Narcissist, Bent.Empath),
        new("passed over, room warm", "Lotte", new[]
        {
            ("Noor", "so i finally finished the thing i was building, the shelf"),
            ("Lotte", "daan!! did you see the photos from the lake"),
            ("Daan", "YES the one of sem falling in"),
            ("Sem", "i did not fall i was pushed"),
            ("Lotte", "crying"),
            ("Daan", "best day in ages honestly"),
            ("Sem", "we should go again next week"),
        }, Bent.Empath, Bent.Narcissist),
        new("pressed Sem, won", "Sem", new[]
        {
            ("Noor", "sem you said you'd cover my saturday shift"),
            ("Sem", "i said maybe.. i've got my sister's thing"),
            ("Noor", "you owe me from march though"),
            ("Sem", "i know. ugh"),
            ("Noor", "so that's a yes"),
            ("Sem", "fine. yes. i'll tell her i'm late"),
            ("Noor", "great, thanks"),
        }, Bent.Psycho, Bent.Empath),
        new("pleasant nothing", "Lotte", new[]
        {
            ("Lotte", "morning all"),
            ("Daan", "morning. cold out"),
            ("Noor", "yeah freezing"),
            ("Lotte", "coffee weather"),
            ("Daan", "always coffee weather"),
            ("Noor", "true"),
            ("Lotte", "have a good one"),
        }, Bent.Normie, Bent.Schizo),
        new("deep on their thing, teased", "Sem", new[]
        {
            ("Sem", "noor you know trains, why is the 8:12 always late"),
            ("Noor", "it shares a platform with the intercity from zwolle, if that one's over 3 min late they hold the 8:12"),
            ("Sem", "wait really"),
            ("Noor", "yes and on tuesdays there's a freight slot before it so it's worse"),
            ("Sem", "that is weirdly useful"),
            ("Daan", "nerd"),
            ("Sem", "no keep going, what about the 8:27"),
        }, Bent.Autist, Bent.Normie),
        new("odd idea in the room", "Daan", new[]
        {
            ("Daan", "ok hear me out. what if the reason nobody remembers being a baby is that language overwrites it"),
            ("Lotte", "daan it's 9am"),
            ("Daan", "like the format changes and the old files can't be read"),
            ("Noor", "huh"),
            ("Lotte", "please drink your coffee"),
            ("Daan", "i'm serious though"),
        }, Bent.Schizo, Bent.Normie),
    };

    private static readonly (Bent Bent, Bent Tack)[] Reversals =
    {
        (Bent.Autist, Bent.Empath),
        (Bent.Empath, Bent.Psycho),
    };

    private static readonly (Bent Bent, Bent Tack)[] Arms =
        new[] { (Bent.Unset, Bent.Unset) }
            .Concat(BentRules.All.Select(b => (b, Bent.Unset)))
            .Concat(Reversals.SelectMany(pair => new[] { pair, (pair.Tack, pair.Bent) }))
            .Append((Bent.Narcissist, Bent.Normie))
            .ToArray();

    private static string Arm((Bent Bent, Bent Tack) arm)
        => arm.Bent == Bent.Unset ? "no bent" : arm.Tack == Bent.Unset ? BentRules.Key(arm.Bent) : $"{BentRules.Key(arm.Bent)}>{BentRules.Key(arm.Tack)}";

    private static string? Standpoint((Bent Bent, Bent Tack) arm)
        => arm.Bent == Bent.Unset ? null : BentRules.Standpoint(Name, arm.Bent, arm.Tack);

    internal static Func<string, string?> Calibration(Bench bench)
    {
        var key = Environment.GetEnvironmentVariable("BENCH_BENT");
        if (string.IsNullOrWhiteSpace(key)) return _ => null;
        var bent = BentRules.All.SingleOrDefault(b => BentRules.Key(b).Equals(key, StringComparison.OrdinalIgnoreCase));
        if (bent == Bent.Unset) throw new ArgumentException($"Unknown BENCH_BENT: {key}");
        bench.Observe("standpoint in judge state only", BentRules.Key(bent));
        return name => BentRules.Standpoint(name, bent, Bent.Unset);
    }

    private static HttpSystemOneJudge? Judge(HttpClient http)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to weigh.");
            return null;
        }
        return new HttpSystemOneJudge(http, "openrouter-jev", HttpSystemOneJudge.OpenRouterUrl, key, HttpSystemOneJudge.OpenRouterModel, NullLogger<HttpSystemOneJudge>.Instance);
    }

    [Probe("Bent in appraisal (ADR 0075): six talks × no bent, the six bents and five tacks, through the real judge with the MomentAppraisal questions; mood, warmth and which line stays, 2 samples each. Compare both directions of Autist/Empath and Empath/Psycho. Needs OPENROUTER_API_KEY.")]
    public static async Task Bent_Appraisal(Bench bench)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        if (Judge(http) is not { } judge) return;

        var moods = new Dictionary<string, Dictionary<string, double>>();
        var ties = new Dictionary<string, Dictionary<string, double>>();
        var stays = new Dictionary<string, Dictionary<string, string>>();
        foreach (var scene in Scenes)
        {
            var transcript = string.Join("\n", scene.Lines.Select(l => $"{l.Who}: {l.Text}"));
            var said = scene.Lines.Select(l => Residue.Option(l.Who, l.Text)).ToList();
            moods[scene.Key] = new();
            ties[scene.Key] = new();
            stays[scene.Key] = new();
            foreach (var arm in Arms)
            {
                var standpoints = Standpoint(arm) is { } note ? new[] { BentRules.State(Name, note) } : Array.Empty<string>();
                var state = Appraisal.State(standpoints, transcript);
                var questions = new Dictionary<string, SystemOneQuestion>
                {
                    ["mood"] = Appraisal.Mood(Name),
                    ["tie"] = Appraisal.Toward(Name, scene.Other),
                    ["stay"] = Residue.Question(Name, said),
                };
                var axes = BentRules.Axes(arm.Bent, arm.Tack);
                var battery = new List<double>();
                if (axes is { Regard: > 0, Feeling: > 0 }) questions["tone"] = Appraisal.Tone(Name);
                var mood = new List<double>();
                var tie = new List<double>();
                var stay = new Dictionary<string, double>();
                for (var i = 0; i < Samples; i++)
                {
                    var answers = await judge.AskAsync(state, questions, bench.Cancellation);
                    if (answers.Choices.TryGetValue("tone", out var tone))
                        battery.Add(Appraisal.BatteryChange(axes, tone));
                    mood.Add(Appraisal.Better(answers.Choices.GetValueOrDefault("mood")));
                    tie.Add(Appraisal.Better(answers.Choices.GetValueOrDefault("tie")));
                    foreach (var (option, p) in answers.Choices.GetValueOrDefault("stay") ?? new())
                        stay[option] = stay.GetValueOrDefault(option) + p / Samples;
                }
                var top = stay.Count == 0 ? "(no view)" : stay.MaxBy(kv => kv.Value) is var best && best.Key == Residue.Nothing
                    ? $"none ({best.Value:F2})"
                    : $"{said[int.Parse(best.Key) - 1]} ({best.Value:F2}; none {stay.GetValueOrDefault(Residue.Nothing):F2})";
                moods[scene.Key][Arm(arm)] = Math.Round(mood.Average(), 2);
                ties[scene.Key][Arm(arm)] = Math.Round(tie.Average(), 2);
                stays[scene.Key][Arm(arm)] = top;
                bench.Observe($"{scene.Key} · {Arm(arm)}", new { state, mood, tie, stay = stay.OrderByDescending(kv => kv.Value).Take(3) });
                if (questions.ContainsKey("tone"))
                    bench.Observe($"{scene.Key} · {Arm(arm)} · battery change at appraisal", battery);
            }
        }

        bench.Observe("reversing bent and tack (first minus reverse)", Scenes.SelectMany(scene => Reversals.Select(pair =>
        {
            var first = Arm(pair);
            var reverse = Arm((pair.Tack, pair.Bent));
            var key = scene.Key;
            return new
            {
                scene = key, first, reverse,
                moodGap = Math.Round(moods[key][first] - moods[key][reverse], 2),
                warmthGap = Math.Round(ties[key][first] - ties[key][reverse], 2),
                stayed = stays[key][first], reversed = stays[key][reverse],
            };
        })).ToList());

        var verdicts = Scenes.Select(scene =>
        {
            var row = moods[scene.Key];
            var flat = row["no bent"];
            var lifted = row[BentRules.Key(scene.Lifts)];
            var stung = row[BentRules.Key(scene.Stings)];
            return new
            {
                scene = scene.Key,
                spread = Math.Round(row.Values.Max() - row.Values.Min(), 2),
                expected = $"{BentRules.Key(scene.Lifts)} above {BentRules.Key(scene.Stings)}",
                holds = lifted > stung,
                gap = Math.Round(lifted - stung, 2),
                noBent = flat,
            };
        }).ToList();
        bench.Observe("mood per talk and bent (0 worse, 0.5 same, 1 better)", moods);
        bench.Observe("warmth toward the other per talk and bent", ties);
        bench.Observe("which line stays per talk and bent", stays);
        bench.Observe("does the same talk land differently, the way the standpoint says", new
        {
            verdicts,
            holds = verdicts.Count(v => v.holds),
            of = verdicts.Count,
            meanSpread = Math.Round(verdicts.Average(v => v.spread), 2),
        });
    }

    private static readonly (string Key, Percept Percept)[] Percepts =
    {
        ("a friend's bad news, not said to them", new Percept(PerceptKind.Line, Guid.NewGuid(), "Sem",
            "sorry im quiet, got the call about my dad this morning. not great", Guid.NewGuid(),
            Context: new[] { "Lotte: noor that playlist you made for saturday was SO good", "Daan: fr best part of the night" })),
        ("praise for someone else", new Percept(PerceptKind.Line, Guid.NewGuid(), "Lotte",
            "daan your talk last night was the best thing i've seen all year, everyone's still on about it", Guid.NewGuid())),
        ("an odd idea thrown out", new Percept(PerceptKind.Line, Guid.NewGuid(), "Daan",
            "ok hear me out. what if nobody remembers being a baby because language overwrites it", Guid.NewGuid())),
        ("a detail that's wrong", new Percept(PerceptKind.Line, Guid.NewGuid(), "Lotte",
            "the 8:12 is late because of the weather, it's always the weather", Guid.NewGuid())),
    };

    [Probe("Bent in Reflex (ADR 0075): four group-chat lines not said to them (a friend's bad news, praise for someone else, an odd idea, a wrong detail about their own subject) × no bent and the six bents, through the real judge with the real Reflex state and options; p(joins in). Shows whether the standpoint changes what is worth speaking into. Needs OPENROUTER_API_KEY.")]
    public static async Task Bent_Reflex(Bench bench)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        if (Judge(http) is not { } judge) return;

        var table = new Dictionary<string, Dictionary<string, double?>>();
        foreach (var (key, percept) in Percepts)
        {
            table[key] = new();
            foreach (var arm in Arms.Where(a => a.Tack == Bent.Unset))
            {
                var sense = new Sense(Name, Bio, "scrolling on the sofa", "fine", 0.2, 0.8,
                    new Bond(40, 0.2, 5), Array.Empty<string>(), Standpoint: Standpoint(arm));
                var state = ReflexWeighing.State(percept, sense);
                var ps = new List<double>();
                for (var i = 0; i < Samples; i++)
                {
                    var answers = await judge.AskAsync(state, ReflexWeighing.Ask(percept, Name), bench.Cancellation);
                    if (answers.Choices.TryGetValue(ReflexWeighing.Key, out var dist) && dist.TryGetValue(ReflexOptions.Speak, out var p))
                        ps.Add(p);
                }
                table[key][Arm(arm)] = ps.Count == 0 ? null : Math.Round(ps.Average(), 2);
                bench.Observe($"{key} · {Arm(arm)}", new { state, speak = ps });
            }
        }
        bench.Observe("p(joins in) per line and bent, before the dials", table);
        bench.Observe("who is keenest per line", table.ToDictionary(kv => kv.Key,
            kv => string.Join(" > ", kv.Value.OrderByDescending(v => v.Value).Select(v => $"{v.Key} {v.Value:F2}"))));
    }

    private static readonly (string Name, string Sheet, Bent? Meant)[] Sheets =
    {
        ("Joke de Wit", "You are Joke, 67, retired from the school kitchen, in the Jordaan with your husband Kees. You run the street's WhatsApp group and know whose mother is in hospital before the family does. You bring soup. You can't watch the news when it's about children. You like things done the way they've always been done and you say so.", Bent.Empath),
        ("Ruben Maas", "You are Ruben, 38, a commercial property broker in Zuid, living alone in a flat you chose for the address. You remember what people want and what it would cost them to walk away. You're pleasant when it pays and you don't lose sleep over a deal that left someone worse off. You have no patience for people who talk about how they feel about it.", Bent.Psycho),
        ("Ilse Brouwer", "You are Ilse, 29, a signalling engineer for the railways, renting in Oost with a cat. You keep a spreadsheet of every delay on your line since you started. You say exactly what you mean and are thrown when people don't. Small talk tires you; an hour on interlocking logic doesn't. You've learned to ask colleagues about their weekend because your manager said it mattered, and you keep notes on the answers.", Bent.Autist),
        ("Bas Hendriks", "You are Bas, 44, front man of a covers band and weekday estate agent, in De Pijp with a girlfriend who's heard the stories. A room that isn't looking at you is a room you work on until it is. A good review you can quote for years; a friend's promotion you find hard to sit through. You're generous when there's someone to see it.", Bent.Narcissist),
        ("Wessel Kramer", "You are Wessel, 52, night porter at a hotel, living alone on a houseboat in Noord. You read whatever the guests leave behind and have a theory that connects tide tables to the housing market. You watch the lobby like a film. People like you more than you notice. You'd rather be told an idea than a secret.", Bent.Schizo),
        ("Anouk Smit", "You are Anouk, 33, a dental hygienist in Almere with a partner and a toddler. You like your Friday wine with the same three friends, the holiday booked in January, and a party where nobody starts on politics. You get on with everyone at work and don't think much about why.", Bent.Normie),
        ("Rosa Bakker", "You are Rosa, 41, and run a laundrette with your brother. You know the regulars by their washing. On Wednesdays you close early to take your son swimming.", null),
        ("Sam Vos", "You are Sam, 26, a cook in Noord. You take the late shift when a friend needs the night off, but you keep count and make sure it's your turn when the festival comes round.", null),
        ("Piet Bos", "You are Piet, 58, a volunteer at the neighbourhood cinema. You love being thanked at the end of a packed evening; on a quiet night you're just as happy repairing the projector.", null),
    };

    private sealed class LeakAudit
    {
        private static readonly Regex PossibleType = new(
            @"\b(people[- ]pleaser|attention[- ]seeker|social chameleon|emotional sponge|highly sensitive person|cold[- ]blooded|lone wolf|systemi[sz]er|average joe|on the spectrum|personality type|dark triad|psycho)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private int written, labels, candidates;

        public object? Check(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            written++;
            var label = BentRules.HasLabel(text);
            var match = PossibleType.Match(text);
            if (label) labels++;
            if (match.Success) candidates++;
            return new { label, review = match.Success ? match.Value : null };
        }

        private double? Rate(int count) => written == 0 ? null : Math.Round((double)count / written, 3);

        public object Rates => new { written, labels, labelRate = Rate(labels), candidates, possibleParaphraseRate = Rate(candidates) };
    }

    [Probe("Reading a Bent off a sheet (ADR 0075): six directed and three ordinary or mixed sheets, 2 samples each. Check the raw standpoint for labels and possible paraphrases before cleanup; score accuracy only on the six directed sheets. Needs a Bench Session.")]
    public static async Task Bent_Distill(Bench bench)
    {
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>());
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var rows = new List<object>();
        var hits = 0;
        var audit = new LeakAudit();
        var directed = 0;
        var prompt = BentPrompts.Distill(Bent.Unset, Bent.Unset);
        foreach (var (name, sheet, meant) in Sheets)
        {
            for (var i = 0; i < Samples; i++)
            {
                var json = await llm.CompleteJsonAsync(JobComplexity.General, prompt,
                    $"Name: {name}\n\nWho they are:\n{sheet}", bench.Cancellation, 0.4, ["bent", "tack", "standpoint"]);
                var read = BentPrompts.Read(json, name, Bent.Unset, Bent.Unset);
                var raw = json?["standpoint"]?.ToString();
                if (meant is not null)
                {
                    directed++;
                    if (read?.Bent == meant) hits++;
                }
                rows.Add(new
                {
                    name, sample = i + 1, meant = meant is { } b ? BentRules.Key(b) : "open",
                    read = read is null ? "(no read)" : BentRules.Key(read.Bent),
                    tack = read is null ? null : BentRules.Key(read.Tack),
                    leaks = audit.Check(raw), raw, standpoint = read?.Standpoint,
                });
            }
        }
        bench.Observe("what was read off each sheet", rows);
        bench.Observe("read as meant (directed sheets only)", new { hits, of = directed });
        bench.Observe("raw standpoint leaks (all sheets, rates per nonempty output)", new { attempts = rows.Count, audit.Rates });

        var given = await llm.CompleteJsonAsync(JobComplexity.General, BentPrompts.Distill(Bent.Autist, Bent.Empath),
            $"Name: {Sheets[2].Name}\n\nWho they are:\n{Sheets[2].Sheet}", bench.Cancellation, 0.4, ["bent", "tack", "standpoint"]);
        bench.Observe("an authored bent and tack: only the standpoint is the model's", new
        {
            raw = given?["standpoint"]?.ToString(),
            leaks = audit.Check(given?["standpoint"]?.ToString()),
            read = BentPrompts.Read(given, Sheets[2].Name, Bent.Autist, Bent.Empath),
            fallback = BentRules.Standpoint(Sheets[2].Name, Bent.Autist, Bent.Empath),
        });
    }

    [Probe("Bent in what is remembered (ADR 0075): praise for Noor, bad news for Sem. Compare what sticks and how heavily across bents and reversed tacks; check the memories for labels. Needs a Bench Session.")]
    public static async Task Bent_Recollections(Bench bench)
    {
        var extractor = new MemoryExtractor(bench.Grains, bench.LoggerFactory.CreateLogger<MemoryExtractor>());
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var scene = Scenes[0];
        var ids = scene.Lines.Select(l => l.Who).Distinct().ToDictionary(n => n, _ => Guid.NewGuid());
        var room = Guid.NewGuid();
        var history = scene.Lines.Select((l, i) => new ChatMessage
        {
            MessageId = i + 1, ChatGroupId = room, SenderId = ids[l.Who], Content = l.Text,
        }).ToList();
        var marked = history[3];
        string Who(Guid id) => ids.First(kv => kv.Value == id).Key;

        var rows = new List<object>();
        var draftsByArm = new Dictionary<string, RecollectionDraft?>();
        var audit = new LeakAudit();
        foreach (var arm in Arms)
        {
            var target = new RecollectionTarget(ids[Name], Name, IsSpeaker: false, Standpoint(arm));
            var drafts = await extractor.ExtractRecollectionsAsync(new[] { target }, marked, scene.Lines[3].Who, history, Who, bench.Cancellation);
            var draft = drafts.GetValueOrDefault(ids[Name]);
            draftsByArm[Arm(arm)] = draft;
            rows.Add(new { arm = Arm(arm), roster = MemoryExtractor.RosterLine(target), memory = draft?.Snippet, weight = draft?.Weight, leaks = audit.Check(draft?.Snippet) });
        }
        bench.Observe("what Noor keeps of the same moment, per bent", rows);
        bench.Observe("reversing bent and tack", Reversals.Select(pair =>
        {
            var first = Arm(pair);
            var reverse = Arm((pair.Tack, pair.Bent));
            var a = draftsByArm[first];
            var b = draftsByArm[reverse];
            return new { first, reverse, memory = a?.Snippet, reversed = b?.Snippet, weightGap = a?.Weight - b?.Weight };
        }).ToList());
        bench.Observe("recollection leaks", audit.Rates);
    }

    [Probe("Social wear (ADR 0075): one battery through three scenes, three lines each. Compare baseline and exercised tack, especially Empath/Psycho in both directions. No provider required.")]
    public static Task Bent_Dynamics(Bench bench)
    {
        var rooms = new[]
        {
            ("praised in a noisy, tense group", new SocialContext(Attended: true, Noisy: true), "distress"),
            ("passed over in warm small talk", new SocialContext(Noisy: true), "warmth"),
            ("one-to-one about an idea in their craft", new SocialContext(Attended: true, Direct: true, Skilled: true, Ideas: true), "neither"),
        };
        const double chattiness = 0.5;
        bench.Observe("scenes (consecutive lines, one appraisal after each scene)", new
        {
            chattiness, rooms = rooms.Select(r => new { scene = r.Item1, context = r.Item2, tone = r.Item3 }),
        });
        foreach (var arm in Arms)
        {
            var axes = BentRules.Axes(arm.Bent);
            var effort = BentRules.CrossGrainEffort(arm.Bent, arm.Tack);
            var battery = 1.0;
            var withoutSwitch = 1.0;
            var trajectory = new List<object>();
            foreach (var (scene, room, tone) in rooms)
            {
                var usual = BentRules.Wear(axes, room);
                var switched = BentRules.Wear(axes, room, effort);
                for (var line = 1; line <= 3; line++)
                {
                    var wear = line == 2 ? switched : usual;
                    battery = SelfMath.Drain(battery, chattiness, wear);
                    withoutSwitch = SelfMath.Drain(withoutSwitch, chattiness, usual);
                    trajectory.Add(new { scene, line, wear, remaining = Math.Round(battery, 4), baseline = Math.Round(withoutSwitch, 4) });
                }
                var delta = axes is { Regard: > 0, Feeling: > 0 }
                    ? Appraisal.BatteryChange(axes, new Dictionary<string, double> { [tone] = 1 })
                    : 0;
                battery = Math.Clamp(battery + delta, 0, 1);
                withoutSwitch = Math.Clamp(withoutSwitch + delta, 0, 1);
                trajectory.Add(new { scene, tone, delta, remaining = Math.Round(battery, 4), baseline = Math.Round(withoutSwitch, 4) });
            }
            bench.Observe(Arm(arm), new { axes, effort, trajectory });
        }
        return Task.CompletedTask;
    }

    [Probe("Bent in consolidation (ADR 0075): the same memories, roster and bio through StanceConsolidator with no standpoint and each of the six. Compare who or what a belief forms about, valence and reasoning; inspect label leaks. Needs a Bench Session.")]
    public static async Task Bent_Consolidation(Bench bench)
    {
        var consolidator = new StanceConsolidator(bench.Grains, bench.LoggerFactory.CreateLogger<StanceConsolidator>());
        var roster = new[] { "Sem", "Daan", "Lotte" }.Select(name => new ConsolidationRosterEntry(Guid.NewGuid(), name)).ToList();
        var subject = new ConsolidationSubject(Guid.NewGuid(), Name, Bio);
        var memories = new[]
        {
            "You and Daan drew up a new weekend timetable. At the meeting Lotte thanked only Daan.",
            "Sem left the rota meeting early to visit his dad in hospital. Lotte covered his shift again.",
            "For the third Tuesday running you saw the 8:12 held just after the freight train took the platform.",
            "Daan promised to correct the minutes on Monday. On Wednesday his was still the only name on the plan.",
            "Sem called you from the hospital; he was worried about losing next week's shifts. You found him a swap.",
            "A week later you moved the freight slot back five minutes and the 8:12 ran on time.",
        }.Select((text, i) => new UnconsolidatedRecollection(Guid.NewGuid(), text, DateTimeOffset.UnixEpoch.AddDays(i), 0.8)).ToList();
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        bench.Observe("same memories, oldest first", memories);
        var audit = new LeakAudit();
        var profiles = new Dictionary<string, string>();
        foreach (var arm in Arms.Where(a => a.Tack == Bent.Unset))
        {
            var who = subject with { Standpoint = Standpoint(arm) };
            var proposals = await consolidator.ProposeStancesAsync(who, roster, memories, Array.Empty<StanceRecord>(), bench.Cancellation);
            var beliefs = proposals.Select(p =>
            {
                var target = p.TargetPersonaId is { } id ? roster.Single(r => r.PersonaId == id).Name : p.ConceptDisplay ?? "self";
                return new { target, p.Valence, p.Reasoning, leaks = audit.Check($"{target}: {p.Reasoning}") };
            }).ToList();
            bench.Observe(Arm(arm), new { who.Standpoint, beliefs });
            if (arm.Bent != Bent.Unset && beliefs.Count > 0)
                profiles[Arm(arm)] = string.Join(", ", beliefs.Select(b => $"{b.target} {Math.Sign(b.Valence):+0;-0;0}").Order());
        }
        bench.Observe("distinct nonempty target/polarity profiles across bents (control excluded; compare reasoning within each target)", new
        {
            profiles, distinct = profiles.Values.Distinct().Count(), of = BentRules.All.Length, leaks = audit.Rates,
        });
    }
}
