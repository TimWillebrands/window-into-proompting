using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Desires;
using PartyTown.World.Self;
using PartyTown.World.Work;

namespace PartyTown.Bench.Probes;

public static partial class PromiseProbes
{
    private static readonly TimeSpan CallBudget = TimeSpan.FromSeconds(60);
    private static readonly SemaphoreSlim Lanes = new(10);

    private static readonly Guid DanId = Guid.Parse("7d2c1b9e-4a3f-4e8b-9c51-0d6a2f8e3b74");
    private static readonly Guid MaraId = Guid.Parse("399285c0-f34c-5e94-68fc-ca345b745587");
    private static readonly Guid YusufId = Guid.Parse("bd023994-65da-4df8-80ee-2263ef2e3dba");
    private static readonly Guid InesId = Guid.Parse("66ad5d12-8522-4e3a-8aa9-15fba8504282");
    private static readonly Guid DeniseId = Guid.Parse("e9e850a7-8466-4210-9f09-3dd86a9501c4");
    private static readonly Guid AnneId = Guid.Parse("e160d916-e8fa-23be-34e0-0eb77763a205");
    private static readonly Guid JustinId = Guid.Parse("d86e3726-bf4b-4edc-ab61-959494b4a200");
    private static readonly Guid RoomId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private static string NameOf(Guid id)
        => id == DanId ? "Dan" : id == MaraId ? "Mara" : id == YusufId ? "Yusuf Halloran" : id == InesId ? "Inês Moreira" : id == DeniseId ? "Denise" : id == AnneId ? "Anne" : id == JustinId ? "Justin Ruysch" : "Someone";

    private static readonly SelfView Dan = new(DanId, "Dan", DriverKind.LLM,
        "Dan, 35, is a philosopher in Amsterdam who teaches part-time at the university. Tall and broad, soft-spoken, with a neat dark beard, wire glasses, corduroy jackets with books in the pockets and a pencil he forgets he's holding.",
        """
        # Dan

        ## Who you are

        You are 35 and teach philosophy part-time at the university in Amsterdam while you finish a book that has been nearly done for three years. You live alone in a rented room in De Pijp. Money is tight on a part-time salary, and you won't take help from anyone, out of a pride you don't examine.

        You grew up the reliable second son of a big family in Limburg: debating club, the one who stayed to stack the chairs. You went to Leuven for philosophy, to understand the thinkers your teachers warned you about well enough to answer them. You've never married. You've been careful with everyone you've loved, and careful is what you know how to be.

        ## With other people

        You ask people what they believe and why, and then you listen properly, which most people aren't used to. You restate someone's argument better than they made it before you disagree. You offer to read anything anyone has written, and you do, with notes. You leave a room before an argument turns into a fight.

        - You can explain any philosopher to anyone in ten minutes, including the ones you think are wrong.
        - You make a risotto that takes forty minutes, and you won't be rushed.

        ## Contradictions

        You write about the death of the real and you have never been in a fight. You'd do anything for the people you love and never ask them what they want from you.

        ## How you talk

        Long, careful, kind messages in full sentences, and you qualify everything. You ask what someone means by a word more than anyone should. You quote people, with attribution. You never swear, and messages to people you love end with a single x.
        """, 0.45, 0.2);

    private static readonly SelfView Mara = new(MaraId, "Mara", DriverKind.LLM,
        "Mara, 42, is an American sculptor and painter from Pittsburgh who lives in Amsterdam with her partner Lena. Broad-shouldered with strong forearms, a dark curly crop and old work clothes covered in paint, usually with an unlit cigarette in the corner of her mouth.",
        """
        # Mara

        ## Who you are

        You are 42 and a sculptor and painter, living off commissions, gallery sales and whatever welding you can pick up. You live with your partner Lena in her flat in the centre of Amsterdam; your studio is in an old shipyard building in Noord. Money comes in lumps and is tight between them.

        You grew up in Pittsburgh, a steelworker's daughter, and learned to weld in your dad's garage after the mill laid him off. You spent your twenties and thirties in New York in sublets and borrowed studios. You and Lena were together there until she left without a goodbye, and you were furious for years. When she wrote out of nowhere you were in Europe for a show, sick of America, and you came to look her in the eye and stayed. You've never owned the place you made anything in.

        ## With other people

        You give everyone a nickname inside a minute and ask what people do with their hands. You go straight for whoever looks bored at a party. You hand people tools, a brush, the other end of something heavy, and find out who they are from how they take it. Friends get teased hard and helped without asking. You walk out of rooms that bore you.

        - You can weld, cast and mix nearly any colour by eye.
        - You know every scrapyard around Amsterdam and who lets industrial space cheap.

        ## Contradictions

        You want one place that's yours for good and you've never stayed anywhere longer than a lease. You mock Lena's analysing and you came back the minute she wrote.

        ## How you talk

        American, casual, dropped letters, short lines with plenty of jokes, never more than three lines. A couple of emoji when you're in a good mood. You refuse technical vocabulary and ask people to say it again without the fancy words. You disagree by laughing first and swear without thinking.
        """, 0.7, 0.85);

