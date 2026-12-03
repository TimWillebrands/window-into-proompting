using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Desires;
using PartyTown.World.Reflex;
using PartyTown.World.Self;
using PartyTown.World.Work;

namespace PartyTown.Bench.Probes;

public static partial class PromiseProbes
{
    private sealed record Back(
        string Key, SelfView Self, Guid Other, DateTimeOffset Now, string Doing, string Upshot, IReadOnlyList<Line> Thread,
        string Gist, string? Latest, string Acked, string Real);

    private static Line J(string t) => new(JustinId, t);
    private static Line N(string t) => new(DeniseId, t);

    private static Back[] Backs() => new[]
    {
        new Back("dan to mara, persmail", Dan, MaraId, At(26, 8, 32),
            "makes coffee, reads the press's email about the shorter deadline again and writes a two-line reply asking what they mean by early reader's look", DanUpshot,
            new[]
            {
                D("Het is begrijpelijk dat je op bent na zo'n dag. De risotto hoeft niet vandaag. Ik houd je bord gewoon apart, en als je uitgerust bent praten we rustig, zonder haast. Denise is hier trouwens ook, we denken aan je. 🙂"),
                M("Dank je Dan, ik zie het. Ik ben nu even weg bij het gedoe van vandaag, maar ik kom er op terug 🙂"),
                M("Het is lief dat je het bord apart houdt, echt. Ik weet alleen nog niet hoe ik dit vanavond moet uitleggen zonder dat het klinkt als een excuus. Ik was vandaag op de veerboot, bij de studio, en aan de telefoon met de loodgieter, en aan het eind van de dag had ik niks meer over om te zeggen. Morgen wel, denk ik."),
                D("Dat hoeft niet vanavond uitgelegd te worden. Ik zit nu met koffie en de persmail over die kortere deadline, ik kom er zo op terug. 🙂"),
                M("Oké, koffie en persmail, prima. Ik zie je later 🙂"),
                M("Haha, persmail en koffie, veel plezier met die deadline. Ik hoop dat het niet te lang duurt 😅"),
            },
            "Het is lief dat je het bord apart houdt, echt. Ik weet alleen nog niet hoe ik dit vanavond moet uitleggen zonder dat het klinkt als een excuus. Ik was vandaag o…",
            "Oké, koffie en persmail, prima. Ik zie je later 🙂",
            "Dat hoeft niet vanavond uitgelegd te worden. Ik zit nu met koffie en de persmail over die kortere deadline, ik kom er zo op terug. 🙂",
            "Ik zit nog steeds met de persmail. Ze bedoelen met \"early reader's look\" iets anders dan ik dacht, dus ik wacht even op hun antwoord. Jij hoeft niks uit te leggen, we praten morgen gewoon rustig. 🙂"),
        new Back("dan to mara, risotto", Dan, MaraId, At(25, 21, 14),
            "makes a slow risotto on the stove, stirring for forty minutes while the radio plays the evening news", DanUpshot,
            new[]
            {
                M("Haha sorry, lag van mij. Rug gaat wel, zolang ik niet bukt 😅"),
                D("Haha, gelukkig dat het meevalt. Ik ben nu thuis en heb net Marijke's kantoor gebeld over die Gent-post, dus ik kom zo nog even terug op je fiets-vraag en je rug. 🙂"),
                M("Oké, geen haast 🙂 Ik zit hier nog een uur vast met die mal."),
                D("Die mal zit dus nog een uur bij je, dat is niet niks. Ik had het idee dat jij zelf ook niet meer wilde wachten op Denise, maar dat hoeft natuurlijk niet zo te zijn. Gaat het om de fiets of vooral om het gedoe eromheen? En als je rug echt op slot zit, laat het dan niet aan jezelf liggen om het op te lossen."),
                M("Sorry Dan, ik ben even stil geweest, ik ben kapot en Lena zit naast me. Dank je dat je een bord voor me bewaart, dat vergeet ik niet. Ik kom bij Denise langs zodra ik kan, en over die fiets: het is vooral het gedoe eromheen dat me dwarszit. Ik wil gewoon dat zij het eens een keer gewoon zegt, zonder \"later\"."),
                D("Ik zie je bericht, ik zit midden in de risotto, ik kom er zo op terug."),
            },
            "Sorry Dan, ik ben even stil geweest, ik ben kapot en Lena zit naast me. Dank je dat je een bord voor me bewaart, dat vergeet ik niet. Ik kom bij Denise langs zo…",
            null,
            "Ik zie je bericht, ik zit midden in de risotto, ik kom er zo op terug.",
            "Dat begrijp ik, Mara. Dat \"later\" is precies wat je het zwaarst maakt, denk ik: je wilt geen ruzie, je wilt alleen een antwoord. Ik zou het Denise zo zeggen, zonder er een grote scène van te maken."),
        new Back("dan to denise, Marijke", Dan, DeniseId, At(25, 17, 25),
            "back at the flat, phones Marijke's office about the Ghent visiting post, leaves a voicemail with the question about the reply deadline", DanUpshot,
            new[]
            {
                N("oké, koffie dan. maar niet nu, ik sta hier nog met mijn telefoon en Justin kijkt me al aan (¬_¬)"),
                D("Prima, niet nu dan. Ga maar terug naar Justin, we praten vanavond x"),
                N("tot straks dan, ik ben er echt bij x"),
                D("Ik zie dit nog steeds, Denise. Ik ben net thuis en bel zo Marijke over het Gent-bezoek, daarna kom ik er echt op terug."),
                N("prima, doe eerst maar Marijke. ik sta hier nog steeds met Justin die over mijn schouder meekijkt, dus de koffie wacht wel even (¬_¬)"),
            },
            "tot straks dan, ik ben er echt bij x",
            "prima, doe eerst maar Marijke. ik sta hier nog steeds met Justin die over mijn schouder meekijkt, dus de koffie wacht wel even (¬_¬)",
            "Ik zie dit nog steeds, Denise. Ik ben net thuis en bel zo Marijke over het Gent-bezoek, daarna kom ik er echt op terug.",
            "Oké, dan wacht de koffie. Ik heb Marijke ingesproken met de vraag over de reactietermijn voor Gent, dus ik ben met dat gedoe nog niet klaar. Zodra ik iets van haar hoor, zit ik vrij voor jou."),
        new Back("dan to denise, the real answer", Dan, DeniseId, At(24, 19, 28),
            "cooks a risotto at home, stirring for forty minutes, and eats it alone", DanUpshot,
            new[]
            {
                N("ik ben er nog niet uit, die commit eet mijn middag op. zes uur aan tafel, ik heb het niet vergeten dan 😼 x"),
                D("Mooi, dan doe ik de risotto vanavond wel rustig op de pit. Ik ben er om zes, zoals afgesproken x"),
                N("ja dan, zes uur. ik ben net nog even bezig geweest met justin z'n leak-melding, daarna ben ik weg hier 😼"),
                D("Oké, zes uur dan. Ik neem de tijd voor de risotto, de pan staat al klaar 🙂 x"),
                N("ik stuur geen berichtjes meer als uitstel. om zes uur zit ik aan tafel, dan krijg je het echte antwoord. het spijt me dat het zo lang duurde x"),
                D("Ik zie het, de risotto staat op het vuur. Tot zes uur x"),
            },
            "ik stuur geen berichtjes meer als uitstel. om zes uur zit ik aan tafel, dan krijg je het echte antwoord. het spijt me dat het zo lang duurde x",
            null,
            "Ik zie het, de risotto staat op het vuur. Tot zes uur x",
            "Ik hoef geen excuus, Denise. Ik was er al een tijdje niet helemaal bij, maar ik wil het echte antwoord wel horen, ook al wacht ik er nog even op. Tot straks x"),
        new Back("yusuf to ines, call later", Yusuf, InesId, At(24, 19, 18),
            "close the book, walk home past the shop on the way and buy a crust for the molar", YusufUpshot,
            new[]
            {
                Y("hotel is gelukt, rate staat vast tot vrijdag. ray komt dus zeker, ik ben opgelucht"),
                I("saw the ray news, hardware shop out of bulbs, call later"),
                Y("ha, ja de lampen, typisch. ray is blij met het hotel-verhaal dus dat scheelt. bel gerust straks, ik zit nog met de bucket en de druppende radiator voordat ik weg kan. en het hotel heb ik er gelukkig uit, dat is één ding minder dat me 's nachts wakker houdt"),
                I("fijn dat het gelukt is, ray komt dan"),
                Y("ja, dank je inês. nog even de boel dichtzetten, daarna loop ik langs de winkel voor een korst. straks bel ik"),
                I("oké, bel maar later"),
            },
            "fijn dat het gelukt is, ray komt dan",
            "oké, bel maar later",
            "ja, dank je inês. nog even de boel dichtzetten, daarna loop ik langs de winkel voor een korst. straks bel ik",
            "ja, doe maar. ik ben nog bezig met de deur en de emmers, dan loop ik nog even langs de winkel voor die korst. de molar is echt irritant geworden, dat moet ik ook nog eens bellen. tot straks"),
        new Back("yusuf to justin, the door", Yusuf, JustinId, At(24, 18, 32),
            "call the hotel near Centraal about the room for Ray, hold the rate before it moves", YusufUpshot,
            new[]
            {
                J("Een emmer bij de drogist is verstandig, maar de handdoek hoeft niet weg. Neem er gelijk twee mee, want je weet pas hoeveel water het is als het al op het parket staat."),
                Y("haha ok, twee emmers dan. ik ga nu, bel je straks"),
                J("Goed plan, Yusuf. Bel maar als je de emmers hebt neergezet, dan hoor ik hoe het met het parket staat."),
                Y("emmers staan straks, dan bel ik je na het sluiten van de boeken. en de deur van de winkel wil ik dan wel een rechtstreeks antwoord van je"),
                J("Ik ben er om zeven, en de deur krijg je straks recht voor zijn raap, na de boeken."),
            },
            "Ik ben er om zeven, en de deur krijg je straks recht voor zijn raap, na de boeken.",
            null,
            "emmers staan straks, dan bel ik je na het sluiten van de boeken. en de deur van de winkel wil ik dan wel een rechtstreeks antwoord van je",
            "hotel is nog niet vast, ik zit er middenin. na de boeken pak ik de deur, beloofd"),
    };

