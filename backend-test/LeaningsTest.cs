using System.Text.Json.Nodes;
using PartyTown.Model;
using PartyTown.World.Self;

namespace BackendTest;

public class LeaningsTest
{
    private static JsonObject Obj(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void TheHighestIsTheBent_AndARunnerUpFromTheFloorIsTheTack()
    {
        Assert.Equal((Bent.Autist, Bent.Empath), LeaningRules.Build(new Leanings { Autist = 90, Empath = 45, Schizo = 20 }));
        Assert.Equal((Bent.Autist, Bent.Unset), LeaningRules.Build(new Leanings { Autist = 90, Empath = LeaningRules.TackFloor - 1 }));
        Assert.Equal((Bent.Autist, Bent.Empath), LeaningRules.Build(new Leanings { Autist = 90, Empath = LeaningRules.TackFloor }));
        Assert.Equal((Bent.Psycho, Bent.Unset), LeaningRules.Build(new Leanings { Psycho = 1 }));
        Assert.Equal((Bent.Unset, Bent.Unset), LeaningRules.Build(LeaningRules.None));
        Assert.Equal((Bent.Unset, Bent.Unset), LeaningRules.Build(null));
    }

    [Fact]
    public void ATie_GoesToTheOneListedFirst()
    {
        Assert.Equal((Bent.Empath, Bent.Psycho), LeaningRules.Build(new Leanings { Psycho = 80, Empath = 80 }));
        Assert.Equal((Bent.Normie, Bent.Empath), LeaningRules.Build(LeaningRules.Each(50)));
    }

    [Theory]
    [InlineData(1, BentDegree.Kinda)]
    [InlineData(39, BentDegree.Kinda)]
    [InlineData(40, BentDegree.Plain)]
    [InlineData(84, BentDegree.Plain)]
    [InlineData(85, BentDegree.FullOn)]
    [InlineData(100, BentDegree.FullOn)]
    public void HowFarTheyLean_IsOneOfThreeDegrees(int strength, BentDegree degree)
    {
        Assert.Equal(degree, LeaningRules.Degree(strength));
    }

    [Fact]
    public void ABentWithoutLeanings_IsThePlainOne_AndRoundTrips()
    {
        Assert.Equal(BentDegree.Plain, LeaningRules.Degree((Leanings?)null));
        foreach (var bent in BentRules.All)
        {
            Assert.Equal((bent, Bent.Unset), LeaningRules.Build(LeaningRules.From(bent, Bent.Unset)));
            Assert.Equal(BentDegree.Plain, LeaningRules.Degree(LeaningRules.From(bent, Bent.Unset)));
            foreach (var tack in BentRules.All.Where(t => t != bent))
                Assert.Equal((bent, tack), LeaningRules.Build(LeaningRules.From(bent, tack)));
        }
        Assert.Equal(LeaningRules.None, LeaningRules.From(Bent.Unset, Bent.Empath));
        Assert.Equal(LeaningRules.From(Bent.Empath, Bent.Unset), LeaningRules.From(Bent.Empath, Bent.Empath));
    }

    [Fact]
    public void Clean_KeepsThemInRange_AndAllZeroIsNothingAuthored()
    {
        Assert.Null(LeaningRules.Clean(null));
        Assert.Null(LeaningRules.Clean(new Leanings { Empath = -5 }));
        Assert.Equal(new Leanings { Empath = 100, Psycho = 12 }, LeaningRules.Clean(new Leanings { Empath = 400, Psycho = 12, Schizo = -1 }));
    }

    [Fact]
    public void ASlightBent_PullsHalfAsHard_AndAFullOnOneNoHarderThanPlain()
    {
        var plain = BentRules.Axes(Bent.Narcissist, Bent.Unset, BentDegree.Plain);
        var kinda = BentRules.Axes(Bent.Narcissist, Bent.Unset, BentDegree.Kinda);
        Assert.Equal(BentRules.Axes(Bent.Narcissist), plain);
        Assert.Equal(plain, BentRules.Axes(Bent.Narcissist, Bent.Unset, BentDegree.FullOn));
        Assert.Equal(plain.Regard * LeaningRules.KindaGain, kinda.Regard);
        Assert.Equal(plain.Feeling * LeaningRules.KindaGain, kinda.Feeling);
        Assert.True(BentRules.Fed(kinda) < BentRules.Fed(plain));
        Assert.True(BentRules.Stamina(kinda) > BentRules.Stamina(plain));

        Assert.Equal(0.5, BentRules.Axes(Bent.Autist, Bent.Unset, BentDegree.Kinda).Focus);
        Assert.Equal(0.5, BentRules.Axes(Bent.Empath, Bent.Autist, BentDegree.Kinda).Focus);
        Assert.Equal(default, BentRules.Axes(Bent.Normie, Bent.Unset, BentDegree.Kinda));
    }

    [Fact]
    public void ARead_CarriesItsLeanings_IntoItsAxes()
    {
        var slight = new BentRead(Bent.Schizo, Bent.Unset, "", true, Leanings: new Leanings { Schizo = 25 });
        var usual = new BentRead(Bent.Schizo, Bent.Unset, "", true);
        Assert.Equal(BentDegree.Kinda, slight.Degree);
        Assert.Equal(BentDegree.Plain, usual.Degree);
        Assert.Equal(BentRules.Axes(Bent.Schizo), usual.Axes);
        Assert.Equal(BentRules.Axes(Bent.Schizo).Focus * LeaningRules.KindaGain, slight.Axes.Focus);
    }

    [Fact]
    public void TheStandpoint_SaysHowMuch_AndStillNamesNoBent()
    {
        foreach (var bent in BentRules.All)
        {
            var plain = BentRules.Standpoint("Noor Jansen", bent, Bent.Unset);
            var kinda = BentRules.Standpoint("Noor Jansen", bent, Bent.Unset, BentDegree.Kinda);
            var full = BentRules.Standpoint("Noor Jansen", bent, Bent.Unset, BentDegree.FullOn);
            Assert.Equal(plain, BentRules.Standpoint("Noor Jansen", bent, Bent.Unset, BentDegree.Plain));
            Assert.StartsWith(plain, kinda);
            Assert.Contains("slight", kinda);
            Assert.NotEqual(plain, full);
            Assert.Equal(3, new[] { plain, kinda, full }.Distinct().Count());
            foreach (var line in new[] { kinda, full, BentRules.Standpoint("Noor Jansen", bent, Bent.Psycho, BentDegree.FullOn) })
            {
                Assert.False(BentRules.HasLabel(line), line);
                Assert.DoesNotContain("Jansen", line);
            }
        }
        Assert.Contains("needs things normal", BentRules.Standpoint("Noor", Bent.Normie, Bent.Unset, BentDegree.FullOn));
        Assert.EndsWith("switching gears takes effort.", BentRules.Standpoint("Noor", Bent.Autist, Bent.Empath, BentDegree.Kinda));
    }

    [Fact]
    public void Distill_IsToldHowFarTheyLean_AndWhatElseColoursIt()
    {
        var plain = BentPrompts.Distill(Bent.Autist, Bent.Empath);
        Assert.Contains("This person's bent is given: autist.", plain);
        Assert.DoesNotContain("Fainter", plain);
        Assert.DoesNotContain("never with a number", plain);

        var full = BentPrompts.Distill(Bent.Autist, Bent.Empath, new Leanings { Autist = 95, Empath = 50, Schizo = 25, Narcissist = 22, Normie = 5 });
        Assert.Contains("This person's bent is given: autist, and far more than most people", full);
        Assert.Contains("the way of empath", full);
        Assert.Contains("Fainter in them, as a colour only: schizo, narcissist.", full);
        Assert.Contains("never with a number", full);
        Assert.DoesNotContain("95", full);

        var kinda = BentPrompts.Distill(Bent.Normie, Bent.Unset, new Leanings { Normie = 20 });
        Assert.Contains("This person's bent is given: normie, and only slightly", kinda);
        Assert.DoesNotContain("Fainter", kinda);
    }

    [Fact]
    public void Read_KeepsTheAuthoredLeanings_AndFallsBackToALineThatSaysHowMuch()
    {
        var leanings = new Leanings { Narcissist = 95 };
        var read = BentPrompts.Read(Obj("""{"bent": "empath", "tack": "none", "standpoint": "A classic narcissist."}"""),
            "Lotte", Bent.Narcissist, Bent.Unset, leanings);
        Assert.NotNull(read);
        Assert.Equal(leanings, read.Leanings);
        Assert.Equal(BentDegree.FullOn, read.Degree);
        Assert.Equal(BentRules.Standpoint("Lotte", Bent.Narcissist, Bent.Unset, BentDegree.FullOn), read.Standpoint);

        var off = BentPrompts.Read(Obj("""{"bent": "empath", "tack": "none", "standpoint": "Lotte takes on the mood of whoever she is with, and it stays with her."}"""),
            "Lotte", Bent.Unset, Bent.Unset, leanings);
        Assert.NotNull(off);
        Assert.Null(off.Leanings);
    }

    [Fact]
    public void TheHash_ChangesWithTheLeanings_AndNotForAPersonaWithout()
    {
        var before = Bents.Hash("Noor\nsheet", Bent.Autist, Bent.Unset);
        Assert.Equal(before, Bents.Hash("Noor\nsheet", Bent.Autist, Bent.Unset, null));
        var a = Bents.Hash("Noor\nsheet", Bent.Autist, Bent.Unset, new Leanings { Autist = 90 });
        Assert.NotEqual(before, a);
        Assert.NotEqual(a, Bents.Hash("Noor\nsheet", Bent.Autist, Bent.Unset, new Leanings { Autist = 90, Schizo = 20 }));
    }

    [Fact]
    public void Bents_AnAuthoredShapeCountsAtOnce_AndAnotherShapesReadIsNotTheirs()
    {
        var leanings = new Leanings { Narcissist = 30 };
        var noor = new CastMember { Id = Guid.NewGuid(), Name = "Noor", DefaultDriver = DriverKind.LLM, Bent = Bent.Narcissist, Leanings = leanings };
        var read = Bents.Of(noor);
        Assert.NotNull(read);
        Assert.Equal(leanings, read.Leanings);
        Assert.Contains("slight", read.Standpoint);
        Assert.Equal(BentRules.Axes(Bent.Narcissist, Bent.Unset, BentDegree.Kinda), Bents.Axes(noor));

        Bents.Remember(noor.Id, "h", new BentRead(Bent.Narcissist, Bent.Unset, "Noor lights up when the room turns to her.", Authored: true, Distilled: true, Leanings: leanings));
        Assert.Equal("Noor lights up when the room turns to her.", Bents.Of(noor)!.Standpoint);
        var grown = noor with { Leanings = new Leanings { Narcissist = 95 } };
        Assert.NotEqual("Noor lights up when the room turns to her.", Bents.Of(grown)!.Standpoint);
        Assert.Equal(BentDegree.FullOn, Bents.Of(grown)!.Degree);
        Bents.Forget(noor.Id);
    }

    [Theory]
    [InlineData("NPC", 100, 0, 0, 0, 0, 0)]
    [InlineData("NPC", 95, 10, 10, 10, 10, 10)]
    [InlineData("Savant", 0, 0, 0, 0, 0, 100)]
    [InlineData("Hermit", 5, 5, 5, 95, 5, 5)]
    [InlineData("Codependent", 40, 100, 0, 30, 5, 20)]
    [InlineData("Dark Triad", 10, 20, 80, 0, 75, 90)]
    [InlineData("Stepford", 90, 0, 85, 0, 0, 0)]
    [InlineData("Borderline", 0, 90, 90, 0, 0, 0)]
    [InlineData("Histrionic", 0, 85, 0, 0, 100, 0)]
    [InlineData("Messiah Complex", 0, 0, 0, 90, 90, 0)]
    [InlineData("Galaxy Brain", 0, 0, 0, 100, 0, 100)]
    [InlineData("Well-Adjusted", 50, 45, 60, 40, 55, 50)]
    [InlineData("Identity Crisis", 80, 100, 90, 85, 80, 95)]
    public void AnExoticShape_HasASecretName(string name, int normie, int empath, int psycho, int schizo, int narcissist, int autist)
    {
        var leanings = new Leanings { Normie = normie, Empath = empath, Psycho = psycho, Schizo = schizo, Narcissist = narcissist, Autist = autist };
        Assert.Equal(name, BentBuilds.Secret(leanings)?.Name);
        var (bent, tack) = LeaningRules.Build(leanings);
        Assert.Equal(name, BentBuilds.Label(bent, tack, leanings));
    }

    [Fact]
    public void AnOrdinaryShape_HasNone_AndIsNamedByDegreeBentAndTack()
    {
        Assert.Null(BentBuilds.Secret(null));
        Assert.Null(BentBuilds.Secret(LeaningRules.None));
        foreach (var bent in BentRules.All)
            foreach (var tack in BentRules.All)
                Assert.Null(BentBuilds.Secret(LeaningRules.From(bent, tack)));
        Assert.Null(BentBuilds.Secret(new Leanings { Normie = 94 }));
        Assert.Null(BentBuilds.Secret(new Leanings { Empath = 100, Narcissist = 10 }));

        Assert.Equal("Kinda Normie", BentBuilds.Label(Bent.Normie, Bent.Unset, new Leanings { Normie = 30 }));
        Assert.Equal("Full-on Normie", BentBuilds.Label(Bent.Normie, Bent.Unset, new Leanings { Normie = 90, Empath = 20 }));
        Assert.Equal("Autist → Empath", BentBuilds.Label(Bent.Autist, Bent.Empath, null));
        Assert.Equal("Full-on Autist → Empath", BentBuilds.Label(Bent.Autist, Bent.Empath, new Leanings { Autist = 90, Empath = 45 }));
        Assert.Equal("Not set", BentBuilds.Name(Bent.Unset, Bent.Unset));
    }

    [Fact]
    public void SecretNames_AreUnique_ReachableAndNeverInAStandpoint()
    {
        Assert.Equal(BentBuilds.Secrets.Count, BentBuilds.Secrets.Select(s => s.Name).Distinct().Count());
        Assert.All(BentBuilds.Secrets, secret =>
        {
            Assert.Equal(secret, BentBuilds.Secret(secret.AtLeast));
            Assert.False(string.IsNullOrWhiteSpace(secret.Note));
            foreach (var bent in BentRules.All) Assert.True(secret.AtLeast.Of(bent) <= secret.AtMost.Of(bent));
        });
    }

    [Fact]
    public void TheCatalogue_SaysWhereTheDegreesStart_AndWhatASlightBentCosts()
    {
        var catalogue = BentBuilds.Catalogue;
        Assert.Equal(new[] { BentDegree.Kinda, BentDegree.Plain, BentDegree.FullOn }, catalogue.Degrees.Select(d => d.Degree));
        Assert.Equal(new[] { 1, LeaningRules.PlainFrom, LeaningRules.FullOnFrom }, catalogue.Degrees.Select(d => d.From));
        Assert.All(catalogue.Degrees, d => Assert.Equal(d.Degree, LeaningRules.Degree(d.From)));
        Assert.Equal(LeaningRules.TackFloor, catalogue.TackFloor);
        Assert.Equal(LeaningRules.Max, catalogue.Max);
        Assert.True(catalogue.UsualTack >= catalogue.TackFloor && catalogue.UsualTack < catalogue.Usual);
        Assert.Same(BentBuilds.Secrets, catalogue.Secrets);
        Assert.All(catalogue.Builds, b => Assert.InRange(b.StaminaKinda, b.Stamina, 1));
    }

    [Theory]
    [InlineData("autist 90, empath 45", 0, 45, 0, 0, 0, 90)]
    [InlineData("Normie: 100", 100, 0, 0, 0, 0, 0)]
    [InlineData("psycho=80; schizo 10", 0, 0, 80, 10, 0, 0)]
    public void Parse_TakesWordsWithANumber(string text, int normie, int empath, int psycho, int schizo, int narcissist, int autist)
    {
        Assert.Equal(new Leanings { Normie = normie, Empath = empath, Psycho = psycho, Schizo = schizo, Narcissist = narcissist, Autist = autist },
            LeaningRules.Parse(text));
    }

    [Theory]
    [InlineData("very autist")]
    [InlineData("autist")]
    [InlineData("kind 40")]
    public void Parse_GivesUp_OnAnythingElse(string text)
    {
        Assert.Null(LeaningRules.Parse(text));
    }

    [Fact]
    public void Text_ListsWhatTheyLean_HighestFirst()
    {
        Assert.Equal("autist 90, empath 45", LeaningRules.Text(new Leanings { Empath = 45, Autist = 90 }));
        Assert.Equal("none", LeaningRules.Text(null));
        Assert.Equal(new Leanings { Empath = 45, Autist = 90 }, LeaningRules.Parse(LeaningRules.Text(new Leanings { Empath = 45, Autist = 90 })));
    }

    [Fact]
    public void TheCastSummary_CarriesEachOnesShape()
    {
        var shaped = new Leanings { Schizo = 95, Autist = 35 };
        var summary = BentBuilds.Summarize(new (Guid, string, BentRead?)[]
        {
            (Guid.NewGuid(), "Pim", new(Bent.Schizo, Bent.Autist, "", true, Leanings: shaped)),
            (Guid.NewGuid(), "Mia", new(Bent.Empath, Bent.Psycho, "", false)),
            (Guid.NewGuid(), "Rik", null),
        });
        Assert.Equal(shaped, summary.Members.Single(m => m.Name == "Pim").Leanings);
        Assert.Equal(LeaningRules.From(Bent.Empath, Bent.Psycho), summary.Members.Single(m => m.Name == "Mia").Leanings);
        Assert.Equal(LeaningRules.None, summary.Members.Single(m => m.Name == "Rik").Leanings);
    }
}
