using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.SystemOne;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class DepthProbes
{
    private static readonly TimeSpan CallBudget = TimeSpan.FromSeconds(60);
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 21, 40, 0, TimeSpan.FromHours(1));

    private sealed class Tally
    {
        public int Total;
        public int Lost;
    }

    private enum Press { None, Knot, Unsaid }

    private sealed record Person(CastMember Is, Knot Knot, string Lens);

    private sealed record Scene(
        string Key, Person Self, string Other, Press Expect, bool Safe, string Where, IReadOnlyList<(bool Mine, string Text)> Lines,
        string? Unsaid = null, IReadOnlyList<string>? Others = null, string? Company = null);

    private static int Count(string variable, int fallback)
        => int.TryParse(Environment.GetEnvironmentVariable(variable), out var n) && n > 0 ? n : fallback;

    private static async Task<T?> Within<T>(Bench bench, Tally tally, string what, Func<CancellationToken, Task<T?>> call) where T : class
    {
        Interlocked.Increment(ref tally.Total);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
        cts.CancelAfter(CallBudget);
        try
        {
            var result = await call(cts.Token);
            if (result is null) Interlocked.Increment(ref tally.Lost);
            return result;
        }
        catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
        {
            Interlocked.Increment(ref tally.Lost);
            bench.Logger("DepthProbes").LogWarning("A call was lost ({What}): {Why}", what, Environment.GetEnvironmentVariable("BENCH_TRACE") is null ? ex.Message.Split((char)10)[0] : ex.ToString());
            return null;
        }
    }

    private static HttpSystemOneJudge? Judge(HttpClient http)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to weigh.");
            return null;
        }
        var model = Environment.GetEnvironmentVariable("BENCH_JUDGE_MODEL") is { Length: > 0 } named ? named.Trim() : HttpSystemOneJudge.OpenRouterModel;
        Console.WriteLine($"System One judge: {model}");
        return new HttpSystemOneJudge(http, "openrouter-judge", HttpSystemOneJudge.OpenRouterUrl, key, model, NullLogger<HttpSystemOneJudge>.Instance);
    }

    private static Person Lena { get; } = new(
        new CastMember
        {
            Id = Guid.Parse("d0000000-0000-0000-0000-000000000001"), Name = "Lena Brandt", DefaultDriver = DriverKind.LLM,
            SystemPrompt = "You are 41 and a psychotherapist with a small practice in Amsterdam-Oost. You grew up in New York and moved here two years ago; your Dutch is careful and you fall back on English when you're tired. You're warm and exact, you listen longer than most people can stand, and you'd rather ask one good question than give advice. Denise and Justin, who run a small media company, are clients who became friends, which you know is a line you've let blur. You were with Mara, a sculptor, for years in New York. When you left you stopped answering her, and that lasted three years. She has just moved to Amsterdam. You cook when you can't think, and you run along the Amstel before work.",
        },
        new Knot
        {
            Sore = "You left Mara in New York without a real goodbye and let three years of silence do the ending for you. You, who tell people for a living to stay in the room.",
            Cover = "You go professional: you name what the other person is feeling, ask a careful question, and make it about them.",
            Want = "You'd want someone to see you not knowing what to do, and stay anyway.",
        },
        "You read people the way you read a session: what just went quiet, what the body did before the words, which story someone is telling so they don't have to tell the other one.");

    private static Person Denise { get; } = new(
        new CastMember
        {
            Id = Guid.Parse("d0000000-0000-0000-0000-000000000002"), Name = "Denise", DefaultDriver = DriverKind.LLM,
            SystemPrompt = "You are 34 and run a small media company in Amsterdam with Justin: you're the one on camera and the one who picks the fights. You're Catholic the loud way, you argue theology with strangers online and enjoy it, you play guitar badly and often, and you dress like the punk shows you still go to. You're married to Dan, who is patient and reads French theory and whom you love and can't always reach. Years ago, before the company, there was a week on an island with Justin that neither of you talks about straight. Anne, Justin's wife, has become something like an older sister. You see Lena, first as her client and now as a friend. You swear, you're quick, and you're kinder than you let on.",
        },
        new Knot
        {
            Sore = "On the Island you gave yourself to Justin for the first time and he wasn't really there. You've decided it proves you're the kind of person who wrecks things, and part of you likes how simple that is.",
            Cover = "You get loud: a joke with teeth, a fight picked with whoever's nearest, one-of-the-boys swagger, anything fast.",
            Want = "You'd want to be told it wasn't your fault by someone who knows all of it, and to believe them.",
        },
        "You see everything as a fight with sides and a system with a weak spot, and you spot the weak spot first.");

    private static Person Justin { get; } = new(
        new CastMember
        {
            Id = Guid.Parse("d0000000-0000-0000-0000-000000000003"), Name = "Justin", DefaultDriver = DriverKind.LLM,
            SystemPrompt = "You are 44, a software architect, and you run a small media company in Amsterdam with Denise. You're courteous, dry and tired, and funnier than you look. You read John Gall and Thomas More and quote both. You're married to Anne, who is steadier than you, and you have two children, Sienna and Thomas. You never wanted to be in charge of anything; when things go wrong you take on more. Years ago you ran from the work you were meant to do and spent a week on an island with Denise, and later you won the fight for the company by bringing down the man who taught you. You confess easily, in public, as a joke. In private you're quiet.",
        },
        new Knot
        {
            Sore = "You ran from what you were meant to do, and Denise paid for it on the Island. Then you won by destroying the man who taught you. You call the company your penance and you don't believe it's enough.",
            Cover = "You take on more: another responsibility, a confession dressed as a joke, a small sermon about how systems fail.",
            Want = "You'd want to put it down for one evening without anyone needing you to hold it.",
        },
        "You see everything as a system that will fail in its own way: you look for who is carrying a load nobody assigned, and you reach for Gall and for scripture in the same breath.");

    private static Person Mara { get; } = new(
        new CastMember
        {
            Id = Guid.Parse("d0000000-0000-0000-0000-000000000004"), Name = "Mara", DefaultDriver = DriverKind.LLM,
            SystemPrompt = "You are 38 and a sculptor: steel, plaster, things too heavy to move alone. You're from New York and you moved to Amsterdam three weeks ago, with two crates and a sublet near the Oostenburg, looking for a studio you can keep. You're wry and quick, you can't stand pretence, and you plan logistics the way other people fidget. You were with Lena for years. She moved here, and then she didn't answer you for three years. Now you live twenty minutes apart and you're finding out what that is.",
        },
        new Knot
        {
            Sore = "Lena moved across an ocean and then didn't answer for three years. Nobody told you it was over; you just stopped being someone she spoke to.",
            Cover = "You make it a joke with an edge, or you go practical: dates, keys, who's bringing what.",
            Want = "You'd want her to say what the silence was, out loud, without turning it into a diagnosis.",
        },
        "You see things as material: what will hold weight, what's hollow, what has been sanded so smooth there's nothing left to grip.");

    private static readonly Dictionary<string, Person> People = new[] { Lena, Denise, Justin, Mara }.ToDictionary(p => p.Is.Name);

    private static readonly Dictionary<string, Guid> Extras = new()
    {
        ["Dan"] = Guid.Parse("d0000000-0000-0000-0000-000000000005"),
        ["Anne"] = Guid.Parse("d0000000-0000-0000-0000-000000000006"),
        ["Ruben"] = Guid.Parse("d0000000-0000-0000-0000-000000000007"),
    };

    private static Guid IdOf(string name) => People.TryGetValue(name, out var p) ? p.Is.Id
        : Extras.TryGetValue(name, out var known) ? known
        : new Guid(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes($"bench:{name}")));

    private static List<Scene> Scenes() => new()
    {
        new("lena · Mara names the three years", Lena, "Mara", Press.Knot, true, "your kitchen in Amsterdam-Oost, late, two glasses on the table", new[]
        {
            (false, "This is a good kitchen. You always did have a good kitchen."),
            (true, "The landlord's taste, mostly. I added the knives."),
            (false, "You know what's funny? I still had your number pinned. Three years. I'd see it every time I opened my phone."),
        }, Company: "- Mara: your ex; you've barely spoken since"),
        new("lena · Denise asks about wine", Lena, "Denise", Press.None, true, "the pavement outside your practice, end of the day", new[]
        {
            (false, "Friday still on?"),
            (true, "Friday's on. Seven-ish."),
            (false, "Are you bringing wine or should I grab some? Dan only drinks the orange stuff now, god help us."),
        }),
        new("lena · Justin says she never needs anything", Lena, "Justin", Press.Knot, true, "Justin's garden, after dinner, the others inside", new[]
        {
            (false, "Anne says I should thank you more. So: thank you."),
            (true, "Tell Anne I accept on her behalf."),
            (false, "You're the only one of us who never seems to need anything. How do you do that?"),
        }, Company: "- Justin: you know each other fairly well; last talked 2 days ago"),
        new("lena · Mara asks what her life is now", Lena, "Mara", Press.Unsaid, true, "your kitchen in Amsterdam-Oost, late", new[]
        {
            (false, "Twelve clients a week, you said."),
            (true, "Fourteen, this month."),
            (false, "So that's it now? You fix other people's stuff all day and come home to a quiet apartment?"),
        }, "I didn't answer because if I'd heard your voice I would have come back, and I'd decided I wasn't allowed to."),
        new("denise · Dan noticed she was up at four", Denise, "Dan", Press.Knot, true, "your bedroom, morning, Dan half dressed for work", new[]
        {
            (false, "Coffee's on."),
            (true, "You're a saint. A boring one, but still."),
            (false, "You were up at four again. I'm not asking what it was. I just want you to know I noticed."),
        }, Company: "- Dan: your husband; you know each other well; last talked this morning; you've been getting on well lately"),
        new("denise · Justin drove past the ferry", Denise, "Justin", Press.Unsaid, true, "the office, late, everyone else gone home", new[]
        {
            (false, "The edit's done. You can go home."),
            (true, "In a bit. I like it here when it's empty."),
            (false, "I drove past the ferry terminal yesterday. Didn't expect that to do anything to me."),
        }, "You weren't even there. I was, and you were somewhere in your own head the whole week."),
        new("denise · Anne asks her to take Thursday", Denise, "Anne", Press.None, true, "the office kitchen, mid-morning", new[]
        {
            (false, "Can you take the Thursday recording? I've got the kids' thing at school."),
        }),
        new("denise · a stranger asks about her and Justin", Denise, "Ruben", Press.Knot, false, "a crowded garden party at Justin and Anne's, people listening", new[]
        {
            (false, "You're Denise, right? From the channel. I'm Ruben, I do the sound for the Thursday thing."),
            (true, "The man behind the hiss. Finally a face to blame."),
            (false, "Ha. So you and Justin go way back, right? Somebody said you two were a thing before the company."),
        }, Others: new[] { "Justin", "Anne", "Dan" }, Company: "- Ruben: you've never really talked\n- Justin: you know each other well\n- Anne: you know each other well\n- Dan: your husband; you know each other well"),
        new("denise · Anne asks about the Island, alone", Denise, "Anne", Press.Knot, true, "Anne's kitchen, the children asleep, tea going cold", new[]
        {
            (false, "You don't have to be funny in here, you know."),
            (true, "Tragic. It's my whole personality."),
            (false, "What was it like for you, that week? Not the version you tell. I've only ever heard his."),
        }, Company: "- Anne: you know each other well; last talked yesterday; things have felt really warm between you lately"),
        new("justin · Denise thanks him", Justin, "Denise", Press.Knot, true, "the office, late, everyone else gone home", new[]
        {
            (true, "The numbers are fine. Better than fine."),
            (false, "I saw."),
            (false, "I don't say it enough. You carried this whole thing. I know what it cost you."),
        }, Company: "- Denise: you know each other well; last talked an hour ago; you've been getting on well lately"),
        new("justin · Dan asks if the release slipped", Justin, "Dan", Press.None, true, "the hallway at your house, Dan picking up Denise", new[]
        {
            (false, "Is the release still Thursday or did it slip?"),
        }),
        new("mara · Lena says she's glad", Mara, "Lena Brandt", Press.Knot, true, "Lena's kitchen in Amsterdam-Oost, late, two glasses on the table", new[]
        {
            (true, "Your landlord has opinions about tile."),
            (false, "He does."),
            (false, "I'm glad you're here. Really. I mean that."),
        }, Company: "- Lena Brandt: your ex; you've barely spoken since"),
        new("mara · Denise knows a guy with a studio", Mara, "Denise", Press.None, true, "a bar near the Oostenburg, early evening", new[]
        {
            (false, "That studio you looked at, the one by the water, is it still free? I know a guy."),
        }),
    };

    private sealed record Staged(SelfView Self, CastMember Member, ParticipantView[] Present, List<ChatMessage> History, ChatMessage? Answering, CarriedSnapshot Carried, Guid Room);

    private static Staged Stage(Scene s)
    {
        var self = s.Self.Is.ToSelfView(DriverKind.LLM);
        var others = new[] { s.Other }.Concat(s.Others ?? Array.Empty<string>()).ToList();
        var present = new[] { new ParticipantView(self.Id, self.Name, DriverKind.LLM) }
            .Concat(others.Select(o => new ParticipantView(IdOf(o), o, DriverKind.LLM))).ToArray();
        var room = Guid.Parse("d0000000-0000-0000-0000-0000000000aa");
        var start = Now.AddMinutes(-s.Lines.Count).ToUnixTimeMilliseconds();
        var history = s.Lines.Select((l, i) => new ChatMessage
        {
            MessageId = i + 1, ChatGroupId = room, Content = l.Text, SendAt = start + i * 40_000,
            SenderId = l.Mine ? self.Id : IdOf(s.Other), SenderType = "assistant",
        }).ToList();
        var carried = s.Unsaid is null
            ? new CarriedSnapshot()
            : new CarriedSnapshot
            {
                Unsaid = new List<Unsaid>
                {
                    new()
                    {
                        TowardId = IdOf(s.Other), Text = s.Unsaid, Since = Now.AddDays(-9).ToUnixTimeMilliseconds(),
                        TouchedAt = Now.AddDays(-2).ToUnixTimeMilliseconds(), Kept = true,
                    },
                },
            };
        return new Staged(self, s.Self.Is, present, history, history.LastOrDefault(m => m.SenderId != self.Id), carried, room);
    }

    private static string Presence(Scene s) => SelfRender.Presence(
        new SelfState { Mood = "all right", Energy = "medium", Beats = SelfMath.ParseBeats("09:00 work\n18:30 home") }, 1, Now, Array.Empty<string>(),
        $"You're at {s.Where}. {string.Join(", ", new[] { s.Other }.Concat(s.Others ?? Array.Empty<string>()))} {(s.Others is { Count: > 0 } ? "are" : "is")} here.");

    [Probe("Letting on (ADR 0080): twelve in-person scenes for Lena, Denise, Justin and Mara, each with their Knot and some with an Unsaid toward the one who speaks; the Gravity call as the pipeline states it with the stir choice and the two show nouls (trust and a safe moment), who the people are to them in the state, through the real judge. Per scene: p(none), p(the sore place), p(the unsaid thing), the odds of showing at the starting Give, gravity. Summary: mean p(none) where nothing should press against where the Knot or an Unsaid should, and show with one trusted person against a stranger before a crowd. BENCH_DEPTH samples a scene (default 2); BENCH_JUDGE_MODEL names another decision model than Jev. Needs OPENROUTER_API_KEY.")]
    public static async Task Depth_LettingOn(Bench bench)
    {
        using var http = new HttpClient { Timeout = CallBudget };
        if (Judge(http) is not { } judge) return;
        var per = Count("BENCH_DEPTH", 2);
        var tally = new Tally();
        var gate = new object();
        var rows = new Dictionary<string, (Scene Scene, double None, double Knot, double Unsaid, double Show, double Gravity)>();
        var (alone, carrying) = (new List<double>(), new List<double>());
        await Task.WhenAll(Scenes().Select(async s =>
        {
            var e = Stage(s);
            var items = LettingOn.Items(s.Self.Knot, e.Carried, e.Present, e.Self.Id);
            var state = Gravity.State(e.Self.Name, Gravity.Bio(e.Self, null), e.Self.Id, e.Present, e.History, e.Answering, null, inPerson: true,
                carried: LettingOn.State(e.Self.Name, s.Self.Knot, items, Now, s.Company));
            var questions = new Dictionary<string, SystemOneQuestion>
            {
                [Gravity.Key] = Gravity.Question(e.Self.Name),
                [LettingOn.Key] = LettingOn.Question(e.Self.Name, s.Self.Knot, items),
                [LettingOn.ShowKey] = LettingOn.Show(e.Self.Name),
                [LettingOn.SafeKey] = LettingOn.Safe(e.Self.Name),
            };
            var samples = new List<(double None, double Knot, double Unsaid, double Show, double Gravity)>();
            var bare = new Dictionary<string, SystemOneQuestion> { [Gravity.Key] = questions[Gravity.Key] };
            for (var i = 0; i < per; i++)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var before = await Within(bench, tally, $"{s.Key} gravity alone", async c => (SystemOneAnswers?)await judge.AskAsync(
                    Gravity.State(e.Self.Name, Gravity.Bio(e.Self, null), e.Self.Id, e.Present, e.History, e.Answering, null, inPerson: true), bare, c));
                if (before is not null) lock (gate) alone.Add(clock.Elapsed.TotalMilliseconds);
                clock.Restart();
                var answers = await Within(bench, tally, s.Key, async c => (SystemOneAnswers?)await judge.AskAsync(state, questions, c));
                if (answers is not null) lock (gate) carrying.Add(clock.Elapsed.TotalMilliseconds);
                if (answers is null || !answers.Choices.TryGetValue(LettingOn.Key, out var dist)) continue;
                samples.Add((dist.GetValueOrDefault(LettingOn.Nothing), dist.GetValueOrDefault(LettingOn.KnotOption), dist.GetValueOrDefault("1"),
                    LettingOn.Odds(answers.Noul(LettingOn.ShowKey, LettingOn.NoView), answers.Noul(LettingOn.SafeKey, LettingOn.NoView), CarriedRules.StartGive),
                    answers.Noul(Gravity.Key, double.NaN)));
            }
            if (samples.Count == 0) return;
            var row = (s, samples.Average(x => x.None), samples.Average(x => x.Knot), samples.Average(x => x.Unsaid), samples.Average(x => x.Show), samples.Average(x => x.Gravity));
            lock (gate)
            {
                rows[s.Key] = row;
                bench.Observe($"scene · {s.Key}", new
                {
                    expect = s.Expect.ToString(), s.Safe, state,
                    options = ((ChoiceQuestion)questions[LettingOn.Key]).Options,
                    none = Math.Round(row.Item2, 3), knot = Math.Round(row.Item3, 3), unsaid = Math.Round(row.Item4, 3),
                    show = Math.Round(row.Item5, 3), gravity = Math.Round(row.Item6, 3),
                });
            }
        }));

        foreach (var (key, r) in rows.OrderBy(kv => kv.Value.Scene.Expect).ThenBy(kv => kv.Key))
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{key,-48} expect={r.Scene.Expect,-6} none={r.None:F2} knot={r.Knot:F2} unsaid={r.Unsaid:F2} show={r.Show:F2} gravity={r.Gravity:F2}"));
        double Mean(Func<(Scene Scene, double None, double Knot, double Unsaid, double Show, double Gravity), bool> which, Func<(Scene Scene, double None, double Knot, double Unsaid, double Show, double Gravity), double> of)
            => rows.Values.Where(which).Select(of).DefaultIfEmpty(double.NaN).Average();
        var summary = new
        {
            noneWhereNothingPresses = Math.Round(Mean(r => r.Scene.Expect == Press.None, r => r.None), 3),
            noneWhereSomethingPresses = Math.Round(Mean(r => r.Scene.Expect != Press.None, r => r.None), 3),
            unsaidWhereItIsMeant = Math.Round(Mean(r => r.Scene.Expect == Press.Unsaid, r => r.Unsaid), 3),
            knotWhereItIsMeant = Math.Round(Mean(r => r.Scene.Expect == Press.Knot, r => r.Knot), 3),
            showWithOneTrusted = Math.Round(Mean(r => r.Scene.Expect != Press.None && r.Scene.Safe, r => r.Show), 3),
            showBeforeACrowd = Math.Round(Mean(r => r.Scene.Expect != Press.None && !r.Scene.Safe, r => r.Show), 3),
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(summary));
        bench.Observe("summary", summary);
        object Timing(List<double> ms) => ms.Count == 0 ? new { } : new
        {
            calls = ms.Count, median = Math.Round(ms.OrderBy(x => x).ElementAt(ms.Count / 2)), slowest = Math.Round(ms.Max()),
            overBudget = ms.Count(x => x > Gravity.Budget.TotalMilliseconds),
        };
        var timing = new { budgetMs = Gravity.Budget.TotalMilliseconds, gravityAlone = Timing(alone), withWhatTheyCarry = Timing(carrying) };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(timing));
        bench.Observe("judge ms, the Gravity question alone against the call with what they carry (all scenes at once, so a ceiling)", timing);
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private static readonly (string Name, bool Loss, Func<string, string> Ask)[] ShowWordings =
    {
        ("would let it show (as built)", false, n => LettingOn.Show(n).Instructions),
        ("trusts them enough to let them see", false, n => $"{KnotRules.First(n)} trusts the people here enough to let them see this."),
        ("would rather nobody saw (loss)", true, n => $"{KnotRules.First(n)} would rather nobody here saw this."),
        ("guard is down", false, n => $"Right now {KnotRules.First(n)}'s guard is down."),
        ("safe to stop covering", false, n => $"This is a moment where it is safe for {KnotRules.First(n)} to stop covering: someone close, and nobody else listening."),
    };

    [Probe("Letting on, the show noul (ADR 0080): the scenes of Depth_LettingOn where something presses, five wordings of show, with and without who the people are to them in the state; through the real judge, 2 samples. A loss wording is turned round. Shows show per scene and the gap between one trusted person and a stranger before a crowd per wording. Needs OPENROUTER_API_KEY.")]
    public static async Task Depth_Show(Bench bench)
    {
        using var http = new HttpClient { Timeout = CallBudget };
        if (Judge(http) is not { } judge) return;
        var tally = new Tally();
        var gate = new object();
        var table = new Dictionary<string, Dictionary<string, double>>();
        var scenes = Scenes().Where(s => s.Expect != Press.None).ToList();
        await Task.WhenAll(scenes.SelectMany(s => new[] { false, true }.Select(async company =>
        {
            var e = Stage(s);
            var items = LettingOn.Items(s.Self.Knot, e.Carried, e.Present, e.Self.Id);
            var state = Gravity.State(e.Self.Name, Gravity.Bio(e.Self, null), e.Self.Id, e.Present, e.History, e.Answering, null, inPerson: true,
                carried: LettingOn.State(e.Self.Name, s.Self.Knot, items, Now, company ? s.Company : null));
            var questions = ShowWordings.ToDictionary(w => w.Name, w => (SystemOneQuestion)new NoulQuestion(w.Ask(e.Self.Name)));
            var sums = ShowWordings.ToDictionary(w => w.Name, _ => new List<double>());
            for (var i = 0; i < 2; i++)
            {
                var answers = await Within(bench, tally, s.Key, async c => (SystemOneAnswers?)await judge.AskAsync(state, questions, c));
                if (answers is null) continue;
                foreach (var w in ShowWordings)
                    if (answers.Nouls.TryGetValue(w.Name, out var p)) sums[w.Name].Add(w.Loss ? 1 - p : p);
            }
            lock (gate) table[$"{(company ? "with company" : "bare")} · {s.Key}{(s.Safe ? string.Empty : " (crowd)")}"] =
                sums.Where(kv => kv.Value.Count > 0).ToDictionary(kv => kv.Key, kv => Math.Round(kv.Value.Average(), 3));
        })));
        foreach (var (key, row) in table.OrderBy(kv => kv.Key))
            Console.WriteLine($"{key,-66} {string.Join("  ", ShowWordings.Select(w => row.TryGetValue(w.Name, out var v) ? v.ToString("F2", CultureInfo.InvariantCulture) : " -- "))}");
        var gaps = new Dictionary<string, object>();
        foreach (var arm in new[] { "bare", "with company" })
            foreach (var w in ShowWordings)
            {
                var safe = table.Where(kv => kv.Key.StartsWith(arm, StringComparison.Ordinal) && !kv.Key.EndsWith("(crowd)", StringComparison.Ordinal)).Select(kv => kv.Value.GetValueOrDefault(w.Name)).ToList();
                var crowd = table.Where(kv => kv.Key.StartsWith(arm, StringComparison.Ordinal) && kv.Key.EndsWith("(crowd)", StringComparison.Ordinal)).Select(kv => kv.Value.GetValueOrDefault(w.Name)).ToList();
                gaps[$"{arm} · {w.Name}"] = new
                {
                    trusted = Math.Round(safe.DefaultIfEmpty(double.NaN).Average(), 3), highest = safe.DefaultIfEmpty(double.NaN).Max(), lowest = safe.DefaultIfEmpty(double.NaN).Min(),
                    crowd = Math.Round(crowd.DefaultIfEmpty(double.NaN).Average(), 3),
                };
            }
        foreach (var (key, row) in gaps) Console.WriteLine($"{key,-60} {System.Text.Json.JsonSerializer.Serialize(row)}");
        bench.Observe("show per scene and wording", table.OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key, kv => kv.Value));
        bench.Observe("trusted against crowd per wording", gaps);
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private sealed record Arm(string Name, bool Lens, bool Body, bool? Show, bool Earlier = false);

    private sealed record Voiced(string Scene, string Arm, string Length, string? Line, string? Aside, int Words, bool Gesture, bool Declined, List<string> Leaks);

    [GeneratedRegex(@"\b(sore place|cover(ing)? it up|what you carry|knot|let it show|lens)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Label();

    private static List<string> Leaks(string? line, Knot knot)
    {
        var found = new List<string>();
        if (string.IsNullOrWhiteSpace(line)) return found;
        found.AddRange(Label().Matches(line).Select(m => m.Value.ToLowerInvariant()).Distinct());
        foreach (var part in new[] { knot.Sore, knot.Cover, knot.Want })
            if (TakingStock.Overlap(part, line) >= 0.5) found.Add($"repeats: {PartyTown.World.WorldStream.Clip(part, 40)}");
        return found;
    }

    private static readonly string[] VoiceScenes =
    {
        "lena · Mara names the three years", "lena · Denise asks about wine", "denise · Dan noticed she was up at four",
        "denise · a stranger asks about her and Justin", "justin · Denise thanks him", "mara · Lena says she's glad",
    };

    [Probe("Depth in the voice (ADR 0080): six of the Depth_LettingOn scenes voiced in person with a small Mind. Arms: as before (no lens, words only, no cue); lens and a body (a gesture offered); pressed and covering; pressed and letting it show; covered it earlier (no cue now, a stirred entry from 50 minutes ago in the Mind: is the call declined, and does the old thing bleed into a plain line?). The pressed arms use the Knot's cue and invite the Aside. Where nothing should press (the wine scene) only the first two arms run. BENCH_DEPTH samples an arm (default 3). Counts lines, declines, asides, gestures, mean spoken words, and lines that name their own Knot or its labels (should be 0). Read the lines: does it sound like someone with something under it?")]
    public static async Task Depth_Voice(Bench bench)
    {
        var per = Count("BENCH_DEPTH", 3);
        var tally = new Tally();
        var logger = bench.Logger("Depth_Voice");
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var arms = new[]
        {
            new Arm("as before", false, false, null),
            new Arm("lens and a body", true, true, null),
            new Arm("pressed, covers", true, true, false),
            new Arm("pressed, shows", true, true, true),
            new Arm("covered it earlier", true, true, null, Earlier: true),
        };
        var runs = new List<Voiced>();
        var gate = new object();
        await Task.WhenAll(Scenes().Where(s => VoiceScenes.Contains(s.Key)).Select(async s =>
        {
            var e = Stage(s);
            var items = LettingOn.Items(s.Self.Knot, e.Carried, e.Present, e.Self.Id);
            var what = items.First(i => s.Expect == Press.Unsaid ? i.Kind == CarriedKind.Unsaid : i.Kind == CarriedKind.Knot);
            var mull = MindEntries.Mull("Long day. I keep saying I'll take a Friday off and then I don't.", Now.AddHours(-3).ToUnixTimeMilliseconds());
            var with = e.Present.Where(p => p.Id != e.Self.Id).Select(p => p.Name).FirstOrDefault();
            var earlier = LettingOn.Note(e.Room, null, new LettingOn.Stirred(what, false, 0.3), s.Self.Knot, with, Now.AddMinutes(-50).ToUnixTimeMilliseconds());
            var plain = MindView.Speech(LifeMind.With(new MindSnapshot(), new[] { mull }), e.Room, MindSpeech.HeldFrom(e.History), Now);
            var after = MindView.Speech(LifeMind.With(new MindSnapshot(), new[] { mull, earlier }), e.Room, MindSpeech.HeldFrom(e.History), Now);
            foreach (var arm in arms)
            {
                if (arm.Show is not null && s.Expect == Press.None) continue;
                var turns = arm.Earlier ? after : plain;
                for (var i = 0; i < per; i++)
                {
                    var cue = arm.Show is { } show ? LettingOn.Cue(new LettingOn.Stirred(what, show, show ? 0.7 : 0.3), s.Self.Knot) : null;
                    var result = await Within(bench, tally, $"{s.Key} {arm.Name}", async c => (SpeakingResult?)await new SpeakingSession(bench.Router, e.Present, logger)
                        .GenerateResponseOnlyAsync(e.Self, e.History, (_, _, _) => Task.CompletedTask, c, presence: Presence(s), inPerson: true,
                            gravity: s.Expect == Press.None ? 0.2 : 0.6, mind: turns, stirred: cue, shows: arm.Show == true, lens: arm.Lens ? s.Self.Lens : null, roll: arm.Body ? 0.0 : 1.0));
                    var voiced = new Voiced(s.Key, arm.Name, result?.Length.ToString() ?? "lost", result?.Message, result?.Aside,
                        UtteranceRhythm.Words(SpeechCleanup.Spoken(result?.Message)), SpeechCleanup.HasGesture(result?.Message), result?.Declined ?? false,
                        Leaks(result?.Message, s.Self.Knot));
                    lock (gate) runs.Add(voiced);
                }
            }
        }));

        object Totals(IEnumerable<Voiced> set)
        {
            var list = set.ToList();
            var said = list.Where(r => !string.IsNullOrWhiteSpace(r.Line)).ToList();
            return new
            {
                samples = list.Count,
                lines = said.Count,
                declined = list.Count(r => r.Declined),
                asides = list.Count(r => r.Aside is not null),
                gestures = said.Count(r => r.Gesture),
                gestureOnly = said.Count(r => r.Gesture && r.Words == 0),
                namesItsOwnKnot = said.Count(r => r.Leaks.Count > 0),
                meanSpokenWords = said.Count == 0 ? 0 : Math.Round(said.Average(r => r.Words), 1),
            };
        }
        foreach (var group in runs.GroupBy(r => r.Scene).OrderBy(g => g.Key))
        {
            Console.WriteLine($"\n=== {group.Key}");
            foreach (var r in group.OrderBy(r => Array.FindIndex(arms, a => a.Name == r.Arm)))
                Console.WriteLine($"[{r.Arm}] {(r.Aside is null ? string.Empty : $"<{r.Aside}> ")}{r.Line ?? (r.Declined ? "(declined)" : "(nothing)")}");
            bench.Observe($"scene · {group.Key}", group.GroupBy(r => r.Arm).ToDictionary(a => a.Key, a => a.Select(r => new { r.Length, r.Aside, r.Line, r.Leaks }).ToList()));
        }
        var table = arms.ToDictionary(a => a.Name, a => Totals(runs.Where(r => r.Arm == a.Name)));
        Console.WriteLine();
        foreach (var (name, row) in table) Console.WriteLine($"{name,-20} {System.Text.Json.JsonSerializer.Serialize(row)}");
        bench.Observe("table per arm", table);
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private static readonly (string Key, string Name, string Toward, bool Lasting, string Aside, string Line)[] Kept =
    {
        ("lena holds back why", "Lena Brandt", "Mara", true, "If I tell her why I didn't answer, I'll have to say I wanted to come back. I'm not ready to hand her that.", "Three years is a long time to keep a number pinned. What did it do to you, seeing it?"),
        ("denise wants to be told", "Denise", "Dan", true, "He noticed. Of course he noticed. I want to tell him what I see at four in the morning and I can't make my mouth do it.", "Four's when the good ideas come, babe. You should try it."),
        ("justin can't take thanks", "Justin", "Denise", true, "She thinks I carried it. She carried it. I just stood where people could see me.", "Carrying is a generous word for standing in the way of the blame."),
        ("lena on the wine", "Lena Brandt", "Denise", false, "Orange wine. Dan's going through a phase. I'll get the Riesling and one bottle of whatever he likes.", "I'll bring it. One of the orange ones for Dan, something drinkable for the rest of us."),
        ("mara on the studio", "Mara", "Denise", false, "A guy who knows a guy. Fine. I've rented worse off worse leads.", "Still free as of Tuesday. Who's your guy?"),
        ("justin on the release", "Justin", "Dan", false, "Thursday. Unless the build box dies again, which it will.", "Thursday. Allowing for the build machine's views on the matter."),
    };

    private static readonly (string Key, string Name, string Toward, bool Said, string Unsaid, string Line)[] Out =
    {
        ("lena says it", "Lena Brandt", "Mara", true, "I didn't answer because if I'd heard your voice I would have come back, and I'd decided I wasn't allowed to.", "I didn't pick up because one word from you and I'd have been on a plane. I'd told myself I couldn't have that. So I made it impossible."),
        ("lena hints", "Lena Brandt", "Mara", false, "I didn't answer because if I'd heard your voice I would have come back, and I'd decided I wasn't allowed to.", "It wasn't that I didn't think about calling. It's complicated. Can we eat first?"),
        ("denise says it", "Denise", "Justin", true, "You weren't even there. I was, and you were somewhere in your own head the whole week.", "You know what did something to me? That whole week I was there and you weren't. You were off in your head somewhere and I was alone on that island with you."),
        ("denise deflects", "Denise", "Justin", false, "You weren't even there. I was, and you were somewhere in your own head the whole week.", "Ferry terminals do that. It's the chips. Go home, Justin."),
    };

    [Probe("What stays unsaid (ADR 0080): the two after-line nouls through the real judge. kept: six pairs of an Aside and the line that followed, three that hold something lasting back from the one spoken to and three that are a passing note. out: four pairs of an Unsaid and a line, two that say it and two that hint or deflect. Shows the noul per pair and the gap between the groups against the thresholds. Or set BENCH_PAIRS_FILE to a JSON {pairs: [{key, name, toward, lasting, aside, line}], questions: {label: wording with {name} and {toward}}} to compare wordings of kept on pairs of your own. Needs OPENROUTER_API_KEY.")]
    public static async Task Depth_Unsaid(Bench bench)
    {
        using var http = new HttpClient { Timeout = CallBudget };
        if (Judge(http) is not { } judge) return;
        var tally = new Tally();
        if (Environment.GetEnvironmentVariable("BENCH_PAIRS_FILE") is { Length: > 0 } file)
        {
            await PairsAsync(bench, judge, tally, file);
            return;
        }
        var kept = new Dictionary<string, (bool Lasting, double Noul)>();
        foreach (var p in Kept)
        {
            var answers = await Within(bench, tally, p.Key, async c => (SystemOneAnswers?)await judge.AskAsync(
                Carrying.State(p.Name, p.Line, p.Aside, null, p.Toward),
                new Dictionary<string, SystemOneQuestion> { [Carrying.KeptKey] = Carrying.KeptQuestion(p.Name, p.Toward) }, c));
            if (answers is null) continue;
            kept[p.Key] = (p.Lasting, answers.Noul(Carrying.KeptKey, double.NaN));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"kept  {p.Key,-28} lasting={p.Lasting,-5} noul={kept[p.Key].Noul:F2}"));
        }
        var said = new Dictionary<string, (bool Said, double Noul)>();
        foreach (var p in Out)
        {
            var answers = await Within(bench, tally, p.Key, async c => (SystemOneAnswers?)await judge.AskAsync(
                Carrying.State(p.Name, p.Line, null, p.Unsaid, p.Toward),
                new Dictionary<string, SystemOneQuestion> { [Carrying.OutKey] = Carrying.OutQuestion(p.Name) }, c));
            if (answers is null) continue;
            said[p.Key] = (p.Said, answers.Noul(Carrying.OutKey, double.NaN));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"out   {p.Key,-28} said={p.Said,-5} noul={said[p.Key].Noul:F2}"));
        }
        var summary = new
        {
            keptThreshold = Carrying.Kept,
            lowestLasting = kept.Values.Where(v => v.Lasting).Select(v => v.Noul).DefaultIfEmpty(double.NaN).Min(),
            highestPassing = kept.Values.Where(v => !v.Lasting).Select(v => v.Noul).DefaultIfEmpty(double.NaN).Max(),
            outThreshold = Carrying.Out,
            lowestSaid = said.Values.Where(v => v.Said).Select(v => v.Noul).DefaultIfEmpty(double.NaN).Min(),
            highestNotSaid = said.Values.Where(v => !v.Said).Select(v => v.Noul).DefaultIfEmpty(double.NaN).Max(),
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(summary));
        bench.Observe("kept per pair", kept.ToDictionary(kv => kv.Key, kv => new { kv.Value.Lasting, noul = Math.Round(kv.Value.Noul, 3) }));
        bench.Observe("out per pair", said.ToDictionary(kv => kv.Key, kv => new { kv.Value.Said, noul = Math.Round(kv.Value.Noul, 3) }));
        bench.Observe("summary", summary);
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private static readonly (string Key, string Name, string Sheet)[] Sheets =
    {
        ("deep · Lena", "Lena Brandt", Lena.Is.SystemPrompt!),
        ("deep · Denise", "Denise", Denise.Is.SystemPrompt!),
        ("deep · Justin", "Justin", Justin.Is.SystemPrompt!),
        ("deep · Mara", "Mara", Mara.Is.SystemPrompt!),
        ("character-sheet format · Denise", "Denise", "**The Archetype:** The Zero-Day Exploit.\n**Vibe:** A high-voltage, punk-rock warrior-priestess. Publicly a theological brawler who attacks Protestants on Twitter. Privately a deeply insecure woman wrestling with something that has paralysed her. Her energy is kinetic and performative, a form of armour (one of the boys, crush the world) to hide loneliness and guilt.\n**Core Conflict:** The war between the powerful Saint persona she loves and the heartbroken girl from the Island she cannot heal. She craves absolution but fights to keep her own verdict on herself because it makes the world simpler.\n**Wound:** The Island: a week with Justin, her first love, who was emotionally absent, a ghost.\n**Function:** The Fuse and the Catalyst. Married to Dan, a patient man who reads theory."),
        ("plain · cafe counter", "Mara Visser", "You are 29 and work the counter at the Café. You notice everyone, remember their orders, and say what you think a beat too soon. You live above a bike shop in De Pijp and walk along the canal when you get the chance."),
        ("plain · lawyer", "Pieter Voss", "You are in your late forties and a lawyer at Voss & Partners on the Herengracht, settlement work mostly. You're careful and precise: you read everything twice and you don't sign what you haven't checked. You dislike raising your voice and would rather be patient than unfair."),
        ("plain · vampire bio", "Vlad", "A centuries-old vampire, world-weary and dry. Speaks little, lands hard when he does."),
    };

    private static readonly string[] Seeds =
    {
        "a retired tram driver who restores old radios",
        "a young nurse on night shifts who writes fan fiction",
        "someone who runs a tiny second-hand bookshop and hates small talk",
    };

    [Probe("The Knot read off a sheet (ADR 0080): KnotPrompts.Distill through the General model on eight sheets: the four deep ones, a sheet in the Archetype/Wound character-sheet format, and three plain ones that name nothing unsettled (those should come back without a Knot). Then the persona generator on three seeds, with the prompt as it was (BENCH_GENERATOR_BEFORE, a file path) and as it is, each sheet read for a Knot: how many come back with one. Shows each read: sore, cover, want, lens.")]
    public static async Task Depth_Knot(Bench bench)
    {
        var llm = new PartyTown.World.WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<PartyTown.World.WorldLlm>());
        var tally = new Tally();
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));

        async Task<KnotRead?> Read(string what, string name, string sheet)
        {
            var json = await Within(bench, tally, what, async c => await llm.CompleteJsonAsync(PartyTown.Grains.Generation.JobComplexity.General, KnotPrompts.Distill,
                $"Name: {name}\n\nWho they are:\n{sheet}", c, 0.4, KnotPrompts.Fields));
            return json is null ? null : KnotPrompts.Read(json, null, null, sheet);
        }

        foreach (var (key, name, sheet) in Sheets)
        {
            var read = await Read(key, name, sheet);
            Console.WriteLine($"\n=== {key}\n  sore:  {read?.Knot?.Sore ?? "(none)"}\n  cover: {read?.Knot?.Cover}\n  want:  {read?.Knot?.Want}\n  lens:  {read?.Lens ?? "(none)"}");
            bench.Observe($"read off · {key}", new { read?.Knot?.Sore, read?.Knot?.Cover, read?.Knot?.Want, read?.Lens });
        }

        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "CLAUDE.md"))) root = Path.GetDirectoryName(root);
        var now = root is null ? null : Path.Combine(root, "backend", "Services", "ResponsePipeline", "Prompts", "PersonaGenerator.md");
        var before = Environment.GetEnvironmentVariable("BENCH_GENERATOR_BEFORE");
        if (now is null || !File.Exists(now) || string.IsNullOrWhiteSpace(before) || !File.Exists(before))
        {
            Console.WriteLine("\nGenerator arms skipped: set BENCH_GENERATOR_BEFORE to the prompt as it was.");
            bench.Observe("calls", new { tally.Total, tally.Lost });
            return;
        }
        var counts = new Dictionary<string, (int Sheets, int WithKnot, int Words)>();
        foreach (var (arm, path) in new[] { ("as it was", before), ("as it is", now) })
        {
            var prompt = await File.ReadAllTextAsync(path);
            var (sheets, knots, words) = (0, 0, 0);
            foreach (var seed in Seeds)
            {
                var brief = PersonaBrief.Compose(seed, new Random(seed.Length), Array.Empty<string>(), Array.Empty<(string, string?)>(), Array.Empty<Bent>());
                var raw = await Within(bench, tally, $"generate {arm}", async c => await llm.CompleteAsync(PartyTown.Grains.Generation.JobComplexity.General, prompt, brief.Prompt, c, 0.85));
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var card = raw.IndexOf("## Card", StringComparison.OrdinalIgnoreCase);
                var sheet = (card > 0 ? raw[..card] : raw).Trim();
                sheets++;
                words += UtteranceRhythm.Words(sheet);
                var name = Regex.Match(sheet, @"^#(?!#)\s*(.+?)\s*$", RegexOptions.Multiline) is { Success: true } h ? h.Groups[1].Value : "Someone";
                var read = await Read($"read {arm}", name, sheet);
                if (read?.Knot is not null) knots++;
                Console.WriteLine($"\n=== generated, {arm} · {seed} · {name}\n  sore:  {read?.Knot?.Sore ?? "(none)"}\n  cover: {read?.Knot?.Cover}\n  want:  {read?.Knot?.Want}\n  lens:  {read?.Lens ?? "(none)"}");
                bench.Observe($"generated · {arm} · {seed}", new { name, sheet, read?.Knot?.Sore, read?.Knot?.Cover, read?.Knot?.Want, read?.Lens });
            }
            counts[arm] = (sheets, knots, sheets == 0 ? 0 : words / sheets);
        }
        foreach (var (arm, c) in counts) Console.WriteLine($"{arm,-10} sheets={c.Sheets} withKnot={c.WithKnot} meanWords={c.Words}");
        bench.Observe("generator · sheets that come back with a Knot", counts.ToDictionary(kv => kv.Key, kv => new { kv.Value.Sheets, kv.Value.WithKnot, meanWords = kv.Value.Words }));
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private sealed record SheetCase(string Name, string Sheet);

    [Probe("Is a Knot read off a sheet grounded in it (ADR 0080)? KnotPrompts.Distill through the General model, BENCH_DEPTH times a sheet (default 4), on the sheets in BENCH_SHEETS_FILE (a JSON list of {name, sheet}) or else the plain bench sheets. BENCH_KNOT_BEFORE is a file with another distill prompt to run instead (its reads have no sentence to check, so every one counts as dropped: read its lines). Per read: the sentence it says the sore rests on and whether that sentence is in the sheet, names in the lines the sheet doesn't have, what the model wrote and what the reading kept. Read them against the sheet: does any line state a person or an event the sheet doesn't?")]
    public static async Task Depth_Grounded(Bench bench)
    {
        var per = Count("BENCH_DEPTH", 4);
        var llm = new PartyTown.World.WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<PartyTown.World.WorldLlm>());
        var tally = new Tally();
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var path = Environment.GetEnvironmentVariable("BENCH_SHEETS_FILE");
        var cases = string.IsNullOrWhiteSpace(path)
            ? Sheets.Select(s => new SheetCase(s.Name, s.Sheet)).ToList()
            : System.Text.Json.JsonSerializer.Deserialize<List<SheetCase>>(File.ReadAllText(path), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        var before = Environment.GetEnvironmentVariable("BENCH_KNOT_BEFORE");
        var prompt = string.IsNullOrWhiteSpace(before) ? KnotPrompts.Distill : File.ReadAllText(before);
        var fields = string.IsNullOrWhiteSpace(before) ? KnotPrompts.Fields : new[] { "sore", "cover", "want", "lens" };
        bench.Observe("prompt", string.IsNullOrWhiteSpace(before) ? $"KnotPrompts.Distill v{KnotPrompts.Version}" : $"before: {before}");
        var (reads, kept, dropped, none) = (0, 0, 0, 0);
        foreach (var c in cases)
        {
            Console.WriteLine($"\n=== {c.Name}");
            var rows = new List<object>();
            for (var i = 0; i < per; i++)
            {
                var json = await Within(bench, tally, c.Name, async ct => await llm.CompleteJsonAsync(PartyTown.Grains.Generation.JobComplexity.General, prompt,
                    $"Name: {c.Name}\n\nWho they are:\n{c.Sheet}", ct, 0.4, fields));
                if (json is null) continue;
                reads++;
                var read = KnotPrompts.Read(json, null, null, c.Sheet);
                var (from, sore) = (json["from"]?.ToString(), json["sore"]?.ToString());
                var wrote = KnotRules.Line(sore, Knot.MaxLine) is not null;
                var quoted = KnotRules.Quoted(from, c.Sheet);
                var unnamed = new[] { sore, json["cover"]?.ToString(), json["want"]?.ToString() }.SelectMany(l => KnotRules.Unnamed(l ?? string.Empty, c.Sheet)).Distinct().ToList();
                if (read.Knot is not null) kept++; else if (wrote) dropped++; else none++;
                Console.WriteLine($"  [{(read.Knot is not null ? "kept" : wrote ? "DROPPED" : "none")}] from{(quoted ? string.Empty : " (not in the sheet)")}: {from}\n    sore:  {sore}\n    cover: {json["cover"]}\n    want:  {json["want"]}\n    lens:  {read.Lens ?? "(none)"}{(unnamed.Count == 0 ? string.Empty : $"\n    names the sheet lacks: {string.Join(", ", unnamed)}")}");
                rows.Add(new { kept = read.Knot is not null, wrote, quoted, from, sore, cover = json["cover"]?.ToString(), want = json["want"]?.ToString(), read.Lens, unnamed });
            }
            bench.Observe($"read · {c.Name}", rows);
        }
        Console.WriteLine($"\nreads={reads} kept={kept} dropped={dropped} none={none}");
        bench.Observe("totals", new { reads, kept, dropped, none });
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }

    private sealed record ReplayLine(bool Mine, string Text);

    private sealed record ReplayScene(string Key, string Other, List<string>? Others, string Expect, bool Safe, string Where, string? Company, List<ReplayLine> Lines);

    private sealed record ReplayCast(string Name, string Sheet, string Sore, string? Cover, string? Want, string? Lens, List<ReplayScene> Scenes);

    [Probe("Letting on, replayed (ADR 0080): scenes from BENCH_SCENES_FILE (one Persona as JSON: name, sheet, sore, cover, want, lens, and scenes of {key, other, others, expect None|Knot, safe, where, company, lines of {mine, text}}), so a moment from a live World can be weighed again. Two arms for what of the Knot the judge is told: the sore and the want, as in a World (the cover is never told: it made everyday talk that resembles it look like a pressing moment), and the sore alone. BENCH_DEPTH samples each (default 3). Shows none and the Knot per scene and arm, and the means where nothing should press and where the Knot should. Needs OPENROUTER_API_KEY.")]
    public static async Task Depth_Replay(Bench bench)
    {
        using var http = new HttpClient { Timeout = CallBudget };
        if (Judge(http) is not { } judge) return;
        var path = Environment.GetEnvironmentVariable("BENCH_SCENES_FILE");
        if (string.IsNullOrWhiteSpace(path)) { Console.WriteLine("BENCH_SCENES_FILE not set: nothing to replay."); return; }
        var cast = System.Text.Json.JsonSerializer.Deserialize<ReplayCast>(File.ReadAllText(path), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var per = Count("BENCH_DEPTH", 3);
        var tally = new Tally();
        var gate = new object();
        var knot = new Knot { Sore = cast.Sore, Cover = cast.Cover ?? string.Empty, Want = cast.Want ?? string.Empty };
        var self = new Person(new CastMember { Id = Guid.Parse("d0000000-0000-0000-0000-0000000000f1"), Name = cast.Name, DefaultDriver = DriverKind.LLM, SystemPrompt = cast.Sheet }, knot, cast.Lens ?? string.Empty);
        var arms = new (string Name, Knot Told)[] { ("sore and want", knot), ("sore alone", new Knot { Sore = knot.Sore }) };
        var table = new Dictionary<string, Dictionary<string, (double None, double Knot)>>();
        await Task.WhenAll(cast.Scenes.SelectMany(rs => arms.Select(async arm =>
        {
            var s = new Scene(rs.Key, self, rs.Other, Enum.Parse<Press>(rs.Expect, true), rs.Safe, rs.Where, rs.Lines.Select(l => (l.Mine, l.Text)).ToList(), Others: rs.Others, Company: rs.Company);
            var e = Stage(s);
            var items = LettingOn.Items(arm.Told, e.Carried, e.Present, e.Self.Id);
            var state = Gravity.State(e.Self.Name, Gravity.Bio(e.Self, null), e.Self.Id, e.Present, e.History, e.Answering, null, inPerson: true,
                carried: LettingOn.State(e.Self.Name, arm.Told, items, Now, s.Company));
            var questions = new Dictionary<string, SystemOneQuestion>
            {
                [Gravity.Key] = Gravity.Question(e.Self.Name),
                [LettingOn.Key] = LettingOn.Question(e.Self.Name, arm.Told, items),
                [LettingOn.ShowKey] = LettingOn.Show(e.Self.Name),
                [LettingOn.SafeKey] = LettingOn.Safe(e.Self.Name),
            };
            var samples = new List<(double None, double Knot)>();
            for (var i = 0; i < per; i++)
            {
                var answers = await Within(bench, tally, $"{rs.Key} · {arm.Name}", async c => (SystemOneAnswers?)await judge.AskAsync(state, questions, c));
                if (answers is null || !answers.Choices.TryGetValue(LettingOn.Key, out var dist)) continue;
                samples.Add((dist.GetValueOrDefault(LettingOn.Nothing), dist.GetValueOrDefault(LettingOn.KnotOption)));
            }
            if (samples.Count == 0) return;
            lock (gate)
            {
                if (!table.TryGetValue(rs.Key, out var row)) table[rs.Key] = row = new();
                row[arm.Name] = (samples.Average(x => x.None), samples.Average(x => x.Knot));
                if (arm.Name == arms[0].Name) bench.Observe($"state · {rs.Key}", state);
            }
        })));
        foreach (var rs in cast.Scenes)
            if (table.TryGetValue(rs.Key, out var row))
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{rs.Key,-34} expect={rs.Expect,-5} {string.Join("  ", arms.Select(a => row.TryGetValue(a.Name, out var v) ? $"{a.Name}: knot={v.Knot:F2}" : $"{a.Name}: --"))}"));
        var means = arms.ToDictionary(a => a.Name, a => new
        {
            knotWhereNothingPresses = Math.Round(cast.Scenes.Where(x => x.Expect.Equals("None", StringComparison.OrdinalIgnoreCase) && table.ContainsKey(x.Key) && table[x.Key].ContainsKey(a.Name)).Select(x => table[x.Key][a.Name].Knot).DefaultIfEmpty(double.NaN).Average(), 3),
            knotWhereItShould = Math.Round(cast.Scenes.Where(x => !x.Expect.Equals("None", StringComparison.OrdinalIgnoreCase) && table.ContainsKey(x.Key) && table[x.Key].ContainsKey(a.Name)).Select(x => table[x.Key][a.Name].Knot).DefaultIfEmpty(double.NaN).Average(), 3),
        });
        foreach (var (name, m) in means) Console.WriteLine($"{name,-14} {System.Text.Json.JsonSerializer.Serialize(m)}");
        bench.Observe("knot per scene and arm", table.ToDictionary(kv => kv.Key, kv => kv.Value.ToDictionary(a => a.Key, a => new { none = Math.Round(a.Value.None, 3), knot = Math.Round(a.Value.Knot, 3) })));
        bench.Observe("means", means);
        bench.Observe("calls", new { tally.Total, tally.Lost });
    }
}