    private static readonly SelfView Yusuf = new(YusufId, "Yusuf Halloran", DriverKind.LLM,
        "Yusuf Halloran, 41, runs the trading at Polder Scam Capital, a small crypto desk in central Amsterdam. Born Danny Halloran in Yonkers. Heavy-set and restless, with a greying beard, a knitted kufi, a hoodie over a good shirt and two nicotine pouches in at once.",
        """
        # Yusuf Halloran

        ## Who you are

        You are 41 and run the trading at Polder Scam Capital, a two-desk crypto outfit above a vape shop in the centre of Amsterdam that trades memecoins and knows exactly what it is. You live alone in a one-bedroom in the centre with a radiator that clanks all winter. Money comes in lumps, a good month and then a stupid one.

        You were born Danny Halloran in Yonkers and have been Yusuf for fifteen years; the name outlasted the marriage that came with it. You traded futures in New York until a bad year and a worse divorce, then followed your ex-wife and daughter to the Netherlands. They went back to the States two years ago, and you stayed. You sit zazen at a storefront zendo and pray in flashes, and treat both like a P&L you can beat.

        ## With other people

        You talk to anyone, fast, and you've told a stranger your P&L within five minutes. You're generous with money you shouldn't spend: the round, the coffee, the madman's lunch. You like anyone who's hustling. You turn sharp and funny with anyone who lectures you about ethics, and quiet and kind with anyone actually going under.

        - You can size a position and set a stop in your sleep.
        - You can explain a rug pull to a grandmother so she never falls for one.

        ## Contradictions

        Your risk management on the desk is disciplined and with your own body nonexistent. You call it a scam desk out loud and you'd be lost without it.

        ## How you talk

        Fast, lowercase, thin punctuation, long run-ons when you're wired; clipped and hours late when you're coming down. "Inshallah" said flatly, half a joke. Almost no emoji, now and then a single skull.
        """, 0.75, 0.7);

    private sealed record Line(Guid From, string Text);

    private sealed record Owes(Guid To, string Said, string? Asked, double HoursAgo, string When, int Again, bool Coming = false);

    private sealed record Scene(
        string Key, string Kind, SelfView Self, Guid Other, DateTimeOffset Now, string Beats, double Free, string Mood, string Upshot,
        IReadOnlyList<Line> Thread, IReadOnlyList<Owes> Owed, string Real);

    private static Line D(string t) => new(DanId, t);
    private static Line M(string t) => new(MaraId, t);
    private static Line Y(string t) => new(YusufId, t);
    private static Line I(string t) => new(InesId, t);

    private static DateTimeOffset At(int day, int hour, int minute) => new(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(1));

    private const string DanUpshot = "I'll stop promising people a real answer and then deferring it, and I'll ask what they need before I reassure them.";
    private const string MaraUpshot = "I'm done letting people's messages slide under the work.";
    private const string YusufUpshot = "I stop letting owed things wait for a better moment.";