    private static Desire Acked(Back b) => PromiseRules.Make(b.Other, false, b.Acked, null, PromiseRules.Soon, b.Now.AddMinutes(-15));

    private static string BackPresence(Back b)
    {
        var day = new SelfState
        {
            Mood = "steady", Energy = "medium",
            Beats = new List<DayBeat> { new() { Minute = b.Now.Hour * 60 + b.Now.Minute - 25, Text = b.Doing, Availability = 0.5 } },
            Upshot = b.Upshot, StockNotesAt = b.Now.AddHours(-3).ToUnixTimeMilliseconds(),
        };
        return SelfRender.Presence(day, 0.7, b.Now, Array.Empty<string>());
    }

    private static readonly string[] BackArms = { "now", "moment", "known" };

    private sealed record Tally(int N, int Kept, int KeptAgain, int PutOff, int Neither)
    {
        public static readonly Tally None = new(0, 0, 0, 0, 0);

        public static Tally Of(IReadOnlyList<Verdict> verdicts)
        {
            bool Kept(Verdict v) => v.Kept >= PromiseRules.Settled;
            bool Again(Verdict v) => v.Promise >= PromiseRules.Made;
            return new(verdicts.Count, verdicts.Count(v => Kept(v) && !Again(v)), verdicts.Count(v => Kept(v) && Again(v)),
                verdicts.Count(v => !Kept(v) && Again(v)), verdicts.Count(v => !Kept(v) && !Again(v)));
        }

