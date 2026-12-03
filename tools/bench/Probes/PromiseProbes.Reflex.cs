using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Reflex;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class PromiseProbes
{
    private sealed record Noticed(
        string Key, SelfView Self, Guid From, string Doing, string Text, string[] Context, Owes Owed, string Upshot, string Real);

    private static Noticed[] Noticings() => new[]
    {
        new Noticed("dan from mara, sunday, Joris", Dan, MaraId, "at home booking the December train trip to Limburg and the stay with his parents",
            "Geen stress, ik heb toch de herring nog niet eens binnen 😂 Joris kan wachten tot je een kop koffie op hebt. Ik zit hier nog even met de jukebox te stoeien, dus ik hoor het wel.",
            new[] { "Mara: Top, die trui is al half van jou 🙂", "Dan: Sorry, ik ben er nog niet aan toe gekomen. Straks antwoord ik je echt, ook over Joris 🙂" },
            new Owes(MaraId, "Ha, ik zie het, de kop houdt het nog even. Ik ben midden in de decemberreis naar Limburg aan het boeken, dus straks antwoord ik je echt.", null, 2.7, PromiseRules.Soon, 4),
            DanUpshot, "a reply right away that put it off to tonight"),
        new Noticed("dan from mara, wednesday, her back", Dan, MaraId, "back at the flat, phones Marijke's office about the Ghent visiting post",
            "Haha sorry, lag van mij. Rug gaat wel, zolang ik niet bukt 😅",
            new[] { "Mara: Seminar, oké, dan hoor ik later wel wat je ervan vond 😂", "Dan: Oh, wat vervelend voor je rug. Forceer vooral niks, ik hoor het wel als je zover bent 🙂", "Dan: Hoe gaat het nu met je rug? Hoeft niet hoor, alleen even vragen." },
            new Owes(MaraId, "Denise en fietsen, daar heb ik nog niets van gezien. Ik zit nu in een seminar, reactie volgt zo 🙂", "Denise heeft mijn fiets nog steeds in gijzeling 😤 Heb jij haar al eens zien regelen?", 3.8, PromiseRules.Soon, 1),
            DanUpshot, "brief: a quick line that he'd come back to the bike and her back"),
        new Noticed("dan from denise, wednesday, coffee", Dan, DeniseId, "back at the flat, phones Marijke's office about the Ghent visiting post",
            "tot straks dan, ik ben er echt bij x",
            new[] { "Denise: oké, koffie dan. maar niet nu, ik sta hier nog met mijn telefoon en Justin kijkt me al aan (¬_¬)", "Dan: Prima, niet nu dan. Ga maar terug naar Justin, we praten vanavond x" },
            new Owes(DeniseId, "Prima, niet nu dan. Ga maar terug naar Justin, we praten vanavond x", "oké, koffie dan. maar niet nu, ik sta hier nog met mijn telefoon en Justin kijkt me al aan (¬_¬)", 0.6, PromiseRules.Soon, 0),
            DanUpshot, "brief: a quick line that he'd come back to it after calling Marijke"),
        new Noticed("yusuf from ines, tuesday, call later", Yusuf, InesId, "close the desk, then the shop for a crust for the molar",
            "fijn dat het gelukt is, ray komt dan",
            new[] { "Inês Moreira: saw the ray news, hardware shop out of bulbs, call later", "Yusuf Halloran: ha, ja de lampen, typisch. ray is blij met het hotel-verhaal dus dat scheelt. bel gerust straks, ik zit nog met de bucket en de druppende radiator voordat ik weg kan." },
            new Owes(InesId, "ha, ja de lampen, typisch. bel gerust straks, ik zit nog met de bucket en de druppende radiator voordat ik weg kan.", "saw the ray news, hardware shop out of bulbs, call later", 0.4, PromiseRules.Soon, 0),
            YusufUpshot, "brief: a quick line, 'straks bel ik'"),
        new Noticed("yusuf from ines, thursday, the rail", Yusuf, InesId, "walk to the café across the canal for bad coffee, grab something with crust",
            "mama had nieuws. werk om negen, kan niet. morgen dan?",
            new[] { "Inês Moreira: moeder aan de lijn geweest, morgen dan", "Yusuf Halloran: hoop dat je moeder goed nieuws had. morgen dan, de rail hang ik nog steeds scheef boven de bureaus, dat blijft op mijn lijstje" },
            new Owes(InesId, "die rail hangt nog steeds scheef, de lampen zwaaien boven de bureaus. ik kom er op terug, eerst de Zug-cijfers af", "druppel gestopt? die rail zag ik scheef hangen", 14.9, PromiseRules.Tomorrow, 3),
            YusufUpshot, "a reply right away: 'ik fix die rail morgen als eerste'"),
        new Noticed("mara from dan, thursday, risotto", Mara, DanId, "takes the ferry across to Noord, a cold crossing",
            "Het is begrijpelijk dat je op bent na zo'n dag. De risotto hoeft niet vandaag. Ik houd je bord gewoon apart, en als je uitgerust bent praten we rustig, zonder haast. Denise is hier trouwens ook, we denken aan je. 🙂",
            new[] { "Dan: Lekker dat je even kunt bijkomen, Mara. Slaap goed. 🙂", "Mara: Mijn rug en de veerboot hebben me vandaag al genoeg gekost, Dan 😅 Die risotto maak ik goed" },
            new Owes(DanId, "Ja, ik ben echt op 😴 Lena zit hier naast me, dus morgen praat ik er met Denise over, belooft. En die risotto vergeet ik niet, Dan 🙂", "Dat begrijp ik, Mara. Dat \"later\" is precies wat je het zwaarst maakt, denk ik.", 10.8, PromiseRules.Tomorrow, 2),
            MaraUpshot, "brief: 'ik ben nu even weg bij het gedoe van vandaag, maar ik kom er op terug'"),
    };

    private static readonly string[] ReflexKeys = { ReflexOptions.Now, ReflexOptions.Brief, ReflexOptions.Soon, ReflexOptions.Leave };

    private static string ReflexState(Noticed s, double load, string arm, DateTimeOffset now)
    {
        var self = new SelfState { Upshot = s.Upshot, StockNotesAt = now.AddHours(-2).ToUnixTimeMilliseconds() };
        var percept = new Percept(PerceptKind.Direct, s.From, NameOf(s.From), false, s.Text, RoomId, Context: s.Context);
        var sense = new Sense(s.Self.Name, s.Self.Bio, s.Doing, "tired", load, 0.8, new Bond(80, 0.5, 1), Array.Empty<string>(), null, TakingStock.Told(self, s.Self.Name, now));
        var state = ReflexWeighing.State(percept, sense);
        if (arm == "none") return state;
        var promise = Promise(s.Owed, now);
        var line = PromiseRules.Owed(new[] { promise }, NameOf, now).Single().Text;
        var told = $"{s.Self.Name.Split(' ')[0]}{line["You".Length..]}";
        var at = state.IndexOf("What just happened:", StringComparison.Ordinal);
        return state.Insert(at, $"{told}\n");
    }

    [Probe("Reflex when someone they owe writes (follow-through): six real production DMs that reached a Persona who had an open promise to the sender, weighed by the real judge with and without that promise as a fact in Reflex's state (arm none/owed), at load 0.5 and 0.8, with their standing upshot as in production. Mean p(now/brief/soon/leave) and the pick after trait shaping at temperature 0.8, 8 samples a cell. BENCH_PROMISE_SAMPLES and BENCH_PROMISE_SCENES narrow it. Needs OPENROUTER_API_KEY.")]
    public static async Task Promise_Reflex(Bench bench)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to weigh.");
            return;
        }
        using var http = new HttpClient { Timeout = CallBudget };
        var judge = new HttpSystemOneJudge(http, "openrouter-jev", HttpSystemOneJudge.OpenRouterUrl, key, HttpSystemOneJudge.OpenRouterModel, NullLogger<HttpSystemOneJudge>.Instance);
        var samples = int.TryParse(Environment.GetEnvironmentVariable("BENCH_PROMISE_SAMPLES"), out var n) ? n : 8;
        var only = Environment.GetEnvironmentVariable("BENCH_PROMISE_SCENES");
        var log = bench.Logger("PromiseProbes");
        var gate = new object();
        var now = new DateTimeOffset(2026, 12, 3, 10, 30, 0, TimeSpan.FromHours(1));

        await Task.WhenAll(Noticings().Where(s => string.IsNullOrEmpty(only) || s.Key.Contains(only, StringComparison.OrdinalIgnoreCase))
            .SelectMany(s => new[] { 0.5, 0.8 }.SelectMany(l => new[] { "none", "owed" }.Select(a => (s, l, a)))).Select(async triple =>
        {
            var (s, load, arm) = triple;
            var state = ReflexState(s, load, arm, now);
            var question = ReflexWeighing.Ask(new Percept(PerceptKind.Direct, s.From, NameOf(s.From), false, s.Text), s.Self.Name);
            var landscape = new Landscape(s.Self.Impulsivity, s.Self.Chattiness, false);
            var raws = new List<Dictionary<string, double>>();
            var picks = new List<Dictionary<string, double>>();
            await Task.WhenAll(Enumerable.Range(0, samples).Select(async _ =>
            {
                await Lanes.WaitAsync(bench.Cancellation);
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    cts.CancelAfter(CallBudget);
                    var answers = await judge.AskAsync(state, question, cts.Token);
                    if (!answers.Choices.TryGetValue(ReflexWeighing.Key, out var raw) || raw.Count == 0) return;
                    var shaped = ReflexMath.Shape(raw, landscape);
                    var tempered = shaped.ToDictionary(kv => kv.Key, kv => Math.Pow(Math.Max(kv.Value, 1e-6), 1 / 0.8));
                    var sum = tempered.Values.Sum();
                    lock (raws)
                    {
                        raws.Add(raw.ToDictionary(kv => kv.Key, kv => kv.Value));
                        picks.Add(tempered.ToDictionary(kv => kv.Key, kv => kv.Value / sum));
                    }
                }
                catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
                {
                    log.LogWarning("A call was lost ({Scene} {Load} {Arm}): {Why}", s.Key, load, arm, ex.Message.Split('\n')[0]);
                }
                finally { Lanes.Release(); }
            }));
            Dictionary<string, double> Mean(List<Dictionary<string, double>> all)
                => ReflexKeys.ToDictionary(k => k, k => all.Count == 0 ? 0 : Math.Round(all.Average(d => d.GetValueOrDefault(k)), 3));
            string Fmt(Dictionary<string, double> d) => string.Join(" ", ReflexKeys.Select(k => string.Create(CultureInfo.InvariantCulture, $"{k}={d[k]:F2}")));
            var (mr, mp) = (Mean(raws), Mean(picks));
            lock (gate)
            {
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{s.Key,-38} load {load:F1} {arm,-5} n={raws.Count}  raw {Fmt(mr)}  pick {Fmt(mp)}"));
                bench.Observe($"{s.Key} · load {load:F1} · {arm}", new { n = raws.Count, raw = mr, pick = mp, real = s.Real, state = load == 0.5 ? state : null });
            }
        }));
    }
}
