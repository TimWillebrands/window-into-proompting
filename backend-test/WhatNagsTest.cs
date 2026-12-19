using PartyTown.Model;
using PartyTown.World.Self;

namespace BackendTest;

public class WhatNagsTest
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 19, 7, 30, 0, TimeSpan.Zero);

    [Fact]
    public void WhatNags_IsDrawnOncePerPersonaPerDay()
    {
        var persona = Guid.NewGuid();

        Assert.Equal(SelfMath.NagKind(persona, Morning), SelfMath.NagKind(persona, Morning.AddHours(14)));
        Assert.Equal(SelfMath.WhatNags(persona, Morning), SelfMath.WhatNags(SelfMath.NagKind(persona, Morning)));
    }

    [Fact]
    public void WhatNags_IsAChoreLessThanHalfTheDays_AndEveryKindComesUp()
    {
        var persona = Guid.NewGuid();
        var kinds = Enumerable.Range(0, 2000).Select(d => SelfMath.NagKind(persona, Morning.AddDays(d))).ToList();
        var total = (double)SelfMath.Nags.Sum(n => n.Weight);

        for (var kind = 0; kind < SelfMath.Nags.Length; kind++)
            Assert.InRange(kinds.Count(k => k == kind) / 2000.0, SelfMath.Nags[kind].Weight / total - 0.05, SelfMath.Nags[kind].Weight / total + 0.05);
        Assert.True(SelfMath.Nags[0].Weight / total < 0.5);
    }

    [Fact]
    public void WhatNags_DiffersAcrossTheCastOnOneDay()
    {
        var kinds = Enumerable.Range(0, 40).Select(_ => SelfMath.NagKind(Guid.NewGuid(), Morning)).Distinct().ToList();

        Assert.Equal(SelfMath.Nags.Length, kinds.Count);
    }

    [Fact]
    public void TheDaysMaterial_SaysWhatNags_AndTheAskPointsAtIt()
    {
        var persona = Guid.NewGuid();
        var drawn = SelfMath.DayState(new SelfState(), Morning, persona, false, "", "", "", "");
        var aPerson = SelfMath.DayState(new SelfState(), Morning, persona, false, "", "", "", "", nags: 1);

        Assert.EndsWith(SelfMath.WhatNags(persona, Morning), drawn);
        Assert.Contains("What nags at them today is a person, not a task", aPerson);
        Assert.Contains("preoccupation: one plain sentence about them, with no \"I\" and no \"you\": what nags at them today (see What nags at them today)", SelfMath.DayAsk);
        Assert.DoesNotContain("a practical thing from their own life nagging", SelfMath.DayAsk);
    }

    [Fact]
    public void APerson_IsSomeoneTheSheetNames_AndOnlyTheirOwnSideOfIt()
    {
        var says = SelfMath.Nags[1].Says;

        Assert.Contains("someone their description names", says);
        Assert.Contains("the other person hasn't written, called, asked or done anything about it", says);
    }

    [Fact]
    public void AWant_IsOneTheyAlreadyHave_WhenTheyHaveOne()
        => Assert.Contains("one of \"What they want, lasting\" when that is given", SelfMath.Nags[2].Says);

    private static readonly Guid Justin = Guid.NewGuid();

    private static readonly CastMember[] Cast =
    {
        new() { Id = Justin, Name = "Justin Ruysch", DefaultDriver = DriverKind.LLM },
        new() { Id = Guid.NewGuid(), Name = "Denise", DefaultDriver = DriverKind.LLM },
        new() { Id = Guid.NewGuid(), Name = "Pieter Voss", DefaultDriver = DriverKind.LLM },
        new() { Id = Guid.NewGuid(), Name = "Anne de Castelnaudary", DefaultDriver = DriverKind.User },
        new() { Id = Guid.NewGuid(), Name = "Dan", DefaultDriver = DriverKind.LLM },
        new() { Id = Guid.NewGuid(), Name = "Narrator", DefaultDriver = DriverKind.System },
    };

    private const string Sheet = "You are Justin Ruysch. Denise is your CTO. At Meridiaan you worked under Arend Voss. You like the Danube.";

    [Theory]
    [InlineData("She keeps turning over something she never said to Anne at the last drinks.", "Anne de Castelnaudary")]
    [InlineData("Has not answered Anne de Castelnaudary's message about the trip south.", "Anne de Castelnaudary")]
    [InlineData("Keeps meaning to ask Dan what he thinks of the chapter.", "Dan")]
    public void ALineAboutSomeoneInTheWorld_ThatNothingTheyWereGivenNames_IsAStrangers(string line, string who)
        => Assert.Equal(who, SelfMath.Stranger(line, Cast, Justin, Sheet));

    [Theory]
    [InlineData("Justin keeps circling the night with Denise and hasn't said a word about it.")]
    [InlineData("Whether to tell Pieter Voss the thing about his father that he has kept back.")]
    [InlineData("Justin has not posted the tax letter.")]
    [InlineData("The Narrator would call it a slow week.")]
    [InlineData("Wants to see the Danube again and keeps not booking it.")]
    [InlineData("He has not told his sister Marijke whether he is coming home for Christmas.")]
    [InlineData("")]
    [InlineData(null)]
    public void SomeoneTheSheetNames_ByFirstNameOrFamilyName_Themselves_AndPeopleOutsideTheWorld_AreTheirs(string? line)
        => Assert.Null(SelfMath.Stranger(line, Cast, Justin, Sheet));

    [Fact]
    public void WhatTheDayWasGiven_AlsoMakesSomeoneKnown()
    {
        const string line = "Lunch with Anne on Thursday, which he keeps meaning to confirm.";

        Assert.Equal("Anne de Castelnaudary", SelfMath.Stranger(line, Cast, Justin, Sheet));
        Assert.Null(SelfMath.Stranger(line, Cast, Justin, Sheet + "\nFixed today: 12:30 lunch with Anne de Castelnaudary at the Café"));
    }

    [Fact]
    public void Threads_CarryNoMoreThanOneErrand()
    {
        Assert.Contains("No more than one of them is an errand, a repair or paperwork", PersonaSelfGrain.ThreadsSpec);
        Assert.Contains("someone they are getting closer to, drifting from or keep avoiding", PersonaSelfGrain.ThreadsSpec);
        Assert.Contains("never what someone else did or decided", PersonaSelfGrain.ThreadsSpec);
    }
}
