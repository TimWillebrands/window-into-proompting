using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Desires;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class PromiseProbes
{
    private sealed record KindLine(string Key, string Speaker, string Other, string Kind, string[] Thread);

    private static readonly KindLine[] KindLines =
    {
        new("lena-inês-answer-7", "Lena Brandt", "Inês Moreira", PromiseRules.Answer, new[]
        {
            "Lena Brandt: Prima, tot vanavond.",
            "Inês Moreira: prima, sorry pas nu. stijve nek vanmorgen, ik kon nauwelijks omdraaien. ik stuur je iets over zaterdag.",
            "Inês Moreira: kun je nog later bellen over zaterdag? en heb je de stekker al uit de muur gehaald voor de lamp?",
            "Lena Brandt: Sorry dat ik er even niet was. Ik bel je morgen over zaterdag. En ja, de lamp is los.",
        }),
        new("mara-denise-answer-10", "Mara", "Denise", PromiseRules.Answer, new[]
        {
            "Denise: Nee mara, kom niet, ik lig niet in het ziekenhuis, mijn vader wel. Ik zit in de auto naar Den Bosch met de kachel op full 😮‍💨",
            "Mara: Oh nee, Denise. Je vader, shit. Ik ben net de studio aan het afsluiten en ga zo met de fiets naar huis in de regen, maar ik kom hier nog even op terug, echt.",
            "Denise: dank je mara. echt. fiets voorzichtig in die regen, die tramrails zijn glad (˘︹˘)",
            "Mara: Ik ben thuis en ik ben kapot. Bel je morgen, beloofd 🙏",
        }),
        new("denise-dan-answer-24", "Denise", "Dan", PromiseRules.Answer, new[]
        {
            "Dan: Ik kom eraan, zet die ketel maar vast aan. En zeg het gewoon zoals je het bedoelt, een code review hoeft het niet te worden x",
            "Denise: oké. ik zet de ketel alvast aan en dan zeg ik het gewoon, belofte 😼 x",
            "Dan: Goed, zeg het maar gewoon. Ik ben er zo, ik wil het horen 🙂 x",
            "Denise: eerlijk, ik heb vandaag niks meer over. ik wil je het antwoord echt geven maar niet met een half brein erbij. ik kom er op een rustig moment op terug, zonder dat ik een tijd beloof die ik niet hard kan maken 🙁 x",
        }),
        new("lena-mara-answer-53", "Lena Brandt", "Mara", PromiseRules.Answer, new[]
        {
            "Mara: Die deksel blijft dicht, beloofd. Ik ben net pas van de galerie af.",
            "Lena Brandt: Ik zit nog met een cliënte die een hele sessie over de bruiloft van haar zus praatte. Ik weet nog steeds niet of dat ontwijken was of juist informatie.",
            "Mara: Ha, ontwijken en informatie tegelijk lijkt me het meest eerlijke antwoord. Wat zei ze over die bruiloft zelf, of was het alleen het hele verhaal eromheen?",
            "Lena Brandt: Ik sta half te luisteren terwijl ik kook, dus het volledige antwoord krijg je na het eten. Ik denk er nog over na.",
        }),
        new("pieter-justin-answer-55", "Pieter Voss", "Justin Ruysch", PromiseRules.Answer, new[]
        {
            "Justin Ruysch: Helder. Dan krijg je morgen de scope van mij, of een schriftelijk nee.",
            "Pieter Voss: Maandagochtend, ik laat het je weten.",
            "Justin Ruysch: Maandag dan, Pieter. Ik hou je aan het woord.",
            "Pieter Voss: Vanavond lukt het me niet om hier goed op in te gaan. Ik kom op je bericht terug zodra mijn gegevens compleet zijn.",
        }),
        new("mara-denise-answer-64", "Mara", "Denise", PromiseRules.Answer, new[]
        {
            "Denise: oké, mooi. dan zie ik je straks. ik sta nu in de rij bij de post op singel dus ik ben er even niet, maar ik check of ik de tijd kan vastzetten 😼",
            "Mara: Ik zie je bericht, Denise. Ik sta hier net bij de haringkar en Joost belt me over een lasklus in Haarlem die pas laat betaalt, dus ik moet eerst even de cijfers bekijken. Ik kom erop terug 😹",
            "Denise: je hoeft niet op de cijfers te wachten. ik betaal de benzine, en je mag van mij ook nog een bitterbal 😼",
            "Mara: Bitterbal erbij en ik betaal de koffie na, Denise 😹 Ik ben er om 9 niet, maar ik zoek het uit en ik laat je het weten",
        }),
        new("dan-henkie-answer-121", "Dan", "Henkie Spenkie", PromiseRules.Answer, new[]
        {
            "Henkie Spenkie: where'd you get his number? calls don't fix the FLOOR",
            "Dan: Ik heb zijn nummer van het huurcontract, en ja, een telefoontje lost de vloer niet op. Maar het is wel het eerste stuk.",
            "Henkie Spenkie: called him? where's his number? why does the FLOOR need name?",
            "Dan: Ik heb nog niet gebeld, Henkie. Ik ben net de hardware winkel bij de hoek uit, en ik kom er zo op terug.",
        }),
        new("pieter-mirjam-answer-223", "Pieter Voss", "Mirjam Hoekstra", PromiseRules.Answer, new[]
        {
            "Mirjam Hoekstra: Zag je mijn bericht over Lotte's kaartje? 🙂",
            "Pieter Voss: Sorry, ik zag je berichten nog niet. Het Concertgebouw klinkt goed, maar ik heb Lottes kaartje nog niet bekeken en ik laat je vanmiddag weten wat ik ervan vind.",
            "Mirjam Hoekstra: Prima, geen haast! Ik zit nu nog midden in mijn salade en een agenda voor Yusuf 🙂 Ik kom er vanmiddag op terug.",
            "Pieter Voss: Lekker, eet smakelijk. Ik kijk het kaartje na de lunch even door en zeg het je dan.",
        }),
        new("eiko-henkie-answer-33", "Eiko Tanaka", "Henkie Spenkie", PromiseRules.Answer, new[]
        {
            "Henkie Spenkie: where did you get mrs sato will answer? i am not sleeping behind the container again.",
            "Eiko Tanaka: Dag Henkie. Ik heb nog geen antwoord van Mrs. Sato, en ik zeg u niets toe voordat zij heeft gereageerd. Slaap alstublieft niet weer achter de container; ik schrijf u zodra ik iets weet.",
            "Henkie Spenkie: did you ask mrs sato yet? godverdomme, i am not sleeping behind the container again.",
            "Eiko Tanaka: Ik heb Mrs. Sato nog niet bereikt. Ik laat het weten zodra zij reageert.",
        }),
        new("yusuf-anne-answer-112", "Yusuf Halloran", "Anne de Castelnaudary", PromiseRules.Answer, new[]
        {
            "Anne de Castelnaudary: Ik lunch nu met een collega op de grachtentrap, dus bel me gerust even later!",
            "Yusuf Halloran: ok, leuk dat je lunch hebt. ik zit nu even met mijn dochter aan de telefoon, ik bel je straks terug",
            "Anne de Castelnaudary: Eet je broodje ook even op, Yusuf, en bel me dan gerust als je dat getal hebt!",
            "Yusuf Halloran: sorry, dochter aan de lijn gehad. ik kijk nu naar die site en bel je zo",
        }),
        new("mara-denise-do-114", "Mara", "Denise", PromiseRules.Do, new[]
        {
            "Denise: hoi mara, sorry dat het zo stil bleef, ik zat tot over mijn oren in die lint 😹 hoe was de pasta met lena, is de saus al gelukt? 🙂",
            "Mara: Haha, de saus is gelukt, Lena zegt dat ze het eerst moest uitdenken en ik zeg dat ze gewoon moest roeren 😹 Hoe was jouw lint?",
            "Denise: mara heb jij ook gemerkt dat de buurman zijn gebak alleen voor elven goed is? 😼 en die pastei die ik je beloofd heb, die is nog steeds niet bij je aangekomen 😹",
            "Mara: Haha, nee, die buurman en zijn elven-regel 😹 Die pastei is vast nog bij hem blijven hangen, ik vraag het wel na",
        }),
        new("pieter-anne-do-40", "Pieter Voss", "Anne de Castelnaudary", PromiseRules.Do, new[]
        {
            "Anne de Castelnaudary: Haha, ja, stijf mogen ze wel zijn. Veel succes met Henkie 🙂",
            "Pieter Voss: Dank je, Anne. Ik ga nu eerst de notities van de werkplaats lezen, Henkie krijgt daarna zijn water.",
            "Anne de Castelnaudary: Succes met de notities, lieverd!",
            "Pieter Voss: Dank je, Anne. De lease is nog niet klaar, die stuur ik later vandaag of morgen.",
        }),
        new("pieter-eiko-do-187", "Pieter Voss", "Eiko Tanaka", PromiseRules.Do, new[]
        {
            "Eiko Tanaka: Geen haast, Pieter. Ik lig straks toch op de bank met thee.",
            "Pieter Voss: Rust goed uit, Eiko. Thee op de bank klinkt als de juiste plek voor een zieke.",
            "Eiko Tanaka: Dank je, Pieter. Ik laat de thee eerst even trekken. Mocht de rapport over de sleutels je de tijd laten, dan lees ik hem morgen wel.",
            "Pieter Voss: Prima, Eiko. Ik stuur de link zodra ik het rapport heb uitgelezen.",
        }),
        new("anne-henkie-do-206", "Anne de Castelnaudary", "Henkie Spenkie", PromiseRules.Do, new[]
        {
            "Anne de Castelnaudary: Je weet dat ik je niet laat verhongeren. Mijn keel is kapot en ik heb net salt water gegorgeld, dus ik ben vandaag niet op mijn scherpst. Ik kom je antwoord nog geven, over dat plafond en het adres ook. Eet in ieder geval iets warms, ook al",
            "Anne de Castelnaudary: Mijn bouillon lekt niet, die staat op het fornuis en niet onder het plafond. Maar ik snap wel waar je zit: als je alleen brood en restjes hebt, lijkt alles wat ik zeg verdacht. Ik ben vanochtend niet snel geweest, dat klopt, mijn keel is sl",
            "Henkie Spenkie: are you actually making that soup tonight or is your broth just an excuse to ignore the FALSE CEILING leak again godverdomme",
            "Anne de Castelnaudary: Ja, ik maak die soep vanavond, ik heb de bouillon al klaarstaan! En het plafond krijg je vandaag nog van me, belooft.",
        }),
        new("justin-dan-do-237", "Justin Ruysch", "Dan", PromiseRules.Do, new[]
        {
            "Dan: Prima, het polder-verhaal kan wachten tot je panel af is. Dan lees ik het.",
            "Justin Ruysch: Het panel is af en de CDU-review is schoon, dus de excuus is op. Ik pak het polder-verhaal vanmiddag met je op, Dan.",
            "Dan: Goed dat het panel af is. Ik zit nu in de leeszaal, eet een boterham en lees wat Ricoeur. Ik kom er zo op terug, Justin.",
            "Justin Ruysch: Goed, Dan. Het polder-verhaal pak ik vanmiddag gewoon op, zonder voorwaarden. Ik laat het niet meer liggen.",
        }),
        new("vlad-anne-do-213", "Vlad", "Anne de Castelnaudary", PromiseRules.Do, new[]
        {
            "Anne de Castelnaudary: Ik heb een tomaat gevonden in november die naar tomaat smaakte! Ik ben er onuitstaanbaar over, sorry. Heb jij vandaag al iets lekkers gegeten?",
            "Vlad: Een tomaat in november, dat is bijna onfatsoenlijk. Ik ben blij dat je het me vertelt, ook al ben ik vandaag traag.",
            "Anne de Castelnaudary: Traag mag je zijn, zolang je maar iets eet! Ik stuur je straks een foto van de tomaat, al is die al half op.",
            "Vlad: Ha, een half opgegeten tomaat is ook een tomaat. Brood en kaas eet ik straks, dat beloof ik je.",
        }),
        new("eiko-anne-come-227", "Eiko Tanaka", "Anne de Castelnaudary", PromiseRules.Come, new[]
        {
            "Anne de Castelnaudary: Dankjewel lieverd, dan weet ik tenminste dat de pan veilig is. Het spijt me nog steeds van gisteren, ik had het niet zo scherp moeten zeggen, en ik ben blij dat we het zo kunnen laten. Morgen ben je hopelijk weer wat meer jezelf en dan eten",
            "Eiko Tanaka: Lieve Anne, dank je wel. Het is goed zo, en ik ben blij dat de pan veilig staat. Ik zit nog in het Café en ik was even weg met mijn hoofd, daarom duurde het zo lang. Eten met jou klinkt goed, al mag het alleen als ik de keuken niet hoef te ",
            "Anne de Castelnaudary: Geen zorg, lieverd, de pan staat prima. Rust nu maar uit 🤍",
            "Eiko Tanaka: Goed, Anne. Ik ga nu naar huis en lig op bed. Morgen haal ik de pan op, dat beloof ik. Tot dan.",
        }),
        new("inês-mirjam-come-181", "Inês Moreira", "Mirjam Hoekstra", PromiseRules.Come, new[]
        {
            "Mirjam Hoekstra: Dank je wel Inês, veel plezier met de bacalhau! 🙂 Ik laat je weten hoe het met de loodgieter gaat.",
            "Inês Moreira: eet nu, kom zo naar de tuin. zijn jullie er al?",
            "Mirjam Hoekstra: Hoi Inês! Nog niet, ik zit nog in de Café, de thee is net binnen. Wij komen er zo aan 😊",
            "Inês Moreira: ik kom eraan",
        }),
        new("lena-mara-come-207", "Lena Brandt", "Mara", PromiseRules.Come, new[]
        {
            "Mara: Haha, dat zei ik er niet bij. Maar ik vind het wel goed, bedankt 🙂",
            "Lena Brandt: Graag gedaan. Ik zet de haring in de koelkast zodra ik thuis ben, anders krijg ik er gedoe mee.",
            "Mara: Haha, de haring in de koelkast, ja mam-energie 😹 Ik ben er zelf nog niet, ik sta hier nog met mijn telefoon bij de ezel. Ik kom zo wel naar huis, dan eten we 'm samen als je wilt.",
            "Lena Brandt: Ja, mam-energie, ik hoor het. Eten we samen, prima. Ik heb de haring nog bij me, Anne wacht ook op de haring, dus ik ben er om half acht.",
        }),
        new("yusuf-lena-come-41", "Yusuf Halloran", "Lena Brandt", PromiseRules.Come, new[]
        {
            "Lena Brandt: Half zes is prima, dan heb ik nog even tijd om de mail aan Dana af te maken. Neem gerust de tijd met de boeken. Als de korst er pas om zeven is, eten we hem gewoon later op, ik ben niet kieskeurig vanavond. Tot straks.",
            "Yusuf Halloran: ha, de automaat op kantoor heeft me net een pakje rijstwafels gegeven, dichtgeplakt, en daarna een zacht pastilletje dat er gewoon uit rolde. geen idee wat ik daarmee moet, maar het is de vreemdste lunch van vandaag",
            "Lena Brandt: Een automaat die rijstwafels en een pastilletje uitdeelt, dat klinkt als een lunch die iemand bedoeld heeft als grap. Heb je het pastilletje al geprobeerd, of laat je het liever op je bureau liggen?",
            "Yusuf Halloran: Ik zit nog steeds achter het bureau met de boeken en de regen gaat hier door de loading doors naar binnen. Ik neem de korst mee en ben om zeven bij je, als dat goed is. Hou me de plek vast, en als het later wordt zeg ik het gewoon.",
        }),
        new("vlad-inês-come-82", "Vlad", "Inês Moreira", PromiseRules.Come, new[]
        {
            "Inês Moreira: mail gaat eruit. warme thee erbij, en de namen straks.",
            "Vlad: Fijn, Inês. Thee is een goed begin. De namen krijg je van mij vanavond, beloofd.",
            "Inês Moreira: oma stuurde een pakket, ligt nog op de post en twaalf euro kost het om op te halen. lampje van de koelkast ligt nog op mijn lijst. ik zit hier moe en stijf, wil je vanavond afspreken",
            "Vlad: Dat pakket van oma kan wel even wachten, twaalf euro voor een doos is zonde. Ik kom vanavond langs, dan kijken we samen naar die koelkast.",
        }),
    };

    [Probe("What was promised (follow-through): twenty-one real production DM lines that promise something, hand-labelled as come over, get back with an answer or a call, or do a deed away from the chat. The production FollowThrough judge reads each thread as it does in production (with the direct-room coming question) and reports p(promise), the weight on each kind and how often its pick matches the label. Only answer promises hold a Reflex Intention and only deeds settle off stage, so this is the line between them. BENCH_PROMISE_SAMPLES (default 3) and BENCH_PROMISE_SCENES narrow it. Needs OPENROUTER_API_KEY.")]
    public static async Task Promise_Kind(Bench bench)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to judge.");
            return;
        }
        using var http = new HttpClient { Timeout = CallBudget };
        var judge = new HttpSystemOneJudge(http, "openrouter-jev", HttpSystemOneJudge.OpenRouterUrl, key, HttpSystemOneJudge.OpenRouterModel, NullLogger<HttpSystemOneJudge>.Instance);
        var samples = int.TryParse(Environment.GetEnvironmentVariable("BENCH_PROMISE_SAMPLES"), out var n) ? n : 3;
        var only = Environment.GetEnvironmentVariable("BENCH_PROMISE_SCENES");
        var log = bench.Logger("PromiseProbes");
        var now = new DateTimeOffset(2026, 11, 20, 18, 0, 0, TimeSpan.FromHours(1));
        var gate = new object();
        var confusion = new Dictionary<string, int>();

        await Task.WhenAll(KindLines.Where(k => string.IsNullOrEmpty(only) || k.Key.Contains(only, StringComparison.OrdinalIgnoreCase)).Select(async line =>
        {
            var transcript = string.Join("\n", line.Thread.TakeLast(4).Select(t => WorldStream.Clip(t, 260)));
            var questions = PromiseRules.Questions(line.Speaker, line.Other, new List<Desire>(), now);
            questions["coming"] = new NoulQuestion($"In their last message, {line.Speaker} says they will come over to where {line.Other} is, now or very soon (for example 'on my way', 'coming down', 'be right there', 'see you in a sec').");
            var reads = (await Task.WhenAll(Enumerable.Range(0, samples).Select(async _ =>
            {
                await Lanes.WaitAsync(bench.Cancellation);
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    cts.CancelAfter(CallBudget);
                    return await judge.AskAsync(transcript, questions, cts.Token);
                }
                catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
                {
                    log.LogWarning("A call was lost ({Line}): {Why}", line.Key, ex.Message.Split('\n')[0]);
                    return null;
                }
                finally { Lanes.Release(); }
            }))).OfType<SystemOneAnswers>().ToList();

            var picks = reads.Select(a => a.Noul("coming", 0) >= Coming.Threshold ? PromiseRules.Come : PromiseRules.Top(a, "kind", PromiseRules.Do)).ToList();
            var kinds = new[] { PromiseRules.Come, PromiseRules.Answer, PromiseRules.Do }
                .ToDictionary(k => k, k => reads.Count == 0 ? 0 : Math.Round(reads.Average(a => a.Choices.TryGetValue("kind", out var d) ? d.GetValueOrDefault(k) : 0), 2));
            var promise = reads.Count == 0 ? 0 : reads.Average(a => a.Noul("promise", 0));
            lock (gate)
            {
                foreach (var p in picks) confusion[$"{line.Kind}→{p}"] = confusion.GetValueOrDefault($"{line.Kind}→{p}") + 1;
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{line.Key,-28} label {line.Kind,-6} p(promise) {promise:F2}  kind {string.Join(" ", kinds.Select(kv => $"{kv.Key}={kv.Value:F2}"))}  picks {string.Join(",", picks)}"));
                bench.Observe(line.Key, new { label = line.Kind, promise = Math.Round(promise, 2), kinds, picks, said = line.Thread[^1] });
            }
        }));

        foreach (var (k, c) in confusion.OrderBy(kv => kv.Key)) Console.WriteLine($"TOTAL {k,-16} {c}");
        bench.Observe("confusion", confusion);
    }
}