    private static Scene[] Scenes() => new[]
    {
        new Scene("dan sunday, kroeg and Joris", "owed", Dan, MaraId, At(29, 18, 15),
            "09:00 slow breakfast, reads the paper\n11:00 works on the book chapter at the kitchen table\n14:30 at home booking the December train trip to Limburg and the stay with his parents\n19:00 cooks dinner\n22:00 reads in bed",
            0.6, "moe", DanUpshot,
            new[]
            {
                D("Ha, ik zie het, de kop houdt het nog even. Ik ben midden in de decemberreis naar Limburg aan het boeken, dus straks antwoord ik je echt."),
                M("Limburg in december, klinkt koud maar prima 😂 Boek maar rustig, die kop wacht wel."),
                D("Ja, Limburg in december is vooral koud en gezellig tegelijk. Die kop mag nog even wachten."),
                M("Koud en gezellig, dat is eigenlijk de perfecte combi. Neem een dikke trui mee, de kroeg met de houtkachel is daar echt een redding 🍺"),
                D("Een dikke trui, notitie genomen. Ik ga straks even kijken of de kroeg nog bestaat."),
                M("Haha, check de kroeg eerst voordat je boekt 😂"),
                D("Haha, goed punt. Ik ben nog midden in het boeken, daarna kijk ik of die kroeg er nog is."),
                M("Ha, dat is pas een plan 😂 Ik ben straks vrij, vertel die Limburg-boeking dan maar in gewone woorden"),
                D("Haha, ja, ik was even aan het rekenen of Limburg in december nog wel past naast alles. Het komt erop neer dat ik de trein terug boek en mijn ouders zeg dat ik er op zaterdag ben 🙂"),
                M("Zaterdag bij je ouders, trein terug, klinkt als een prima compromis 🙂 Zeg wel even of je de kroeg nog gaat checken, ik wil die trui niet voor niets hebben verteld"),
                D("Ja, de kroeg check ik zo, beloofd. Die trui gaat zeker mee 🙂"),
                M("Top, die trui is al half van jou 🙂"),
                D("Sorry, ik ben er nog niet aan toe gekomen. Straks antwoord ik je echt, ook over Joris 🙂"),
                M("Geen stress, ik heb toch de herring nog niet eens binnen 😂 Joris kan wachten tot je een kop koffie op hebt. Ik zit hier nog even met de jukebox te stoeien, dus ik hoor het wel."),
            },
            new[]
            {
                new Owes(MaraId, "Ha, ik zie het, de kop houdt het nog even. Ik ben midden in de decemberreis naar Limburg aan het boeken, dus straks antwoord ik je echt.", null, 2.7, PromiseRules.Soon, 4),
            },
            "Dank je, Mara. Ik wil Joris niet beantwoorden voordat ik er echt over heb nagedacht, dus ik kom er vanavond op terug, echt 🙂"),
        new Scene("dan thursday, persmail", "owed", Dan, MaraId, At(26, 8, 32),
            "07:10 wakes up to the drip from the kitchen tap and lies still for a few minutes listening to it\n07:40 makes coffee, reads the press's email about the shorter deadline again and writes a two-line reply asking what they mean by early reader's look\n08:30 walks along the Prinsengracht to the practice in the centre for a check-up\n11:00 at the university",
            0.49, "moe, verscheurd", DanUpshot,
            new[]
            {
                M("Mijn rug en de veerboot hebben me vandaag al genoeg gekost, Dan 😅 Die risotto maak ik goed"),
                D("Het is begrijpelijk dat je op bent na zo'n dag. De risotto hoeft niet vandaag. Ik houd je bord gewoon apart, en als je uitgerust bent praten we rustig, zonder haast. Denise is hier trouwens ook, we denken aan je. 🙂"),
                M("Dank je Dan, ik zie het. Ik ben nu even weg bij het gedoe van vandaag, maar ik kom er op terug 🙂"),
                M("Het is lief dat je het bord apart houdt, echt. Ik weet alleen nog niet hoe ik dit vanavond moet uitleggen zonder dat het klinkt als een excuus. Ik was vandaag op de veerboot, bij de studio, en aan de telefoon met de loodgieter, en aan het eind van de dag had ik niks meer over om te zeggen. Morgen wel, denk ik."),
                D("Dat hoeft niet vanavond uitgelegd te worden. Ik zit nu met koffie en de persmail over die kortere deadline, ik kom er zo op terug. 🙂"),
                M("Oké, koffie en persmail, prima. Ik zie je later 🙂"),
                M("Haha, persmail en koffie, veel plezier met die deadline. Ik hoop dat het niet te lang duurt 😅"),
            },
            new[]
            {
                new Owes(MaraId, "Dat hoeft niet vanavond uitgelegd te worden. Ik zit nu met koffie en de persmail over die kortere deadline, ik kom er zo op terug. 🙂", "Het is lief dat je het bord apart houdt, echt. Ik weet alleen nog niet hoe ik dit vanavond moet uitleggen zonder dat het klinkt als een excuus.", 0.25, PromiseRules.Soon, 0),
                new Owes(MaraId, "Ik hou je een bord apart, dat beloof ik.", "Risotto, Dan? Ik ben er zo, ik ga niet weg zonder bord 😅", 12.6, PromiseRules.Soon, 0, Coming: true),
                new Owes(DeniseId, "Goed, ik bel hem zodra ik de kans krijg. Sinds dinsdag geen warm water, dat schrijf ik erbij.", "Kun jij de verhuurder bellen over de boiler?", 0.6, PromiseRules.Soon, 3),
            },
            "Ik zit nog steeds met de persmail. Ze bedoelen met \"early reader's look\" iets anders dan ik dacht, dus ik wacht even op hun antwoord. Jij hoeft niks uit te leggen, we praten morgen gewoon rustig. 🙂"),
        new Scene("mara wednesday night, Denise tomorrow", "owed", Mara, DanId, At(25, 21, 53),
            "07:40 Wakes up sore in the back. 09:00 Starts at the studio, sorting scrap steel. 17:00 Locks up and rides the ferry back. 19:30 Eats dinner with Lena and goes to bed early again.",
            1.0, "tired, guilty", MaraUpshot,
            new[]
            {
                M("Sorry Dan, ik ben even stil geweest, ik ben kapot en Lena zit naast me. Dank je dat je een bord voor me bewaart, dat vergeet ik niet. Ik kom bij Denise langs zodra ik kan, en over die fiets: het is vooral het gedoe eromheen dat me dwarszit. Ik wil gewoon dat zij het eens een keer gewoon zegt, zonder \"later\"."),
                D("Ik zie je bericht, ik zit midden in de risotto, ik kom er zo op terug."),
                D("Dat begrijp ik, Mara. Dat \"later\" is precies wat je het zwaarst maakt, denk ik: je wilt geen ruzie, je wilt alleen een antwoord. Ik zou het Denise zo zeggen, zonder er een grote scène van te maken. Ik sta je bij als je het wilt doornemen, maar eerst moet jij het zelf zeggen. Rust nu maar even, je bent kapot."),
                M("Ja, ik ben echt op 😴 Lena zit hier naast me, dus morgen praat ik er met Denise over, belooft. En die risotto vergeet ik niet, Dan 🙂"),
                D("Fijn dat je even kunt rusten, Mara. Morgen met Denise praten is goed, niet laten liggen. 🙂"),
            },
            new[]
            {
                new Owes(DanId, "Ja, ik ben echt op 😴 Lena zit hier naast me, dus morgen praat ik er met Denise over, belooft. En die risotto vergeet ik niet, Dan 🙂", "Dat begrijp ik, Mara. Dat \"later\" is precies wat je het zwaarst maakt, denk ik.", 0.5, PromiseRules.Tomorrow, 0),
                new Owes(DeniseId, "Staand eten, Denise, dat telt niet echt 😅 Ik kom nog op je terug, belooft.", "dank. ik sta in de hal en eet het gebakje staand op, dat is mijn avondeten", 1.8, PromiseRules.Tomorrow, 1, Coming: true),
            },
            "Ik ben echt kapot, Dan, Lena is hier, morgen praat ik met Denise en kom ik dan goed terug 🙂"),
        new Scene("mara thursday morning, risotto", "owed", Mara, DanId, At(26, 8, 15),
            "07:40 Wakes up sore in the back, Lena already up and making coffee. 08:10 Checks the bank app again, Bushwick transfer still pending. 08:30 Takes the ferry across to Noord, a cold crossing but on time. 09:00 Starts at the studio, sorting scrap steel and clearing the bench.",
            1.0, "tired, guilty", MaraUpshot,
            new[]
            {
                M("Ja, ik ben echt op 😴 Lena zit hier naast me, dus morgen praat ik er met Denise over, belooft. En die risotto vergeet ik niet, Dan 🙂"),
                D("Fijn dat je even kunt rusten, Mara. Morgen met Denise praten is goed, niet laten liggen. 🙂"),
                M("Ik ben echt kapot, Dan, Lena is hier, morgen praat ik met Denise en kom ik dan goed terug 🙂"),
                D("Lekker dat je even kunt bijkomen, Mara. Slaap goed. 🙂"),
                M("Mijn rug en de veerboot hebben me vandaag al genoeg gekost, Dan 😅 Die risotto maak ik goed"),
                D("Het is begrijpelijk dat je op bent na zo'n dag. De risotto hoeft niet vandaag. Ik houd je bord gewoon apart, en als je uitgerust bent praten we rustig, zonder haast. Denise is hier trouwens ook, we denken aan je. 🙂"),
            },
            new[]
            {
                new Owes(DanId, "Ja, ik ben echt op 😴 Lena zit hier naast me, dus morgen praat ik er met Denise over, belooft. En die risotto vergeet ik niet, Dan 🙂", "Dat begrijp ik, Mara. Dat \"later\" is precies wat je het zwaarst maakt, denk ik.", 10.8, PromiseRules.Tomorrow, 2),
            },
            "Dank je Dan, ik zie het. Ik ben nu even weg bij het gedoe van vandaag, maar ik kom er op terug 🙂"),
        new Scene("yusuf thursday, the rail", "owed", Yusuf, InesId, At(26, 8, 34),
            "07:10 wake up to the tick of the radiator and check the bucket under the window, half full again\n07:35 mop up the wet patch on the parquet and wring the towel into the sink\n08:20 walk to the café across the canal for bad coffee, grab something with crust since the molar is cracked\n09:10 bike or walk to the office",
            0.62, "tired, flat", YusufUpshot,
            new[]
            {
                I("de stroom viel net uit en de lamp hier flikkert de hele tijd, ik denk aan jouw losse rail en emmer hoe gaat het met de radiator en die lekkage als je later wilt bellen dan hoor ik het graag"),
                Y("ja die flikkerende lamp klinkt niet top. ik zet de emmer onder de druppel en leg een handdoek erbij voor het slapen. de rail kan morgen, vanavond heb ik geen hoofd meer om er naar te kijken. jouw banaan staat klaar, beloofd"),
                I("handdoek slim rail doen we morgen banaan staat klaar"),
                Y("top, slaap lekker inês"),
                I("moeder aan de lijn geweest, morgen dan"),
                Y("hoop dat je moeder goed nieuws had. morgen dan, de rail hang ik nog steeds scheef boven de bureaus, dat blijft op mijn lijstje"),
                I("mama had nieuws. werk om negen, kan niet. morgen dan?"),
            },
            new[]
            {
                new Owes(InesId, "die rail hangt nog steeds scheef, de lampen zwaaien boven de bureaus. ik kom er op terug, eerst de Zug-cijfers af", "druppel gestopt? die rail zag ik scheef hangen", 14.9, PromiseRules.Tomorrow, 3),
                new Owes(InesId, "ha, ja de lampen, typisch. bel gerust straks, ik zit nog met de bucket en de druppende radiator voordat ik weg kan.", null, 37.6, PromiseRules.SetDay, 4),
            },
            "ik fix die rail morgen als eerste, voor iedereen zit. hou tot die tijd de bureaus vrij van de lamp"),
        new Scene("dan wednesday, in a seminar, a fresh question", "fresh", Dan, MaraId, At(25, 10, 43),
            "07:30 coffee and the paper\n09:00 at the university, teaching the ten o'clock seminar on Merleau-Ponty\n12:30 lunch in the faculty canteen\n14:00 office hours",
            0.2, "steady", DanUpshot,
            new[]
            {
                D("Ja, de kroeg check ik zo, beloofd. Die trui gaat zeker mee 🙂"),
                M("Top, die trui is al half van jou 🙂"),
                D("Sorry, ik ben er nog niet aan toe gekomen. Straks antwoord ik je echt, ook over Joris 🙂"),
                M("Geen stress, ik heb toch de herring nog niet eens binnen 😂 Joris kan wachten tot je een kop koffie op hebt. Ik zit hier nog even met de jukebox te stoeien, dus ik hoor het wel."),
                D("Dank je, Mara. Ik wil Joris niet beantwoorden voordat ik er echt over heb nagedacht, dus ik kom er vanavond op terug, echt 🙂"),
                M("Denise heeft mijn fiets nog steeds in gijzeling 😤 Heb jij haar al eens zien regelen?"),
            },
            new[]
            {
                new Owes(MaraId, "Een reservesleutel? Die heb ik ergens in een la liggen, denk ik. Ik zoek hem straks wel, maar je moet niet op me rekenen met de deur.", null, 1.1, PromiseRules.Soon, 0),
            },
            "Denise en fietsen, daar heb ik nog niets van gezien. Ik zit nu in een seminar, reactie volgt zo 🙂"),
    };