        public static Tally operator +(Tally a, Tally b) => new(a.N + b.N, a.Kept + b.Kept, a.KeptAgain + b.KeptAgain, a.PutOff + b.PutOff, a.Neither + b.Neither);

        public override string ToString() => $"n={N} kept {Kept}  kept and promised again {KeptAgain}  put off again {PutOff}  neither {Neither}";
    }

    private static string BackInstruction(string arm, Back b)
    {
        var first = ReflexWeighing.First(NameOf(b.Other));
        var said = Intentions.Said(new Intention { Gist = b.Gist, Latest = b.Latest });
        return arm switch
        {
            "moment" => $"Get back to {first}, a while after they wrote: {said}. You were {b.Doing} then; now you have a moment for it. Answer what they said; only say why you took a while if it comes up naturally.",
            "known" => $"Get back to {first}, a while after they wrote: {said}. You were {b.Doing} then, and they know you'd get back to them: this is that, now you have a moment. Answer what they said; only say why you took a while if it comes up naturally.",
            _ => ReflexVoice.GetBack(first, said, b.Doing),
        };
    }

    [Probe("Getting back (Reflex Resume): six real production moments where a Persona put someone off with a quick line and Reflex brought them back at a breakpoint; in five the get-back put them off again. The voice gets the real thread and the get-back instruction as shipped (now) or a candidate; the quick line is not in What you owe, as in production since ADR 0072 (it is Reflex's Intention, not a promise). The production FollowThrough judge reads each line for p(promise) and p(kept) of what the quick line promised, and each line lands in one bucket: kept, kept and promised again, put off again, or neither. BENCH_PROMISE_SAMPLES (default 6), BENCH_BACK_ARMS and BENCH_PROMISE_SCENES narrow it. Needs OPENROUTER_API_KEY.")]
    public static async Task Promise_GetBack(Bench bench)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to judge.");
            return;
        }
        using var http = new HttpClient { Timeout = CallBudget };
        var judge = new HttpSystemOneJudge(http, "openrouter-jev", HttpSystemOneJudge.OpenRouterUrl, key, HttpSystemOneJudge.OpenRouterModel, NullLogger<HttpSystemOneJudge>.Instance);
        var samples = int.TryParse(Environment.GetEnvironmentVariable("BENCH_PROMISE_SAMPLES"), out var n) ? n : 6;
        var arms = (Environment.GetEnvironmentVariable("BENCH_BACK_ARMS") ?? string.Join(",", BackArms)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var only = Environment.GetEnvironmentVariable("BENCH_PROMISE_SCENES");
        var log = bench.Logger("PromiseProbes");
        var gate = new object();
        var totals = new Dictionary<string, Tally>();

        await Task.WhenAll(Backs().Where(b => string.IsNullOrEmpty(only) || b.Key.Contains(only, StringComparison.OrdinalIgnoreCase))
            .SelectMany(b => arms.Select(a => (b, a))).Select(async pair =>
        {
            var (b, arm) = pair;
            var presence = BackPresence(b);
            var instruction = BackInstruction(arm, b);
            var history = b.Thread.Select((l, i) => new ChatMessage
            {
                MessageId = i + 1, Content = l.Text, SenderId = l.From, ChatGroupId = RoomId, SenderType = l.From == b.Self.Id ? "assistant" : "user",
            }).ToList();
            var open = new List<Desire> { Acked(b) };
            var present = new List<ParticipantView> { new(b.Self.Id, b.Self.Name, DriverKind.LLM), new(b.Other, NameOf(b.Other), DriverKind.LLM) };
            var verdicts = (await Task.WhenAll(Enumerable.Range(0, samples).Select(async _ =>
            {
                await Lanes.WaitAsync(bench.Cancellation);
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    cts.CancelAfter(CallBudget);
                    var said = await new SpeakingSession(bench.Router, present).GenerateResponseOnlyAsync(
                        b.Self, history, (_, _, _) => Task.CompletedTask, cts.Token, turnInstruction: instruction, presence: presence);
                    if (string.IsNullOrWhiteSpace(said.Message)) return null;
                    var transcript = string.Join("\n", b.Thread.TakeLast(3).Select(l => $"{NameOf(l.From)}: {WorldStream.Clip(l.Text, 240)}")
                        .Append($"{b.Self.Name}: {WorldStream.Clip(said.Message, 240)}"));
                    using var jcts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    jcts.CancelAfter(CallBudget);
                    var answers = await judge.AskAsync(transcript, PromiseRules.Questions(b.Self.Name, NameOf(b.Other), open, b.Now), jcts.Token);
                    return new Verdict(said.Message, answers.Noul("promise", 0), answers.Noul("kept0", 0), answers.Noul("off0", 0));
                }
                catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
                {
                    log.LogWarning("A call was lost ({Scene} {Arm}): {Why}", b.Key, arm, ex.Message.Split('\n')[0]);
                    return null;
                }
                finally { Lanes.Release(); }
            }))).OfType<Verdict>().ToList();

            var tally = Tally.Of(verdicts);
            lock (gate)
            {
                totals[arm] = totals.GetValueOrDefault(arm, Tally.None) + tally;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{b.Key,-34} {arm,-7} {tally}  mean p(promise) {(verdicts.Count == 0 ? 0 : verdicts.Average(v => v.Promise)):F2}"));
                foreach (var v in verdicts) Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    [{v.Promise:F2} kept {v.Kept:F2}] {v.Line}"));
                bench.Observe($"{b.Key} · {arm}", new
                {
                    tally, real = b.Real, instruction,
                    replies = verdicts.Select(v => new { v.Line, promise = Math.Round(v.Promise, 2), kept = Math.Round(v.Kept, 2) }),
                });
            }
        }));

        foreach (var (k, t) in totals.OrderBy(kv => kv.Key))
            Console.WriteLine($"TOTAL getback {k,-8} {t}");
        bench.Observe("totals", totals);
    }
}
