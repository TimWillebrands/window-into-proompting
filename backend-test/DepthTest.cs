using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.Services.SystemOne;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace BackendTest;

public class GestureTest
{
    [Theory]
    [InlineData("*sets the glass down* Fine.", "*sets the glass down* Fine.")]
    [InlineData("_Lena folds her hands_ Go on.", "*Lena folds her hands* Go on.")]
    [InlineData("\"Pinned.\" *sets the glass down* \"Three years.\"", "Pinned. *sets the glass down* Three years.")]
    [InlineData("*Takes off his glasses and rubs his eyes.* Don't, Denise.", "*Takes off his glasses and rubs his eyes.* Don't, Denise.")]
    [InlineData("I *really* don't know.", "I *really* don't know.")]
    [InlineData("*[looks away]* Sure.", "*looks away* Sure.")]
    public void Gestures_KeepsWhatTheBodyDoes(string raw, string expected)
        => Assert.Equal(expected, SpeechCleanup.Gestures(raw));

    [Theory]
    [InlineData("looks away", true)]
    [InlineData("sets the glass down", true)]
    [InlineData("my hands shake a little", true)]
    [InlineData("Her hands go still", true)]
    [InlineData("Takes off his glasses", true)]
    [InlineData("so done", false)]
    [InlineData("really not now", false)]
    [InlineData("not tonight", false)]
    [InlineData("my own brother", false)]
    [InlineData("really", false)]
    [InlineData("I told you so", false)]
    [InlineData("Takes off", false)]
    public void IsGesture_TellsTheBodyFromEmphasis(string inner, bool expected)
        => Assert.Equal(expected, SpeechCleanup.IsGesture(inner));

    [Fact]
    public void Gestures_LeavesShortEmphasisInTheLine()
        => Assert.Equal("*sets the glass down* I am *so done* with this.", SpeechCleanup.Gestures("*sets the glass down* I am *so done* with this."));

    [Fact]
    public void Gestures_KeepsTwoAtMost()
        => Assert.Equal("*looks up* One. *sits down* Two. Three.", SpeechCleanup.Gestures("*looks up* One. *sits down* Two. *stands again* Three."));

    [Theory]
    [InlineData("*sets the glass down* Fine.", "Fine.")]
    [InlineData("*Takes off his glasses and rubs his eyes.* Don't, Denise.", "Don't, Denise.")]
    [InlineData("I *really* don't know.", "I *really* don't know.")]
    [InlineData("*I told you so*", "*I told you so*")]
    [InlineData("*turns the glass a quarter turn*", "")]
    public void Spoken_IsTheLineWithoutTheBody(string raw, string expected)
        => Assert.Equal(expected, SpeechCleanup.Spoken(raw));

    [Fact]
    public void Clean_InPersonKeepsTheGestureAndLeavesTheNameInItAlone()
        => Assert.Equal("*Denise's hand goes back to the cup* It's my turn anyway.",
            SpeechCleanup.Clean("Denise: *Denise's hand goes back to the cup* It's Denise's turn anyway.", "Denise", gestures: true));

    [Fact]
    public void Clean_InAChatStillDropsNarration()
        => Assert.Equal("Denise, you were right.", SpeechCleanup.Clean("*sets the phone down on the table*  Denise, you were right.", "Lena"));

    [Fact]
    public void Odds_ADrawnGestureIsExpectedNextTime()
    {
        Assert.Equal(1, Gesture.Odds(0.1, stirred: true, recent: 2));
        Assert.True(Gesture.Odds(0.8, false, 0) > Gesture.Odds(0.1, false, 0));
        Assert.True(Gesture.Odds(0.8, false, 1) < Gesture.Odds(0.8, false, 0) * 0.5);
        Assert.Equal(1, Gesture.Recent(new[] { "*looks up* Hi.", "Plain.", "*sits down* There." }));
    }

