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

    private static readonly (Bent Bent, Bent Tack)[] Arms =
        new[] { (Bent.Unset, Bent.Unset) }
            .Concat(BentRules.All.Select(b => (b, Bent.Unset)))
            .Append((Bent.Autist, Bent.Empath)).Append((Bent.Empath, Bent.Autist)).Append((Bent.Narcissist, Bent.Normie))
            .ToArray();

    private static string Arm((Bent Bent, Bent Tack) arm)
        => arm.Bent == Bent.Unset ? "no bent" : arm.Tack == Bent.Unset ? BentRules.Key(arm.Bent) : $"{BentRules.Key(arm.Bent)}>{BentRules.Key(arm.Tack)}";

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

    [Probe("Bent in appraisal (ADR 0075): one persona, six talks (praised while a friend is hurting, passed over, pressed someone and won, pleasant nothing, deep on their thing, an odd idea) × no bent, the six bents and three tacks, through the real judge with the real MomentAppraisal questions; mood, warmth toward the other and which line stays, 2 samples each. Shows whether one standpoint line makes the same talk land differently, and whether an off-type talk stays 'same'. Needs OPENROUTER_API_KEY.")]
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
                var standpoints = arm.Bent == Bent.Unset
                    ? Array.Empty<string>()
                    : new[] { BentRules.State(Name, BentRules.Standpoint(Name, arm.Bent, arm.Tack)) };
                var state = Appraisal.State(standpoints, transcript);
                var questions = new Dictionary<string, SystemOneQuestion>
                {
                    ["mood"] = Appraisal.Mood(Name),
                    ["tie"] = Appraisal.Toward(Name, scene.Other),
                    ["stay"] = Residue.Question(Name, said),
                };
                var mood = new List<double>();
                var tie = new List<double>();
                var stay = new Dictionary<string, double>();
                for (var i = 0; i < Samples; i++)
                {
                    var answers = await judge.AskAsync(state, questions, bench.Cancellation);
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
            }
        }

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
        ("a friend's bad news, not said to them", new Percept(PerceptKind.Line, Guid.NewGuid(), "Sem", false,
            "sorry im quiet, got the call about my dad this morning. not great", Guid.NewGuid(),
            Context: new[] { "Lotte: noor that playlist you made for saturday was SO good", "Daan: fr best part of the night" })),
        ("praise for someone else", new Percept(PerceptKind.Line, Guid.NewGuid(), "Lotte", false,
            "daan your talk last night was the best thing i've seen all year, everyone's still on about it", Guid.NewGuid())),
        ("an odd idea thrown out", new Percept(PerceptKind.Line, Guid.NewGuid(), "Daan", false,
            "ok hear me out. what if nobody remembers being a baby because language overwrites it", Guid.NewGuid())),
        ("a detail that's wrong", new Percept(PerceptKind.Line, Guid.NewGuid(), "Lotte", false,
            "the 8:12 is late because of the weather, it's always the weather", Guid.NewGuid())),
    };

    [Probe("Bent in Reflex (ADR 0075): four group-chat lines not said to them (a friend's bad news, praise for someone else, an odd idea, a wrong detail about their own subject) × no bent and the six bents, through the real judge with the real Reflex state and options; p(joins in). Shows whether the standpoint changes what is worth speaking into. Needs OPENROUTER_API_KEY.")]
    public static async Task Bent_Reflex(Bench bench)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        if (Judge(http) is not { } judge) return;

        var table = new Dictionary<string, Dictionary<string, double>>();
        foreach (var (key, percept) in Percepts)
        {
            table[key] = new();
            foreach (var arm in Arms.Where(a => a.Tack == Bent.Unset))
            {
                var sense = new Sense(Name, "Noor is 34 and plans timetables for the railways. She lives in Oost with a cat. She gets by.", "scrolling on the sofa", "fine", 0.2, 0.8,
                    new Bond(40, 0.2, 5), Array.Empty<string>(), null, null,
                    arm.Bent == Bent.Unset ? null : BentRules.Standpoint(Name, arm.Bent, arm.Tack));
                var state = ReflexWeighing.State(percept, sense);
                var ps = new List<double>();
                for (var i = 0; i < Samples; i++)
                {
                    var answers = await judge.AskAsync(state, ReflexWeighing.Ask(percept, Name), bench.Cancellation);
                    ps.Add(answers.Choices.GetValueOrDefault(ReflexWeighing.Key)?.GetValueOrDefault(ReflexOptions.Speak) ?? double.NaN);
                }
                table[key][Arm(arm)] = Math.Round(ps.Average(), 2);
                bench.Observe($"{key} · {Arm(arm)}", new { state, speak = ps });
            }
        }
        bench.Observe("p(joins in) per line and bent, before the dials", table);
        bench.Observe("who is keenest per line", table.ToDictionary(kv => kv.Key,
            kv => string.Join(" > ", kv.Value.OrderByDescending(v => v.Value).Select(v => $"{v.Key} {v.Value:F2}"))));
    }

    private static readonly (string Name, string Sheet, Bent Meant)[] Sheets =
    {
        ("Joke de Wit", "You are Joke, 67, retired from the school kitchen, in the Jordaan with your husband Kees. You run the street's WhatsApp group and know whose mother is in hospital before the family does. You bring soup. You can't watch the news when it's about children. You like things done the way they've always been done and you say so.", Bent.Empath),
        ("Ruben Maas", "You are Ruben, 38, a commercial property broker in Zuid, living alone in a flat you chose for the address. You remember what people want and what it would cost them to walk away. You're pleasant when it pays and you don't lose sleep over a deal that left someone worse off. You have no patience for people who talk about how they feel about it.", Bent.Psycho),
        ("Ilse Brouwer", "You are Ilse, 29, a signalling engineer for the railways, renting in Oost with a cat. You keep a spreadsheet of every delay on your line since you started. You say exactly what you mean and are thrown when people don't. Small talk tires you; an hour on interlocking logic doesn't. You've learned to ask colleagues about their weekend because your manager said it mattered, and you keep notes on the answers.", Bent.Autist),
        ("Bas Hendriks", "You are Bas, 44, front man of a covers band and weekday estate agent, in De Pijp with a girlfriend who's heard the stories. A room that isn't looking at you is a room you work on until it is. A good review you can quote for years; a friend's promotion you find hard to sit through. You're generous when there's someone to see it.", Bent.Narcissist),
        ("Wessel Kramer", "You are Wessel, 52, night porter at a hotel, living alone on a houseboat in Noord. You read whatever the guests leave behind and have a theory that connects tide tables to the housing market. You watch the lobby like a film. People like you more than you notice. You'd rather be told an idea than a secret.", Bent.Schizo),
        ("Anouk Smit", "You are Anouk, 33, a dental hygienist in Almere with a partner and a toddler. You like your Friday wine with the same three friends, the holiday booked in January, and a party where nobody starts on politics. You get on with everyone at work and don't think much about why.", Bent.Normie),
    };

    [Probe("Reading a Bent off a sheet (ADR 0075): six short sheets, each written toward one bent without naming it (one with a learned way on top), through the real distill prompt on the routed model, 2 runs each; the bent and tack it reads, the standpoint it writes, and whether a type word leaks into it. Needs a Bench Session.")]
    public static async Task Bent_Distill(Bench bench)
    {
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>());
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var rows = new List<object>();
        var hits = 0;
        var leaks = 0;
        var runs = 0;
        foreach (var (name, sheet, meant) in Sheets)
        {
            for (var i = 0; i < Samples; i++)
            {
                var json = await llm.CompleteJsonAsync(JobComplexity.General, BentPrompts.Distill(Bent.Unset, Bent.Unset),
                    $"Name: {name}\n\nWho they are:\n{sheet}", bench.Cancellation, 0.4, ["bent", "tack", "standpoint"]);
                var read = BentPrompts.Read(json, name, Bent.Unset, Bent.Unset);
                var raw = json?["standpoint"]?.ToString();
                var leaked = raw is { Length: > 0 } && BentRules.Clean(raw) is null;
                runs++;
                if (read?.Bent == meant) hits++;
                if (leaked) leaks++;
                rows.Add(new { name, meant = BentRules.Key(meant), read = read is null ? "(no read)" : BentRules.Key(read.Bent), tack = read is null ? null : BentRules.Key(read.Tack), leaked, standpoint = read?.Standpoint, raw });
            }
        }
        bench.Observe("what was read off each sheet", rows);
        bench.Observe("read as meant", new { hits, of = runs, leaks });

        var given = await llm.CompleteJsonAsync(JobComplexity.General, BentPrompts.Distill(Bent.Autist, Bent.Empath),
            $"Name: {Sheets[2].Name}\n\nWho they are:\n{Sheets[2].Sheet}", bench.Cancellation, 0.4, ["bent", "tack", "standpoint"]);
        bench.Observe("an authored bent and tack: only the standpoint is the model's", new
        {
            read = BentPrompts.Read(given, Sheets[2].Name, Bent.Autist, Bent.Empath),
            fallback = BentRules.Standpoint(Sheets[2].Name, Bent.Autist, Bent.Empath),
        });
    }

    [Probe("Bent in what is remembered (ADR 0075): the talk where Noor is praised while Sem has had bad news, marked on Sem's line; one recollection per bent for Noor through the real extractor prompt on the routed model, with and without the standpoint on the roster. Shows whether what sticks, and how heavily, follows where they stand. Needs a Bench Session.")]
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
        foreach (var arm in Arms)
        {
            var target = new RecollectionTarget(ids[Name], Name, IsSpeaker: false,
                arm.Bent == Bent.Unset ? null : BentRules.Standpoint(Name, arm.Bent, arm.Tack));
            var drafts = await extractor.ExtractRecollectionsAsync(new[] { target }, marked, scene.Lines[3].Who, history, Who, bench.Cancellation);
            var draft = drafts.GetValueOrDefault(ids[Name]);
            rows.Add(new { arm = Arm(arm), roster = MemoryExtractor.RosterLine(target), memory = draft?.Snippet, weight = draft?.Weight });
        }
        bench.Observe("what Noor keeps of the same moment, per bent", rows);
    }
}
