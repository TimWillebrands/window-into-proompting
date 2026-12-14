using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace BackendTest;

public class MullingTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 21, 0, 0, TimeSpan.Zero);

    private static long Ago(double minutes) => Now.AddMinutes(-minutes).ToUnixTimeMilliseconds();


    private static MindSnapshot Mind(params MindEntry[] entries) => new() { Entries = entries.ToList() };

    [Theory]
    [InlineData(1.0, 1.0, true, 1.0)]
    [InlineData(1.0, 0.0, true, 0.35)]
    [InlineData(1.0, 0.5, true, 0.675)]
    [InlineData(1.0, 1.0, false, 1.0 / 3)]
    [InlineData(0.5, 1.0, true, 0.25)]
    [InlineData(0.5, 0.5, true, 0.16875)]
    [InlineData(0.0, 1.0, true, 0.0)]
    [InlineData(1.0, 1.4, true, 1.0)]
    public void Chance_IsRipenessSquared_TimesAShareSetByWhatWeighs_AndAThirdWhenNothingIsNew(double ripe, double weighing, bool fresh, double chance)
        => Assert.Equal(chance, Mulling.Chance(ripe, weighing, fresh), 6);

    [Theory]
    [InlineData(Bent.Autist)]
    [InlineData(Bent.Schizo)]
    public void Inward_MullsMoreReadily_ButNotThroughStalenessOrBackoff(Bent bent)
    {
        var axes = BentRules.Axes(bent);
        var ordinary = Mulling.Chance(1, 0.5, true, BentRules.Axes(Bent.Normie));
        var fresh = Mulling.Chance(1, 0.5, true, axes);
        Assert.True(fresh > ordinary);
        Assert.Equal(fresh / 3, Mulling.Chance(1, 0.5, false, axes), 6);
        Assert.Equal(fresh / 4, Mulling.Chance(Mulling.Ripe(Mulling.Window, 1), 0.5, true, axes), 6);
        Assert.Equal(1, Mulling.Chance(1, 1, true, axes));
    }

    [Theory]
    [InlineData(Bent.Autist)]
    [InlineData(Bent.Schizo)]
    [InlineData(Bent.Narcissist)]
    public void Residue_AnotherLineCanStaySooner_ButNotRightAway(Bent bent)
    {
        var axes = BentRules.Axes(bent);
        Assert.False(Residue.May(Ago(30), Now, axes));
        Assert.True(Residue.May(Ago(80), Now, axes));
        Assert.False(Residue.May(Ago(80), Now, BentRules.Axes(Bent.Normie)));
        Assert.False(Residue.May(Ago(100), Now, BentRules.Axes(Bent.Psycho)));
        Assert.True(Residue.May(Ago(120), Now, BentRules.Axes(Bent.Psycho)));
    }

    [Fact]
    public void Residue_FocusFollowsTheStrongerLineButStillAllowsNothing()
    {
        var answers = new SystemOneAnswers();
        answers.Choices["stay"] = new() { ["1"] = 0.75, [Residue.Nothing] = 0.25 };
        int LetGo(Bent bent) => Enumerable.Range(0, 100)
            .Count(i => Residue.Pick(answers, "stay", 1, new Random(i), BentRules.Axes(bent)) is null);

        var usual = LetGo(Bent.Unset);
        Assert.InRange(LetGo(Bent.Autist), 1, usual - 1);
        Assert.True(LetGo(Bent.Schizo) > usual);
    }

    [Fact]
    public void Question_AsksWhatWeighsOnThem()
        => Assert.Equal("Something is weighing on Mara's mind right now.", ((NoulQuestion)Mulling.Question("Mara")).Instructions);

    [Theory]
    [InlineData(0, 20, 0.5)]
    [InlineData(0, 40, 1)]
    [InlineData(1, 40, 0.5)]
    [InlineData(2, 80, 0.5)]
    [InlineData(4, 180, 0.5)]
    [InlineData(9, 180, 0.5)]
    public void Ripe_ComesBackOverAWindow_ThatEachFruitlessMullDoubles_UpToSixHours(int fruitless, double minutes, double ripe)
        => Assert.Equal(ripe, Mulling.Ripe(TimeSpan.FromMinutes(minutes), fruitless), 6);

    [Fact]
    public void Window_StartsAtFortyMinutes_AndIsCappedAtSixHours()
    {
        Assert.Equal(TimeSpan.FromMinutes(40), Mulling.WindowAfter(0));
        Assert.Equal(TimeSpan.FromMinutes(160), Mulling.WindowAfter(2));
        Assert.Equal(Mulling.LongestWindow, Mulling.WindowAfter(4));
        Assert.Equal(TimeSpan.FromHours(6), Mulling.WindowAfter(40));
    }

    [Fact]
    public void Ripeness_NeverMulled_IsFull_OtherwiseRunsFromTheLastMull()
    {
        Assert.Equal(1, Mulling.Ripeness(new MindSnapshot(), Now));
        Assert.Equal(0.5, Mulling.Ripeness(new MindSnapshot { MulledAt = Ago(20) }, Now), 6);
        Assert.Equal(0.25, Mulling.Ripeness(new MindSnapshot { MulledAt = Ago(20), MullFruitless = 1 }, Now), 6);
        Assert.Equal(0, Mulling.Ripeness(new MindSnapshot { MulledAt = Ago(-5) }, Now));
    }

    [Fact]
    public void Fresh_IsSomethingFromTheWorldSinceTheLastMull_NotTheirOwnThoughts()
    {
        var since = Ago(30);
        Assert.False(Mulling.Fresh(new MindSnapshot { MulledAt = since }));
        Assert.False(Mulling.Fresh(Mind(MindEntries.Thought("hm", "go", false, Ago(10)), MindEntries.Mull("hm", Ago(5))) with { MulledAt = since }));
        Assert.False(Mulling.Fresh(Mind(MindEntries.Body("hungry", Ago(40))) with { MulledAt = since }));
        Assert.True(Mulling.Fresh(Mind(MindEntries.Body("hungry", Ago(10))) with { MulledAt = since }));
        Assert.True(Mulling.Fresh(Mind(MindEntries.World("a tram breaks down", Ago(10), "k")) with { MulledAt = since }));
    }

    [Fact]
    public void May_OnlyOnAFirstLook_WithNoNudge_Awake()
    {
        Assert.True(Mulling.May(false, null, false));
        Assert.True(Mulling.May(false, " ", false));
        Assert.False(Mulling.May(true, null, false));
        Assert.False(Mulling.May(false, "Sparky waved at you", false));
        Assert.False(Mulling.May(false, null, true));
    }

    private static SelfState Full() => new()
    {
        Preoccupation = "whether the boat will be ready by spring",
        Threads = new List<string> { "the ferry timetable", "whether the boat will be ready by spring", "Pieter's birthday", "the leaking tap" },
        Upshot = "I'll stop asking Dan and check the figures myself.",
        UpshotAt = Ago(60),
        Own = "Your sister called: she's moving to Utrecht.",
        OwnAt = Ago(120),
    };

    [Fact]
    public void Offers_TakeEachSourceInTurn_AtMostFive_AndNeverAMemory()
    {
        var offers = Mulling.Offers(Full(), new MindSnapshot(), Now);

        Assert.Equal(Mulling.MaxOffers, offers.Count);
        Assert.Equal(
            new[]
            {
                "whether the boat will be ready by spring",
                "What happened in your own life 2 h ago: Your sister called: she's moving to Utrecht.",
                "What you came to when you last stopped to think it over: I'll stop asking Dan and check the figures myself.",
                "the ferry timetable",
                "Pieter's birthday",
            },
            offers.Select(o => o.Line));
        Assert.Equal("thread:whether the boat will be ready by spring", offers[0].Key);
        Assert.Equal(offers.Count, offers.Select(o => o.Key).Distinct().Count());
        Assert.DoesNotContain(offers, o => o.Key.StartsWith("memory:", StringComparison.Ordinal));
    }

    [Fact]
    public void Offers_FewSources_FewOffers_AndAStaleUpshotOrOldHappeningIsNone()
    {
        var self = new SelfState
        {
            Threads = new List<string> { "the ferry timetable" },
            Upshot = "I'll stop asking Dan.", UpshotAt = Ago(9 * 60),
            Own = "Your sister called.", OwnAt = Ago(13 * 60),
        };

        var offers = Mulling.Offers(self, new MindSnapshot(), Now);

        Assert.Equal(new[] { "thread:the ferry timetable" }, offers.Select(o => o.Key));
        Assert.Empty(Mulling.Offers(null, new MindSnapshot(), Now));
    }

    [Fact]
    public void Offers_LeaveOutWhatWasOfferedInTheLastSixHours_AndLetTheNextOneUp()
    {
        var mind = new MindSnapshot
        {
            Offered = new List<MindOffer>
            {
                new() { Key = "thread:the ferry timetable", At = Ago(5 * 60) },
                new() { Key = "thread:whether the boat will be ready by spring", At = Ago(7 * 60) },
            },
        };

        var offers = Mulling.Offers(Full(), mind, Now).Select(o => o.Line).ToList();

        Assert.DoesNotContain("the ferry timetable", offers);
        Assert.Equal("whether the boat will be ready by spring", offers[0]);
        Assert.Contains("Pieter's birthday", offers);
        Assert.Contains("the leaking tap", offers);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  (nothing) ")]
    [InlineData("(Nothing.)")]
    [InlineData("Nothing.")]
    [InlineData("none")]
    [InlineData("<thought>(nothing)</thought>")]
    public void Read_NothingComesToNothing(string? text) => Assert.Null(Mulling.Read(text));

    [Fact]
    public void Read_TrimsAndUnwrapsAThought_AndClipsToTheMullLength()
    {
        Assert.Equal("Maybe it was never about the boat.", Mulling.Read("  <thought>Maybe it was never about the boat.</thought>\n"));
        Assert.Equal("First this.\n\nThen that.", Mulling.Read("First this.\n\nThen that."));
        Assert.Equal(MindRules.MullMax + 1, Mulling.Read(new string('a', 2000))!.Length);
    }

    [Fact]
    public void Same_IsWordOverlapWithOneOfTheirLastThreeMulls()
    {
        var mind = Mind(
            MindEntries.Mull("Maybe the boat was never the point, I only wanted a reason to call Pieter.", Ago(400)),
            MindEntries.Mull("The ferry is late every Sunday and nobody says anything.", Ago(300)),
            MindEntries.Mull("I keep thinking about my sister moving away.", Ago(200)),
            MindEntries.Mull("Spring always comes sooner than I think.", Ago(100)));

        var earlier = Mulling.Earlier(mind);

        Assert.Equal(3, earlier.Count);
        Assert.Equal("Spring always comes sooner than I think.", earlier[0]);
        Assert.True(Mulling.Same("I keep thinking about my sister, moving away like that.", earlier));
        Assert.False(Mulling.Same("Maybe the boat was never the point; I only wanted a reason to call Pieter.", earlier));
        Assert.False(Mulling.Same("The kettle has a sound I never noticed before.", earlier));
    }

    [Fact]
    public void Ask_SaysTheirMindDrifts_OffersWhatCouldComeUp_AndLetsItGoWhereItGoes()
    {
        var ask = Mulling.Ask(Now, "at the Café", new[] { new MullOffer("a", "the ferry timetable"), new MullOffer("b", "Pieter's birthday") });

        var day = Now.ToLocalTime().ToString("dddd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith($"<happened at=\"{day}\">Nothing is asking anything of you right now at the Café, and your mind drifts.</happened>\n\n", ask);
        Assert.Contains("\n\nThings that could come up, if they are really on your mind:\n- the ferry timetable\n- Pieter's birthday\n\n", ask);
        Assert.Contains("one of these, something from earlier, or something else entirely", ask);
        Assert.Contains("a thought, not a decision", ask);
        Assert.Contains("two to four sentences", ask);
        Assert.Contains("don't make up things that happened", ask);
        Assert.DoesNotContain("one of these", Mulling.Ask(Now, null, Array.Empty<MullOffer>()));
        Assert.EndsWith("write only (nothing).", ask);
        Assert.DoesNotContain("Things that could come up", Mulling.Ask(Now, null, Array.Empty<MullOffer>()));
        Assert.Contains("right now, and your mind drifts", Mulling.Ask(Now, null, Array.Empty<MullOffer>()));
    }

    [Fact]
    public void Brief_IsTheirIdentity_AndSaysNobodyReadsTheirThoughts()
    {
        var brief = Mulling.Brief("You are Mara.");

        Assert.StartsWith("You are Mara.\n\n", brief.ReplaceLineEndings("\n"));
        Assert.Contains("nobody reads them", brief);
        Assert.Contains("in order", brief);
    }

    [Fact]
    public void AMull_IsNotSomethingLived_ForTheDiaryOrTakingStock()
    {
        var mull = new WorldActivity { Action = Mulling.Action, Summary = Mulling.Summary, Ts = Ago(10) };
        var post = new WorldActivity { Action = "post", Summary = "posted", Ts = Ago(10) };

        Assert.Equal(1, PartyTown.World.Apps.DiaryApp.Lived(new[] { mull, post }, null));
        Assert.False(TakingStock.Counts(mull));
        Assert.Equal(2, PartyTown.World.Work.Cdu.CduScreen.Health(new[] { mull, new WorldActivity { Action = "rest", Ts = Ago(5) } }, Now).Resting);
    }
}