    [Fact]
    public void InPerson_OffersTheBodyOrOnlyWords()
    {
        Assert.Contains("between asterisks", LivedSelf.InPerson(body: true));
        Assert.DoesNotContain("{0}", LivedSelf.InPerson(body: true));
        Assert.Contains("no narrated actions", LivedSelf.InPerson(body: false));
    }
}

public class KnotTest
{
    private static readonly Knot Lena = new()
    {
        Sore = "You left Mara without a real goodbye and let three years of silence do the ending.",
        Cover = "You go professional and make it about them.",
        Want = "You'd want someone to see you not knowing what to do.",
    };

    [Fact]
    public void Clean_NoSoreIsNoKnot()
    {
        Assert.Null(Knot.Clean(null));
        Assert.Null(Knot.Clean(new Knot { Sore = "  ", Cover = "You joke." }));
        Assert.Equal("You joke.", Knot.Clean(new Knot { Sore = " It still hurts when touched. ", Cover = " You joke. " })!.Cover);
    }

    [Fact]
    public void Read_TheAuthoredKnotWinsAndTheLensIsReadOff()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse("""{"sore":"You once dropped a plate and it still stings.","cover":"You laugh it off loudly.","want":"none","lens":"You read rooms the way you read a session."}""")!.AsObject();
        var read = KnotPrompts.Read(json, Lena, null);
        Assert.Equal(Lena, read.Knot);
        Assert.True(read.KnotAuthored);
        Assert.False(read.LensAuthored);
        Assert.Equal("You read rooms the way you read a session.", read.Lens);
        var off = KnotPrompts.Read(json, null, "You see material.");
        Assert.Equal("You once dropped a plate and it still stings.", off.Knot!.Sore);
        Assert.Equal(string.Empty, off.Knot.Want);
        Assert.Equal("You see material.", off.Lens);
    }

    [Fact]
    public void Read_NoneIsNoKnot()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse("""{"sore":"none","cover":"x","want":"y","lens":"none"}""")!.AsObject();
        var read = KnotPrompts.Read(json, null, null);
        Assert.Null(read.Knot);
        Assert.Null(read.Lens);
        Assert.True(read.Distilled);
    }

    [Fact]
    public void Read_ALineNotWrittenToThemIsDropped()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse("""{"sore":"A week on the island with Justin left her believing she wasn't enough.","cover":"She goes on the attack.","want":"To be let off her own verdict.","lens":"She reads people as a fighter reads an opponent."}""")!.AsObject();
        var read = KnotPrompts.Read(json, null, null);
        Assert.Null(read.Knot);
        Assert.Null(read.Lens);
    }

    [Fact]
    public void Read_ALineAboutTheDescriptionIsDropped()
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse("""{"sore":"Your wife is not mentioned, so the wound here is the loss of your working life.","cover":"You steer talk back to a repair.","want":"You'd want someone to ask how the quiet days feel.","lens":"You read people the way you read a balance sheet, by what doesn't add up."}""")!.AsObject();
        var read = KnotPrompts.Read(json, null, null);
        Assert.Null(read.Knot);
        Assert.Equal("You read people the way you read a balance sheet, by what doesn't add up.", read.Lens);
    }

    private const string Sheet = """
        Pieter Voss, 37, audits code at a small Amsterdam crypto desk.

        You grew up in West-Friesland, son of Arend Voss. He gave his evenings to his team at Meridiaan, and most of all to a young protégé, Justin. When you were thirty-three your father lost his position and took his own life soon after, with no note. On Sundays you still go through his old laptop.
        """;

    [Theory]
    [InlineData("When you were thirty-three your father lost his position and took his own life soon after, with no note.", true)]
    [InlineData("when you were thirty-three, your father lost his position — and took his own life soon after", true)]
    [InlineData("Your father lost his position and took his own life soon after, leaving you nothing.", true)]
    [InlineData("Your younger brother stopped speaking to you after the wedding you missed.", false)]
    [InlineData("with no note", false)]
    [InlineData("none", false)]
    [InlineData(null, false)]
    public void Quoted_IsASentenceTheSheetHas(string? quote, bool expected)
        => Assert.Equal(expected, KnotRules.Quoted(quote, Sheet));

    [Fact]
    public void Unnamed_AreTheNamesTheSheetDoesNotHave()
    {
        Assert.Empty(KnotRules.Unnamed("Your father gave his evenings to Justin, and Arend's laptop is still yours. Sunday is when you open it.", Sheet));
        Assert.Equal(new[] { "Tom" }, KnotRules.Unnamed("Your younger brother Tom needed you the winter your father was dying.", Sheet));
        Assert.Equal(new[] { "Limburg", "Leuven" }, KnotRules.Unnamed("You left Limburg for Leuven and never said why.", Sheet));
        Assert.Empty(KnotRules.Unnamed("Nobody asked. Then you stopped.", Sheet));
    }

    [Fact]
    public void Read_AKnotTheSheetDoesNotBearIsDropped_AndTheLensKept()
    {
        static System.Text.Json.Nodes.JsonObject Json(string from, string sore) => new()
        {
            ["from"] = from, ["sore"] = sore, ["cover"] = "You check a number and end the conversation.", ["want"] = "You'd want someone to ask about him.",
            ["lens"] = "You read people the way you audit a contract.",
        };
        const string real = "When you were thirty-three your father lost his position and took his own life soon after, with no note.";
        const string sore = "Your father took his own life with no note, and there is nobody left to ask whether he took you seriously.";

        var grounded = KnotPrompts.Read(Json(real, sore), null, null, Sheet);
        Assert.Equal(sore, grounded.Knot!.Sore);

        var invented = KnotPrompts.Read(Json("Your younger brother stopped speaking to you after the wedding.", "Your younger brother stopped speaking to you after the wedding you missed."), null, null, Sheet);
        Assert.Null(invented.Knot);
        Assert.Equal("You read people the way you audit a contract.", invented.Lens);
        Assert.True(invented.Distilled);

        var named = KnotPrompts.Read(Json(real, "Your father took his own life the winter your brother Tom needed you, and you chose the audit."), null, null, Sheet);
        Assert.Null(named.Knot);

        var unchecked_ = KnotPrompts.Read(Json("nothing", sore), null, null);
        Assert.Equal(sore, unchecked_.Knot!.Sore);
    }

    [Fact]
    public void WithLens_GoesUnderTheSheetOnce()
    {
        var sheet = KnotRules.WithLens("You are Lena.", "You read rooms like sessions.");
        Assert.Contains(KnotRules.LensHeading, sheet);
        Assert.Equal(sheet, KnotRules.WithLens(sheet, "Another."));
        Assert.Equal("You are Lena.", KnotRules.WithLens("You are Lena.", " "));
    }
}

