using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Reflex;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static class ReflexDeferProbes
{
    private const int Samples = 8;
    private const double ChoiceTemperature = 0.8;
    private static readonly TimeSpan CallBudget = TimeSpan.FromSeconds(30);
    private static readonly string[] Keys = { ReflexOptions.Now, ReflexOptions.Brief, ReflexOptions.Soon, ReflexOptions.Leave };
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 30, 0, TimeSpan.FromHours(1));

    private sealed record Scene(
        string Key, string Name, string Bio, string Doing, string Mood, Bond Bond, double Impulsivity, double Chattiness,
        string From, string Text, string[] Context, string Upshot);

    private const string OtherUpshot = "I'll stop waiting for money from people who already said no.";

    private static readonly Scene[] Scenes =
    {
        Mara("mara from dan, plain thread", "working on the mould at the studio"),
        Mara("mara from dan, her beat", "Starts at the studio, sorting scrap steel and clearing the bench"),
        Mara("mara from dan, her whole day as one beat", MaraDay),
        new("dan from mara, thread of put-offs", "Dan",
            "Dan, 35, is a philosopher in Amsterdam who teaches part-time at the university. Tall and broad, soft-spoken, with a neat dark beard, wire glasses, corduroy jackets with books in the pockets and a pencil he forgets he's holding.",
            "preparing tomorrow's seminar at home", "steady", new Bond(80, 0.5, 1), 0.2, 0.45,
            "Mara", "Denise heeft mijn fiets nog steeds in gijzeling 😤 Heb jij haar al eens zien regelen?",
            new[]
            {
                "Dan: Ja, de kroeg check ik zo, beloofd. Die trui gaat zeker mee 🙂",
                "Mara: Top, die trui is al half van jou 🙂",
                "Dan: Sorry, ik ben er nog niet aan toe gekomen. Straks antwoord ik je echt, ook over Joris 🙂",
                "Mara: Geen stress, ik heb toch de herring nog niet eens binnen 😂 Joris kan wachten tot je een kop koffie op hebt.",
                "Dan: Dank je, Mara. Ik wil Joris niet beantwoorden voordat ik er echt over heb nagedacht, dus ik kom er vanavond op terug, echt 🙂",
            },
            "I'll stop answering the people I love with stalling and busyness, and I'll say plainly what I think when they ask me something real."),
        new("vlad from pieter, an owed look", "Vlad",
            "Vlad keeps the Sterrenwacht, the attic observatory in central Amsterdam, and coaches software teams in its deep chairs for free. Tall, gaunt and very pale, with black hair swept back, a long dark coat and old-fashioned manners. Nobody in town knows how old he is.",
            "tidying the telescope room at the Sterrenwacht", "hoarse", new Bond(40, 0.3, 5), 0.2, 0.35,
            "Pieter Voss", "Vlad, you said you'd look over my retro notes. Any chance today?",
            Array.Empty<string>(),
            "I'm done letting \"later\" stand in for a promise I've already made."),
        new("vlad from pieter, small talk", "Vlad",
            "Vlad keeps the Sterrenwacht, the attic observatory in central Amsterdam, and coaches software teams in its deep chairs for free. Tall, gaunt and very pale, with black hair swept back, a long dark coat and old-fashioned manners. Nobody in town knows how old he is.",
            "tidying the telescope room at the Sterrenwacht", "hoarse", new Bond(40, 0.3, 5), 0.2, 0.35,
            "Pieter Voss", "Did you catch the clouds breaking around midnight? Thought of your telescope.",
            Array.Empty<string>(),
            "I'm done letting \"later\" stand in for a promise I've already made."),
    };

    private const string MaraDay = "Wakes up sore in the back, Lena already up and making coffee. 08:10 Checks the bank app again, Bushwick transfer still pending. 08:30 Takes the ferry across to Noord, a cold crossing but on time. 09:00 Starts at the studio, sorting scrap steel and clearing the bench. 11:30 Calls the plumber's office, leaves a message about the fee. 13:00 Eats a sandwich standing up by the window. 15:00 Dana comes by the shipyard studio to look around, done. 16:15 Cass's message is still unanswered on the phone; Mara types a reply about the space. 17:00 Locks up and rides the ferry back. 19:30 Eats dinner with Lena and goes to bed early again.";

    private static Scene Mara(string key, string doing) => new(key, "Mara",
        "Mara, 42, is an American sculptor and painter from Pittsburgh who lives in Amsterdam with her partner Lena. Broad-shouldered with strong forearms, a dark curly crop and old work clothes covered in paint, usually with an unlit cigarette in the corner of her mouth.",
        doing, "tired", new Bond(80, 0.5, 2), 0.85, 0.7,
        "Dan", "Hoe gaat het nu met je rug? En is het gelukt met Denise en de fiets?",
        new[]
        {
            "Mara: Denise heeft mijn fiets nog steeds in gijzeling 😤 Heb jij haar al eens zien regelen?",
            "Dan: Denise en fietsen, daar heb ik nog niets van gezien.",
            "Mara: Ik sta hier met een rugje dat op slot zit, dus ik ga niks forceren.",
        },
        "I'll stop saying I'll get back to people and then letting it slide under the work.");

    private sealed record Arm(string Key, Func<Scene, string?> Upshot);

    private static readonly Arm[] Arms =
    {
        new("none", _ => null),
        new("own", s => s.Upshot),
        new("other", _ => OtherUpshot),
    };

    private static Dictionary<string, string?> Wording(string variant, string name, string from) => variant switch
    {
        "plain" => new Dictionary<string, string?>
        {
            [ReflexOptions.Now] = $"{name} answers {from} right away",
            [ReflexOptions.Brief] = $"{name} sends one quick line that they saw it, and answers properly later",
            [ReflexOptions.Soon] = $"{name} finishes what they're doing first, then answers",
            [ReflexOptions.Leave] = $"{name} leaves it unanswered for now",
        },
        "named" => new Dictionary<string, string?>
        {
            [ReflexOptions.Now] = $"{name} answers {from} right away, dropping what they're doing",
            [ReflexOptions.Brief] = $"{name} sends one quick line that they saw it and will get back to {from} later",
            [ReflexOptions.Soon] = $"{name} finishes what they're doing first, then answers",
            [ReflexOptions.Leave] = $"{name} leaves it unanswered for now",
        },
        _ => ReflexWeighing.Options(new Percept(PerceptKind.Direct, Guid.Empty, from, false), name).ToDictionary(kv => kv.Key, kv => kv.Value),
    };

    private static Sense SenseOf(Scene s, double load, string? upshot, string told, bool idle)
    {
        var self = upshot is null ? null : new SelfState { Upshot = upshot, StockNotesAt = Now.AddHours(-2).ToUnixTimeMilliseconds() };
        var line = told switch
        {
            "came" when upshot is not null => $"{s.Name} last stopped to think things over 2 h ago and came away with: \"{upshot}\"",
            "late" => null,
            _ => TakingStock.Told(self, s.Name, Now),
        };
        return new Sense(s.Name, s.Bio, idle ? null : s.Doing, s.Mood, load, 0.8, s.Bond, Array.Empty<string>(), null, line);
    }

    private static string StateOf(Percept percept, Sense sense, string told, string? upshot)
    {
        var state = ReflexWeighing.State(percept, sense);
        if (told != "late" || upshot is null) return state;
        var self = new SelfState { Upshot = upshot, StockNotesAt = Now.AddHours(-2).ToUnixTimeMilliseconds() };
        var at = state.IndexOf("What just happened:", StringComparison.Ordinal);
        return state.Insert(at, $"{TakingStock.Told(self, sense.Name, Now)}\n");
    }

    private static Percept PerceptOf(Scene s) => new(PerceptKind.Direct, Guid.NewGuid(), s.From, false, s.Text, Guid.NewGuid(), Context: s.Context);

    [Probe("Reflex on a Persona-to-Persona DM (taking stock, ADR 0069): three real production threads (Mara also with the beat her real plan gives and with that whole plan as one beat) and one bit of small talk at load 0.0, 0.5 and 0.8, with no upshot, their own real upshot about putting people off, or an unrelated one in the Reflex state. Mean raw p(now/brief/soon/leave) from the real judge and the pick chance after trait shaping at temperature 0.8, 8 samples a cell. BENCH_DEFER_VARIANTS picks the Direct wording (current, plain: no cost on now, named: brief says it will get back later), BENCH_DEFER_TOLD the upshot line (told: as shipped, came: the first wording, late: shipped wording just before the event), BENCH_DEFER_ARMS and BENCH_DEFER_LOADS narrow the grid, BENCH_DEFER_SCENES keeps the scenes whose name holds it, BENCH_DEFER_IDLE=1 leaves out what they are doing. Needs OPENROUTER_API_KEY.")]
    public static async Task Reflex_Defer(Bench bench)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to weigh.");
            return;
        }
        using var http = new HttpClient { Timeout = CallBudget };
        var judge = new HttpSystemOneJudge(http, "openrouter-jev", HttpSystemOneJudge.OpenRouterUrl, key, HttpSystemOneJudge.OpenRouterModel, NullLogger<HttpSystemOneJudge>.Instance);
        string[] Env(string name, string fallback) => (Environment.GetEnvironmentVariable(name) ?? fallback).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var variants = Env("BENCH_DEFER_VARIANTS", "current,plain");
        var tolds = Env("BENCH_DEFER_TOLD", "told");
        var arms = Arms.Where(a => Env("BENCH_DEFER_ARMS", "none,own,other").Contains(a.Key)).ToArray();
        var loads = Env("BENCH_DEFER_LOADS", "0,0.5,0.8").Select(l => double.Parse(l, CultureInfo.InvariantCulture)).ToArray();
        var idle = Environment.GetEnvironmentVariable("BENCH_DEFER_IDLE") == "1";
        var only = Environment.GetEnvironmentVariable("BENCH_DEFER_SCENES");
        var log = bench.Logger("ReflexDeferProbes");
        var gate = new object();

        await Task.WhenAll(Scenes.Where(s => string.IsNullOrEmpty(only) || s.Key.Contains(only, StringComparison.OrdinalIgnoreCase)).SelectMany(s => variants.SelectMany(v => tolds.Select(t => (s, v, t)))).Select(async triple =>
        {
            var (s, variant, told) = triple;
            var percept = PerceptOf(s);
            var options = Wording(variant, s.Name, ReflexWeighing.First(s.From));
            var question = new Dictionary<string, SystemOneQuestion> { [ReflexWeighing.Key] = new ChoiceQuestion(ReflexWeighing.Question(s.Name), options) };
            foreach (var load in loads)
            foreach (var arm in arms)
            {
                var sense = SenseOf(s, load, arm.Upshot(s), told, idle);
                var state = StateOf(percept, sense, told, arm.Upshot(s));
                var raws = new List<Dictionary<string, double>>();
                var picks = new List<Dictionary<string, double>>();
                for (var i = 0; i < Samples && !bench.Cancellation.IsCancellationRequested; i++)
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    cts.CancelAfter(CallBudget);
                    try
                    {
                        var answers = await judge.AskAsync(state, question, cts.Token);
                        if (!answers.Choices.TryGetValue(ReflexWeighing.Key, out var raw) || raw.Count == 0) continue;
                        raws.Add(raw);
                        var shaped = ReflexMath.Shape(raw, new Landscape(s.Impulsivity, s.Chattiness, false));
                        var tempered = shaped.ToDictionary(kv => kv.Key, kv => Math.Pow(Math.Max(kv.Value, 1e-6), 1 / ChoiceTemperature));
                        var sum = tempered.Values.Sum();
                        picks.Add(tempered.ToDictionary(kv => kv.Key, kv => kv.Value / sum));
                    }
                    catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
                    {
                        log.LogWarning("A call was lost ({Scene} {Load} {Arm}): {Why}", s.Key, load, arm.Key, ex.Message.Split('\n')[0]);
                    }
                }
                var mean = Mean(raws);
                var pick = Mean(picks);
                var line = string.Create(CultureInfo.InvariantCulture,
                    $"{s.Key,-34} {variant,-7} {told,-8}{(idle ? " idle" : "")} load {load:F1} {arm.Key,-5} n={raws.Count}  raw {Fmt(mean)}  pick {Fmt(pick)}");
                lock (gate)
                {
                    Console.WriteLine(line);
                    bench.Observe($"{s.Key} · {variant} · {told}{(idle ? " · idle" : "")} · load {load:F1} · {arm.Key}", new { n = raws.Count, raw = mean, pick, spread = Spread(raws), state = load == 0.0 ? state : null, options = load == 0.0 && arm.Key == "none" ? options : null });
                }
            }
        }));
    }

    private static Dictionary<string, double> Mean(IReadOnlyList<Dictionary<string, double>> all)
        => Keys.ToDictionary(k => k, k => all.Count == 0 ? 0 : Math.Round(all.Average(d => d.GetValueOrDefault(k)), 3));

    private static Dictionary<string, double> Spread(IReadOnlyList<Dictionary<string, double>> all)
        => Keys.ToDictionary(k => k, k =>
        {
            if (all.Count < 2) return 0;
            var m = all.Average(d => d.GetValueOrDefault(k));
            return Math.Round(Math.Sqrt(all.Sum(d => Math.Pow(d.GetValueOrDefault(k) - m, 2)) / (all.Count - 1)), 3);
        });

    private static string Fmt(IReadOnlyDictionary<string, double> d)
        => string.Join(" ", Keys.Select(k => string.Create(CultureInfo.InvariantCulture, $"{k}={d.GetValueOrDefault(k):F2}")));
}