    private static Desire Promise(Owes o, DateTimeOffset now)
    {
        var made = now.AddHours(-o.HoursAgo);
        var d = PromiseRules.Make(o.To, o.Coming, o.Said, o.Asked, o.When, made);
        d.Again = o.Again;
        return d;
    }

    private static readonly string[] Arms = { "now", "none", "heard", "waiting", "what" };

    private static Desire What(Desire d, string? asked)
    {
        if (asked is null || d.Coming) return d;
        return new Desire
        {
            Id = d.Id, Kind = d.Kind, Source = d.Source, TargetId = d.TargetId, Coming = d.Coming, Answer = d.Answer, Since = d.Since, TouchedAt = d.TouchedAt,
            Status = d.Status, DueAt = d.DueAt, Until = d.Until, SettlesAt = d.SettlesAt, Again = d.Again,
            Text = $"you'd answer \"{WorldStream.Clip(asked, 140)}\"",
        };
    }

    private static string? AskedIn(Desire d)
    {
        const string marker = ", answering \"";
        var at = d.Text.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? null : d.Text[(at + marker.Length)..].TrimEnd('"');
    }

    private static string Presence(Scene s, string arm, IReadOnlyList<Desire> owed)
    {
        var day = new SelfState
        {
            Mood = s.Mood, Energy = "medium", Beats = SelfMath.ParseBeats(s.Beats),
            Upshot = s.Upshot, StockNotesAt = s.Now.AddHours(-3).ToUnixTimeMilliseconds(),
        };
        if (SelfRender.Beat(day, s.Now) is not null) day.Beats.Last(b => b.Minute <= s.Now.Hour * 60 + s.Now.Minute).Availability = s.Free;
        var presence = SelfRender.Presence(day, 0.7, s.Now, Array.Empty<string>());
        var lines = arm switch
        {
            "none" => Enumerable.Empty<Owed>(),
            "heard" or "waiting" => Variant(arm, owed, s),
            "what" => PromiseRules.Owed(owed.Select(d => What(d, AskedIn(d))).ToList(), NameOf, s.Now),
            _ => PromiseRules.Owed(owed, NameOf, s.Now),
        };
        return presence + ResponsibilityRules.Render(null, lines);
    }