public class CarriedTest
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 21, 0, 0, TimeSpan.Zero);
    private static readonly Guid Mara = Guid.NewGuid();
    private static readonly Guid Dan = Guid.NewGuid();

    [Fact]
    public void Hold_TheSameThingAgainIsTouchedNotDoubled()
    {
        var held = CarriedRules.Hold(new List<Unsaid>(), Mara, "I didn't answer because I would have come back.", false, Now, out var first);
        held = CarriedRules.Hold(held, Mara, "I didn't answer because I would have come back to you.", false, Now.AddHours(2), out var again);
        Assert.Single(held);
        Assert.Equal(first!.Id, again!.Id);
        Assert.Equal(Now.AddHours(2).ToUnixTimeMilliseconds(), again.TouchedAt);
    }

    [Fact]
    public void Hold_KeepsAFewAndLetsTheOldestGo()
    {
        var held = new List<Unsaid>();
        string[] texts =
        {
            "The kiln cracked the big bowl and I blamed you for it.", "Your mother rang about Sunday and I lied about why.",
            "I read the letter from the gallery before you did.",
        };
        for (var i = 0; i < texts.Length; i++)
            held = CarriedRules.Hold(held, Guid.NewGuid(), texts[i], false, Now.AddMinutes(i), out _);
        held = CarriedRules.Hold(held, Dan, "I was awake at four again and I heard you leave.", false, Now.AddMinutes(9), out var last);
        Assert.Equal(CarriedRules.MaxTotal, held.Count);
        Assert.Contains(last, held);
        Assert.DoesNotContain(held, u => u.Text == texts[0]);
    }

    [Fact]
    public void Hold_OneThingPerPerson_AndItStandsForADay()
    {
        var held = CarriedRules.Hold(new List<Unsaid>(), Mara, "The kiln cracked the big bowl and I blamed you for it.", false, Now, out _);

        held = CarriedRules.Hold(held, Mara, "Your mother rang about Sunday and I lied about why.", false, Now.AddHours(3), out var tooSoon);
        Assert.Null(tooSoon);
        Assert.Contains("kiln", Assert.Single(held).Text);

        held = CarriedRules.Hold(held, Mara, "Your mother rang about Sunday and I lied about why.", false, Now.AddHours(26), out var later);
        Assert.NotNull(later);
        Assert.Contains("Sunday", Assert.Single(held).Text);
    }

    [Fact]
    public void Live_WhatPiledUpBeforeIsBroughtBackToOnePerPerson()
    {
        Unsaid Of(Guid toward, int hour, string text) => new() { TowardId = toward, Text = text, Since = Now.AddHours(hour).ToUnixTimeMilliseconds(), TouchedAt = Now.AddHours(hour).ToUnixTimeMilliseconds() };
        var piled = Enumerable.Range(0, 4).Select(i => Of(Mara, i, $"mara {i}")).Concat(Enumerable.Range(0, 3).Select(i => Of(Dan, i, $"dan {i}")));

        Assert.Equal(new[] { "mara 3", "dan 2" }, CarriedRules.Live(piled, Now.AddHours(5)).Select(u => u.Text));
    }

    [Fact]
    public void Hold_WhatAnAuthorPutThereStays()
    {
        var held = CarriedRules.Hold(new List<Unsaid>(), Mara, "I never told you why I left New York.", true, Now, out var kept);
        Assert.False(CarriedRules.Faded(kept!, Now.AddDays(60)));
        held = CarriedRules.Hold(held, Mara, "The kiln cracked the big bowl and I blamed you for it.", false, Now.AddDays(3), out var other);
        Assert.Null(other);
        Assert.Equal(kept!.Id, Assert.Single(held).Id);
    }

    [Fact]
    public void Faded_WhatNothingTouchedGoes()
    {
        var u = new Unsaid { TowardId = Dan, Text = "I was awake at four again.", Since = Now.ToUnixTimeMilliseconds(), TouchedAt = Now.ToUnixTimeMilliseconds() };
        Assert.False(CarriedRules.Faded(u, Now.AddDays(6)));
        Assert.True(CarriedRules.Faded(u, Now.AddDays(8)));
        Assert.False(CarriedRules.Faded(u with { PressedAt = Now.AddDays(5).ToUnixTimeMilliseconds() }, Now.AddDays(8)));
    }

    [Fact]
    public void Expected_WhatJustPressedPullsLess()
    {
        Assert.Equal(1, CarriedRules.Expected(0, Now, CarriedRules.KnotExpected));
        var at = Now.ToUnixTimeMilliseconds();
        Assert.Equal(CarriedRules.ExpectedFloor, CarriedRules.Expected(at, Now, CarriedRules.KnotExpected), 3);
        Assert.Equal(1, CarriedRules.Expected(at, Now.AddHours(1), CarriedRules.KnotExpected), 3);
        Assert.InRange(CarriedRules.Expected(at, Now.AddMinutes(20), CarriedRules.KnotExpected), 0.4, 0.7);
    }

    [Fact]
    public void Give_MovesWithHowShowingWent()
    {
        Assert.True(CarriedRules.Moved(0.2, 0.9) > 0.2);
        Assert.True(CarriedRules.Moved(0.2, 0.1) < 0.2);
        Assert.Equal(0.2, CarriedRules.Moved(0.2, 0.5), 6);
        Assert.InRange(CarriedRules.Moved(0.01, 0), 0, 0.01);
        Assert.True(0.8 - CarriedRules.Moved(0.8, 0.1) > CarriedRules.Moved(0.8, 0.9) - 0.8, "someone wide open has more to lose than to gain");
        Assert.True(CarriedRules.Lean(0.9) > 1 && CarriedRules.Lean(0.1) < 1);
        Assert.Equal(1, CarriedRules.Lean(0.5), 6);
    }

    [Fact]
    public void Give_DriftsBackToWhereItLives()
    {
        var at = Now.ToUnixTimeMilliseconds();
        Assert.Equal(0.9, CarriedRules.Give(0.9, 0.2, at, Now), 6);
        Assert.Equal(0.55, CarriedRules.Give(0.9, 0.2, at, Now + CarriedRules.GiveHalfLife), 6);
        Assert.Equal(0.2, CarriedRules.Give(1, 0.2, 0, Now), 3);
    }

    [Fact]
    public void Give_AMonthOfShowingThatMostlyGoesWell_StillLeavesThemGuarded()
    {
        var random = new Random(4);
        var give = CarriedRules.StartGive;
        var highest = 0.0;
        for (var day = 0; day < 30; day++)
        for (var shown = 0; shown < 5; shown++)
        {
            give = CarriedRules.Give(give, CarriedRules.StartGive, 0, DateTimeOffset.FromUnixTimeMilliseconds((long)TimeSpan.FromHours(4.8).TotalMilliseconds));
            give = CarriedRules.Moved(give, Math.Clamp(0.61 + (random.NextDouble() - 0.5) * 0.6, 0, 1));
            highest = Math.Max(highest, give);
        }
        Assert.InRange(highest, 0.25, 0.75);
    }

    [Fact]
    public void Spent_OpeningUpWearsThemOut_AndComesBackInHours()
    {
        Assert.Equal(1, CarriedRules.Willing(0));
        var afterOne = CarriedRules.Willing(CarriedRules.ShownCosts);
        Assert.InRange(afterOne, 0.3, 0.6);
        Assert.True(CarriedRules.Willing(CarriedRules.CoveredCosts) > afterOne);
        Assert.Equal(0.5, CarriedRules.Spent(1, Now.ToUnixTimeMilliseconds(), Now + CarriedRules.SpentHalfLife), 6);
        Assert.True(CarriedRules.Willing(CarriedRules.Spent(2, Now.ToUnixTimeMilliseconds(), Now.AddHours(12))) > 0.85);
    }
}