public class LifeMindTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 21, 0, 0, TimeSpan.Zero);

    private static WorldActivity Did(string app, string action, string summary, string? thought, double minutesAgo, string? affordance = null)
        => new() { App = app, Action = action, Summary = summary, Thought = thought, Affordance = affordance, Ts = Now.AddMinutes(-minutesAgo).ToUnixTimeMilliseconds() };

    [Fact]
    public void Seed_TheirLastThoughtsOldestFirst_EachBeforeItsDeed_LeavingOutMessenger()
    {
        var own = new[]
        {
            Did("board", "post", "posted about the ferry", "someone will know", 5),
            Did("messenger", "dm", "to Sparky: \"the pier\"", "only Sparky knows", 10),
            Did("places", "walk", "walked to the Café", null, 15),
            Did("life", TakingStock.Action, TakingStock.Summary, "I'll stop asking Dan.", 20),
            Did("life", "rest", "thought better of it (Ask Pieter)", "I asked him already", 25, "messenger|open|x"),
            Did("life", "rest", "thought better of it (Post about the ferry)", "nobody reads it anyway", 30, "board|post|"),
        };

        var seeded = LifeMind.Seed(own);

        Assert.Equal(new[] { MindKinds.Thought, MindKinds.Deed, MindKinds.Stock, MindKinds.Thought, MindKinds.Deed }, seeded.Select(e => e.Kind));
        Assert.Equal(new[] { "nobody reads it anyway", "thought better of it (Post about the ferry)", "I'll stop asking Dan.", "someone will know", "posted about the ferry" }, seeded.Select(e => e.Text));
        Assert.True(seeded[0].Declined);
        Assert.False(seeded[3].Declined);
        Assert.True(seeded[3].Ts < seeded[4].Ts);
        Assert.Equal(own[0].Id.ToString("N"), seeded[4].Key);
        Assert.All(seeded, e => Assert.Null(e.Privy));
        Assert.DoesNotContain(seeded, e => e.Text.Contains("Pieter") || e.Text.Contains("Sparky"));
    }

    [Fact]
    public void Seed_KeepsTheLastTwelveWithAThought()
        => Assert.Equal(LifeMind.Seeded * 2, LifeMind.Seed(Enumerable.Range(1, 20).Select(i => Did("board", "post", $"post {i}", $"thought {i}", i))).Count);

    [Fact]
    public void World_OnlyWhatHappenedHereNearbyOrEverywhere_KeyedByTheHappening()
    {
        var raw = new WorldActivity { Summary = "x", Ts = 5 };
        var entries = LifeMind.World(new[]
        {
            (raw, new Happening("A tram breaks down.", 5, Guid.NewGuid(), "at the Café", HappeningNear.Here)),
            (new WorldActivity(), new Happening("Roadworks start.", 6, Guid.NewGuid(), "at the Market", HappeningNear.Nearby)),
            (new WorldActivity(), new Happening("Far away.", 7, Guid.NewGuid(), "at the Pier", HappeningNear.Away)),
            (new WorldActivity(), new Happening("A storm is coming.", 8, null, null, HappeningNear.Anywhere)),
        }).ToList();

        Assert.Equal(new[] { "Right here, at the Café: A tram breaks down.", "Nearby, at the Market: Roadworks start.", "A storm is coming." }, entries.Select(e => e.Text));
        Assert.Equal(raw.Id.ToString("N"), entries[0].Key);
        Assert.All(entries, e => Assert.Equal(MindKinds.World, e.Kind));
    }

    [Fact]
    public void Lived_TheirOwnHappening_ForTwelveHours()
    {
        var self = new SelfState { Own = "Your sister called.", OwnAt = Now.AddHours(-2).ToUnixTimeMilliseconds() };

        var lived = LifeMind.Lived(self, Now);

        Assert.Equal("Your sister called.", lived!.Text);
        Assert.Equal(self.OwnAt, lived.Ts);
        Assert.Equal($"lived:{self.OwnAt}", lived.Key);
        Assert.Null(LifeMind.Lived(self, Now.AddHours(11)));
        Assert.Null(LifeMind.Lived(new SelfState(), Now));
        Assert.Null(LifeMind.Lived(null, Now));
    }

    [Fact]
    public void Body_JoinsTheLines_AndIsEmptyWhenThereAreNone()
    {
        Assert.Equal("You're hungry. You're tired.", LifeMind.Body(new[] { "You're hungry.", " You're tired. " }, 1).Text);
        Assert.Equal(string.Empty, LifeMind.Body(Array.Empty<string>(), 1).Text);
    }

    [Theory]
    [InlineData("rest", true)]
    [InlineData(Mulling.Action, true)]
    [InlineData("diary", true)]
    [InlineData("nap", true)]
    [InlineData(TakingStock.Action, false)]
    [InlineData("post", false)]
    public void AtRest_IsRestMullDiaryOrNap(string action, bool atRest) => Assert.Equal(atRest, LifeMind.AtRest(action));
}