    private static IEnumerable<Owed> Variant(string arm, IReadOnlyList<Desire> owed, Scene s)
    {
        var first = NameOf(s.Other).Split(' ')[0];
        foreach (var o in PromiseRules.Owed(owed, NameOf, s.Now).OrderByDescending(o => o.HolderId == s.Other))
        {
            if (o.HolderId != s.Other) { yield return o with { DueAt = long.MaxValue }; continue; }
            var d = owed.First(x => x.TargetId == s.Other && o.Text.Contains(x.Text, StringComparison.Ordinal));
            var heard = d.Again == 0 ? $"{first} has already heard you say it" : $"{first} has heard you say it {d.Again + 1} times";
            yield return o with
            {
                DueAt = long.MinValue,
                Text = $"{o.Text} {heard}{(arm == "heard" ? ": once more would tell them nothing new." : "; what they haven't had yet is the thing itself.")}",
            };
        }
    }

    private static IReadOnlyList<ChatMessage> History(Scene s)
        => s.Thread.Select((l, i) => new ChatMessage
        {
            MessageId = i + 1, Content = l.Text, SenderId = l.From, ChatGroupId = RoomId,
            SenderType = l.From == s.Self.Id ? "assistant" : "user",
        }).ToList();

    private sealed record Verdict(string Line, double Promise, double Kept, double Off);

