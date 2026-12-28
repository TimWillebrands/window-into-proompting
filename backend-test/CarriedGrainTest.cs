using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Self;

namespace BackendTest;

public partial class WorldLifeTest
{
    private IPersonaCarriedGrain CarriedOf(Guid partyId, Guid who)
        => _fx.GrainFactory.GetGrain<IPersonaCarriedGrain>(WorldKeys.Life(partyId, who));

    [Fact]
    public async Task Carried_StartsWithNothingHeldAndALittleGive()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();

        var carried = await CarriedOf(partyId, denise).GetAsync();

        Assert.Empty(carried.Unsaid);
        Assert.Equal(CarriedRules.StartGive, carried.Give);
    }

    [Fact]
    public async Task Carried_AnUnsaidIsHeldOncePerThing_AndGoesWhenDropped()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var grain = CarriedOf(partyId, denise);
        var anne = Guid.NewGuid();

        var first = await grain.HoldAsync(anne, "I read her message about the flat and never answered it.", kept: false);
        var again = await grain.HoldAsync(anne, "I read her message about the flat and I never answered it.", kept: false);

        Assert.NotNull(first);
        Assert.Equal(first!.Id, again!.Id);
        Assert.Single((await grain.GetAsync()).Unsaid);

        Assert.True(await grain.DropAsync(first.Id));
        Assert.Empty((await grain.GetAsync()).Unsaid);
        Assert.False(await grain.DropAsync(first.Id));
    }

    [Fact]
    public async Task Carried_CoveringAnUnsaidIsCountedOnIt_AndMakesItExpected()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var grain = CarriedOf(partyId, denise);
        var held = await grain.HoldAsync(Guid.NewGuid(), "I told him the release was fine when it wasn't.", kept: true);

        await grain.PressedAsync(CarriedKind.Unsaid, held!.Id, show: false);

        var after = Assert.Single((await grain.GetAsync()).Unsaid);
        Assert.Equal(1, after.Covered);
        Assert.True(CarriedRules.Expected(after.PressedAt, DateTimeOffset.UtcNow, CarriedRules.UnsaidExpected) < 0.3);
    }

    [Fact]
    public async Task Carried_GiveMovesOnlyAfterSomethingWasShown_AndOnlyOnce()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var grain = CarriedOf(partyId, denise);

        Assert.Null(await grain.AppraisedAsync(1));

        await grain.PressedAsync(CarriedKind.Knot, null, show: false);
        Assert.Null(await grain.AppraisedAsync(1));

        await grain.PressedAsync(CarriedKind.Knot, null, show: true);
        var moved = await grain.AppraisedAsync(1);

        Assert.Equal(CarriedRules.Moved(CarriedRules.StartGive, 1), moved!.Value, 4);
        Assert.Null(await grain.AppraisedAsync(1));

        var carried = await grain.GetAsync();
        Assert.Equal(1, carried.Shown);
        Assert.Equal(1, carried.Covered);
        Assert.True(carried.KnotPressedAt > 0);
    }

    [Fact]
    public async Task Carried_GiveDropsWhenShowingWentBadly()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var grain = CarriedOf(partyId, denise);

        await grain.PressedAsync(CarriedKind.Knot, null, show: true);
        var moved = await grain.AppraisedAsync(0);

        Assert.Equal(CarriedRules.Moved(CarriedRules.StartGive, 0), moved!.Value, 4);
    }

    [Fact]
    public async Task Carried_ShowingSpendsMoreThanCovering_AndAnAuthorsGiveIsWhereItLives()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var grain = CarriedOf(partyId, denise);
        Assert.Equal(0, (await grain.GetAsync()).Spent);

        await grain.PressedAsync(CarriedKind.Want, null, show: false);
        Assert.Equal(CarriedRules.CoveredCosts, (await grain.GetAsync()).Spent, 3);
        await grain.PressedAsync(CarriedKind.Knot, null, show: true);
        await grain.SetGiveAsync(0.8);

        var carried = await grain.GetAsync();
        Assert.Equal(CarriedRules.CoveredCosts + CarriedRules.ShownCosts, carried.Spent, 3);
        Assert.True(carried.WantPressedAt > 0);
        Assert.Equal(0.8, carried.Give, 3);
        Assert.Equal(1, carried.Shown);
        Assert.Equal(0, carried.Covered);
    }

    [Fact]
    public async Task Carrying_NothingIsHeldBackRightAfterSomethingWasShown()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var judge = new CarryingJudge(kept: 1);
        var drawn = new LettingOn.Stirred(new LettingOn.Item(LettingOn.KnotOption, null, null, 0), Show: true, Odds: 0.7);

        await CarryingWith(judge).AfterAsync(partyId, denise, "Denise", Guid.NewGuid(), "Anne", drawn, "I would have come back.", HeldBack);

        Assert.Equal(0, judge.Asked);
        Assert.Empty((await CarriedOf(partyId, denise).GetAsync()).Unsaid);
    }

    [Fact]
    public async Task Carried_ForgettingSomeoneDropsOnlyWhatWasHeldTowardThem()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var grain = CarriedOf(partyId, denise);
        var anne = Guid.NewGuid();
        var dan = Guid.NewGuid();
        await grain.HoldAsync(anne, "I read her message about the flat and never answered it.", kept: false);
        await grain.HoldAsync(dan, "The night shift numbers were mine, not the vendor's.", kept: false);

        await grain.ForgetAsync(anne);

        Assert.Equal(dan, Assert.Single((await grain.GetAsync()).Unsaid).TowardId);
    }

    [Fact]
    public async Task Carried_ClearingStartsOver()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var grain = CarriedOf(partyId, denise);
        await grain.HoldAsync(Guid.NewGuid(), "The night shift numbers were mine, not the vendor's.", kept: true);
        await grain.SetGiveAsync(0.9);

        await grain.ClearAsync();

        var carried = await grain.GetAsync();
        Assert.Empty(carried.Unsaid);
        Assert.Equal(CarriedRules.StartGive, carried.Give);
    }

    private sealed class CarryingJudge(double? kept = null, double? isOut = null) : ISystemOneJudge
    {
        public int Asked { get; private set; }
        public string? State { get; private set; }
        public IReadOnlyCollection<string> Keys { get; private set; } = Array.Empty<string>();

        public Task<SystemOneAnswers> AskAsync(string state, IReadOnlyDictionary<string, SystemOneQuestion> questions, CancellationToken ct)
        {
            Asked++;
            State = state;
            Keys = questions.Keys.ToList();
            var answers = new SystemOneAnswers();
            if (kept is { } k && questions.ContainsKey(Carrying.KeptKey)) answers.Nouls[Carrying.KeptKey] = k;
            if (isOut is { } o && questions.ContainsKey(Carrying.OutKey)) answers.Nouls[Carrying.OutKey] = o;
            return Task.FromResult(answers);
        }
    }

    private Carrying CarryingWith(ISystemOneJudge judge) => new(judge, _fx.GrainFactory, NullLogger<Carrying>.Instance);

    private const string HeldBack = "If I tell her why I never answered, I'll have to say I wanted to come back.";

    [Fact]
    public async Task Carrying_AnAsideThatHeldSomethingBackBecomesAnUnsaid()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var anne = Guid.NewGuid();
        var judge = new CarryingJudge(kept: 0.8);

        await CarryingWith(judge).AfterAsync(partyId, denise, "Denise", anne, "Anne de Castelnaudary", null, "Three years is a long time.", HeldBack);

        var held = Assert.Single((await CarriedOf(partyId, denise).GetAsync()).Unsaid);
        Assert.Equal(anne, held.TowardId);
        Assert.Equal(HeldBack, held.Text);
        Assert.False(held.Kept);
        Assert.Equal(new[] { Carrying.KeptKey }, judge.Keys);
        Assert.Contains("toward Anne", Carrying.KeptQuestion("Denise", "Anne de Castelnaudary").Instructions);
        Assert.Contains(HeldBack, judge.State);
    }

    [Fact]
    public async Task Carrying_APassingAsideOrNoViewKeepsNothing()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var anne = Guid.NewGuid();

        await CarryingWith(new CarryingJudge(kept: 0.2)).AfterAsync(partyId, denise, "Denise", anne, "Anne", null, "Grab the wine.", "Long day. I should eat something.");
        await CarryingWith(new CarryingJudge()).AfterAsync(partyId, denise, "Denise", anne, "Anne", null, "Three years is a long time.", HeldBack);

        Assert.Empty((await CarriedOf(partyId, denise).GetAsync()).Unsaid);
    }

    [Fact]
    public async Task Carrying_NoAsideOrNobodyToHoldItTowardAsksNothing()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var judge = new CarryingJudge(kept: 1);

        await CarryingWith(judge).AfterAsync(partyId, denise, "Denise", Guid.NewGuid(), "Anne", null, "Grab the wine.", null);
        await CarryingWith(judge).AfterAsync(partyId, denise, "Denise", null, null, null, "Three years is a long time.", HeldBack);

        Assert.Equal(0, judge.Asked);
        Assert.Empty((await CarriedOf(partyId, denise).GetAsync()).Unsaid);
    }

    [Fact]
    public async Task Carrying_AnUnsaidThatWasReallySaidIsSettled_AndOneOnlyHintedAtStays()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var anne = Guid.NewGuid();
        var grain = CarriedOf(partyId, denise);
        var unsaid = (await grain.HoldAsync(anne, HeldBack, kept: true))!;
        var drawn = new LettingOn.Stirred(new LettingOn.Item("1", unsaid, "Anne", 0), Show: true, Odds: 0.7);

        await CarryingWith(new CarryingJudge(isOut: 0.3)).AfterAsync(partyId, denise, "Denise", anne, "Anne", drawn, "It was complicated.", null);

        var still = Assert.Single((await grain.GetAsync()).Unsaid);
        Assert.True(still.PressedAt > 0);

        await CarryingWith(new CarryingJudge(isOut: 0.9, kept: 0.9)).AfterAsync(partyId, denise, "Denise", anne, "Anne", drawn, "I didn't answer because I wanted to come back.", "There. I said it.");

        Assert.Empty((await grain.GetAsync()).Unsaid);
    }

    [Fact]
    public async Task Carrying_CoveringTheKnotIsNoted_AndAsksNothingWithoutAnAside()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var judge = new CarryingJudge(kept: 1, isOut: 1);
        var drawn = new LettingOn.Stirred(new LettingOn.Item(LettingOn.KnotOption, null, null, 0), Show: false, Odds: 0.2);

        await CarryingWith(judge).AfterAsync(partyId, denise, "Denise", Guid.NewGuid(), "Anne", drawn, "Who told you that?", null);

        var carried = await CarriedOf(partyId, denise).GetAsync();
        Assert.True(carried.KnotPressedAt > 0);
        Assert.Equal(1, carried.Covered);
        Assert.Equal(0, judge.Asked);
    }
}