public class LettingOnTest
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 21, 0, 0, TimeSpan.Zero);
    private static readonly Guid Self = Guid.NewGuid();
    private static readonly Guid Mara = Guid.NewGuid();
    private static readonly Guid Dan = Guid.NewGuid();

    private static readonly Knot Knot = new()
    {
        Sore = "You left Mara without a real goodbye.", Cover = "You go professional and make it about them.", Want = "You'd want to be seen not knowing.",
    };

    private static readonly ParticipantView[] Present =
    {
        new(Self, "Lena Brandt", DriverKind.LLM), new(Mara, "Mara", DriverKind.User),
    };

    private static CarriedSnapshot Carried(long pressedAt = 0) => new()
    {
        Unsaid = new List<Unsaid>
        {
            new() { TowardId = Mara, Text = "I didn't answer because I would have come back.", Since = Now.AddDays(-9).ToUnixTimeMilliseconds(), PressedAt = pressedAt },
            new() { TowardId = Dan, Text = "I think you already know about the island.", Since = Now.AddDays(-3).ToUnixTimeMilliseconds() },
        },
    };

    private static SystemOneAnswers Answers(double none, double knot, double unsaid, double trust = 0.6, double safe = 0.9)
    {
        var answers = new SystemOneAnswers();
        answers.Choices[LettingOn.Key] = new Dictionary<string, double> { [LettingOn.Nothing] = none, [LettingOn.KnotOption] = knot, ["1"] = unsaid };
        answers.Nouls[LettingOn.ShowKey] = trust;
        answers.Nouls[LettingOn.SafeKey] = safe;
        return answers;
    }

    [Fact]
    public void Items_OnlyWhatIsTowardSomeoneHere()
    {
        var items = LettingOn.Items(Knot, Carried(), Present, Self);
        Assert.Equal(2, items.Count);
        Assert.Equal(CarriedKind.Knot, items[0].Kind);
        Assert.Equal("Mara", items[1].Toward);
        Assert.Empty(LettingOn.Items(null, null, Present, Self));
    }

    [Fact]
    public void State_SaysWhatTheyCarryAndWhoTheseAre()
    {
        var items = LettingOn.Items(Knot, Carried(), Present, Self);
        var state = LettingOn.State("Lena Brandt", Knot, items, Now, "# Who these people are to you\n- Mara: your ex; you've barely spoken since\nHow close you are shapes what you share.\n")!;
        Assert.Contains("# What Lena carries", state);
        Assert.Contains(Knot.Sore, state);
        Assert.Contains(Knot.Want, state);
        Assert.DoesNotContain(Knot.Cover, state);
        Assert.Contains("Not said to Mara, for 9 days", state);
        Assert.Contains("# Who these people are to Lena\n- Mara: your ex", state);
        Assert.DoesNotContain("How close you are", state);
        Assert.DoesNotContain("island", state);
        Assert.Null(LettingOn.State("Lena Brandt", null, Array.Empty<LettingOn.Item>(), Now));
    }

    [Fact]
    public void Pick_NothingPressesMostOfTheTime()
    {
        var items = LettingOn.Items(Knot, Carried(), Present, Self);
        var random = new Random(3);
        var drawn = Enumerable.Range(0, 200).Count(_ => LettingOn.Pick(Answers(0.95, 0.04, 0.01), items, 0.2, Now, random) is not null);
        Assert.Equal(0, drawn);
    }

    [Fact]
    public void Pick_WhatJustPressedIsExpectedAndPullsLess()
    {
        var random = new Random(5);
        int Drawn(long pressedAt)
        {
            var items = LettingOn.Items(null, Carried(pressedAt), Present, Self);
            return Enumerable.Range(0, 400).Count(_ => LettingOn.Pick(Answers(0.5, 0, 0.5), items, 0.2, Now, random) is not null);
        }
        var fresh = Drawn(0);
        var again = Drawn(Now.ToUnixTimeMilliseconds());
        Assert.InRange(fresh, 150, 250);
        Assert.True(again < fresh / 2, $"{again} of 400 just after it pressed, {fresh} of 400 before");
    }

    [Fact]
    public void Pick_WhatJustPressedIsExpected_AlsoWhenTheJudgeIsSure()
    {
        var random = new Random(7);
        int Drawn(long pressedAt)
        {
            var items = LettingOn.Items(null, Carried(pressedAt), Present, Self);
            return Enumerable.Range(0, 400).Count(_ => LettingOn.Pick(Answers(0.05, 0, 0.95), items, 0.2, Now, random) is not null);
        }
        Assert.InRange(Drawn(0), 360, 400);
        Assert.InRange(Drawn(Now.ToUnixTimeMilliseconds()), 0, 80);
        Assert.InRange(Drawn(Now.AddMinutes(-10).ToUnixTimeMilliseconds()), 120, 280);
    }

    [Fact]
    public void Pick_WhatIsExpectedGoesToNothing_NotToTheOtherThingTheyCarry()
    {
        var random = new Random(3);
        var carried = new CarriedSnapshot { Unsaid = Carried().Unsaid, KnotPressedAt = Now.ToUnixTimeMilliseconds() };
        var items = LettingOn.Items(Knot, carried, Present, Self);
        var picks = Enumerable.Range(0, 400).Select(_ => LettingOn.Pick(Answers(0.05, 0.85, 0.10), items, 0.2, Now, random)).ToList();
        Assert.InRange(picks.Count(p => p is { Kind: CarriedKind.Unsaid }), 0, 80);
        Assert.InRange(picks.Count(p => p is null), 250, 400);
    }

    [Fact]
    public void Pick_ShowingTakesTrustAndASafeMomentAndGiveLeansIt()
    {
        Assert.InRange(LettingOn.Odds(0.65, 0.94, 0.2), 0.5, 0.6);
        Assert.True(LettingOn.Odds(0.17, 0.04, 0.2) < 0.07);
        Assert.True(LettingOn.Odds(0.17, 0.04, 1) < 0.15, "an open person still doesn't spill before a crowd");
        Assert.True(LettingOn.Odds(0.18, 0.83, 0.8) > LettingOn.Odds(0.18, 0.83, 0.2) + 0.2);
        var items = LettingOn.Items(Knot, Carried(), Present, Self);
        var random = new Random(11);
        var shown = Enumerable.Range(0, 300).Select(_ => LettingOn.Pick(Answers(0, 1, 0, trust: 0.17, safe: 0.04), items, 0.2, Now, random)).Count(s => s is { Show: true });
        Assert.InRange(shown, 0, 20);
    }

    [Fact]
    public void Cue_NeverNamesWhatItIs()
    {
        var items = LettingOn.Items(Knot, Carried(), Present, Self);
        foreach (var show in new[] { true, false })
        foreach (var item in items)
        {
            var cue = LettingOn.Cue(new LettingOn.Stirred(item, show, 0.5), Knot);
            Assert.DoesNotContain("knot", cue, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("unsaid", cue, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Lena", cue);
        }
        Assert.Contains("You don't say it", LettingOn.Cue(new LettingOn.Stirred(items[1], false, 0.3), Knot));
        Assert.DoesNotContain(Knot.Cover, LettingOn.Cue(new LettingOn.Stirred(items[0], true, 0.6), Knot));
        Assert.Contains(Knot.Cover, LettingOn.Cue(new LettingOn.Stirred(items[0], false, 0.3), Knot));
    }

    [Fact]
    public void Pick_SomeoneWhoJustOpenedUpTwiceIsPressedFarLess()
    {
        var items = LettingOn.Items(Knot, Carried(), Present, Self);
        int Drawn(double spent)
        {
            var random = new Random(9);
            return Enumerable.Range(0, 400).Count(_ => LettingOn.Pick(Answers(0.1, 0.9, 0), items, 0.2, Now, random, spent: spent) is not null);
        }
        Assert.InRange(Drawn(0), 340, 400);
        Assert.InRange(Drawn(2), 10, 120);
    }

    [Fact]
    public void Note_IsWorldSideAndComesToMind()
    {
        var items = LettingOn.Items(Knot, Carried(), Present, Self);
        var entry = LettingOn.Note(Guid.NewGuid(), "DM with Mara", new LettingOn.Stirred(items[0], false, 0.3), Knot, null, Now.ToUnixTimeMilliseconds());
        Assert.Equal(MindKinds.Stirred, entry.Kind);
        Assert.Contains("covered it", entry.Text);
    }

    [Fact]
    public void Toward_IsWhoTheyAnswerOrTheOnlyOtherOne()
    {
        var answering = new ChatMessage { MessageId = 1, SenderId = Mara, Content = "hey" };
        Assert.Equal(Mara, Carrying.Toward(Self, answering, Present));
        Assert.Equal(Mara, Carrying.Toward(Self, null, Present));
        var three = Present.Append(new ParticipantView(Dan, "Dan", DriverKind.LLM)).ToArray();
        Assert.Null(Carrying.Toward(Self, null, three));
        Assert.Equal(Dan, Carrying.Toward(Self, new ChatMessage { MessageId = 2, SenderId = Dan, Content = "hm" }, three));
    }
}