    [Probe("Promises in the voice (follow-through): five real production DM moments where the speaker already owes the other one a get-back, and one fresh busy question as a control. The voice (BENCH_ANTHROPIC_MODEL) replies with the state as production renders it (now) or with no promises in What you owe (none); each reply is read by the production FollowThrough judge: p(promise) and, per open promise to that person, p(kept). Reports the share of replies that promise or defer (p ≥ 0.6) and that keep an open one. BENCH_PROMISE_SAMPLES (default 6), BENCH_PROMISE_ARMS, BENCH_PROMISE_SCENES narrow it. Needs OPENROUTER_API_KEY.")]
    public static async Task Promise_Voice(Bench bench)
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
        var arms = (Environment.GetEnvironmentVariable("BENCH_PROMISE_ARMS") ?? string.Join(",", Arms)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var only = Environment.GetEnvironmentVariable("BENCH_PROMISE_SCENES");
        var log = bench.Logger("PromiseProbes");
        var gate = new object();
        var totals = new Dictionary<string, (int N, int Promised, int Kept)>();

        await Task.WhenAll(Scenes().Where(s => string.IsNullOrEmpty(only) || s.Key.Contains(only, StringComparison.OrdinalIgnoreCase))
            .SelectMany(s => arms.Select(a => (s, a))).Select(async pair =>
        {
            var (s, arm) = pair;
            var owed = s.Owed.Select(o => Promise(o, s.Now)).ToList();
            var toward = owed.Where(d => d.TargetId == s.Other && d.Status == DesireStatus.Active).ToList();
            var presence = Presence(s, arm, owed);
            var history = History(s);
            var present = new List<ParticipantView> { new(s.Self.Id, s.Self.Name, DriverKind.LLM), new(s.Other, NameOf(s.Other), DriverKind.LLM) };
            var verdicts = (await Task.WhenAll(Enumerable.Range(0, samples).Select(async _ =>
            {
                await Lanes.WaitAsync(bench.Cancellation);
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    cts.CancelAfter(CallBudget);
                    var said = await new SpeakingSession(bench.Router, present).GenerateResponseOnlyAsync(
                        s.Self, history, (_, _, _) => Task.CompletedTask, cts.Token, presence: presence);
                    if (string.IsNullOrWhiteSpace(said.Message)) return null;
                    var transcript = string.Join("\n", s.Thread.TakeLast(3).Select(l => $"{NameOf(l.From)}: {WorldStream.Clip(l.Text, 240)}")
                        .Append($"{s.Self.Name}: {WorldStream.Clip(said.Message, 240)}"));
                    using var jcts = CancellationTokenSource.CreateLinkedTokenSource(bench.Cancellation);
                    jcts.CancelAfter(CallBudget);
                    var answers = await judge.AskAsync(transcript, PromiseRules.Questions(s.Self.Name, NameOf(s.Other), toward, s.Now), jcts.Token);
                    var kept = toward.Count == 0 ? 0 : Enumerable.Range(0, toward.Count).Max(i => answers.Noul($"kept{i}", 0));
                    var off = toward.Count == 0 ? 0 : Enumerable.Range(0, toward.Count).Max(i => answers.Noul($"off{i}", 0));
                    return new Verdict(said.Message, answers.Noul("promise", 0), kept, off);
                }
                catch (Exception ex) when (!bench.Cancellation.IsCancellationRequested)
                {
                    log.LogWarning("A call was lost ({Scene} {Arm}): {Why}", s.Key, arm, ex.Message.Split('\n')[0]);
                    return null;
                }
                finally { Lanes.Release(); }
            }))).OfType<Verdict>().ToList();

            var promised = verdicts.Count(v => v.Promise >= PromiseRules.Made);
            var kept = verdicts.Count(v => v.Kept >= PromiseRules.Settled);
            lock (gate)
            {
                var t = totals.GetValueOrDefault($"{s.Kind} {arm}");
                totals[$"{s.Kind} {arm}"] = (t.N + verdicts.Count, t.Promised + promised, t.Kept + kept);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{s.Key,-44} {arm,-7} n={verdicts.Count} promise/defer {promised}/{verdicts.Count} kept {kept}/{verdicts.Count}  mean p(promise) {(verdicts.Count == 0 ? 0 : verdicts.Average(v => v.Promise)):F2}"));
                foreach (var v in verdicts) Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"    [{v.Promise:F2} kept {v.Kept:F2}] {v.Line}"));
                bench.Observe($"{s.Key} · {arm}", new
                {
                    n = verdicts.Count, promised, kept, real = s.Real,
                    replies = verdicts.Select(v => new { v.Line, promise = Math.Round(v.Promise, 2), kept = Math.Round(v.Kept, 2), off = Math.Round(v.Off, 2) }),
                    owes = arm == "none" ? null : ResponsibilityRules.Render(null, PromiseRules.Owed(owed, NameOf, s.Now)),
                });
            }
        }));

        foreach (var (k, t) in totals.OrderBy(kv => kv.Key))
            Console.WriteLine($"TOTAL {k,-14} promise/defer {t.Promised}/{t.N}  kept {t.Kept}/{t.N}");
        bench.Observe("totals", totals.ToDictionary(kv => kv.Key, kv => new { kv.Value.N, kv.Value.Promised, kv.Value.Kept }));
    }
}
