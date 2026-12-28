using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World.Desires;
using PartyTown.World.Self;

namespace BackendTest;

public class CrossingTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 20, 0, 0, TimeSpan.Zero);
    private static readonly Guid Denise = Guid.NewGuid();
    private static readonly Want Equal = new("to be Justin's equal at The Works, not his heir.");
    private static readonly Want Owed = new("sit down with her about them", "Dan", "2 d ago; said again twice since");

    private static Desire Promise(int again, Guid toward, DesireStatus status = DesireStatus.Active, long? until = null) => new()
    {
        Text = $"talk about them ({again})", Source = DesireSource.Promise, TargetId = toward, Again = again, Status = status, Until = until,
        Since = Now.AddDays(-2).ToUnixTimeMilliseconds(),
    };

    private static List<Want> InPlay(params Desire[] dans)
        => Want.InPlay(null, new (string, IReadOnlyList<Desire>)[] { ("Dan", dans) }, Denise, Now);

    [Fact]
    public void InPlay_APromiseCountsOnceItWasPutOff_AndOnlyTowardThem()
    {
        Assert.Empty(InPlay(Promise(0, Denise)));
        Assert.Empty(InPlay(Promise(2, Guid.NewGuid())));
        Assert.Empty(InPlay(Promise(2, Denise, DesireStatus.Fulfilled)));
        Assert.Empty(InPlay(Promise(2, Denise, until: Now.AddHours(-1).ToUnixTimeMilliseconds())));

        var most = Assert.Single(InPlay(Promise(1, Denise), Promise(3, Denise)));
        Assert.Equal("Dan", most.From);
        Assert.Contains("(3)", most.Text);
        Assert.Contains("said again 3 times since", most.Since);
    }

    [Fact]
    public void InPlay_TheirOwnWantsAreInPlay_WhoeverIsThere()
    {
        var wants = Want.InPlay(new DesiresView(new List<Desire> { new() { Text = "to be an equal", Status = DesireStatus.Active } }, new List<Desire>(), 0),
            Array.Empty<(string, IReadOnlyList<Desire>)>(), Denise, Now);
        Assert.False(Assert.Single(wants).Owed);
    }

    [Fact]
    public async Task Wants_SomeoneWhoseReadHangs_CostsThemOnlyTheirPromise_NotWhatTheyWantThemselves()
    {
        var (party, dan, lena) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var factory = new Mock<IGrainFactory>();
        void Reads(Guid who, Task<DesiresView> view)
        {
            var grain = new Mock<IDesiresGrain>();
            grain.Setup(g => g.GetAsync()).Returns(view);
            factory.Setup(f => f.GetGrain<IDesiresGrain>(PartyTown.World.WorldKeys.Life(party, who), null)).Returns(grain.Object);
        }
        DesiresView View(List<Desire>? own = null, List<Desire>? acquired = null) => new(own ?? new(), acquired ?? new(), 0);
        Reads(Denise, Task.FromResult(View(own: new() { new() { Text = "to be an equal", Status = DesireStatus.Active } })));
        Reads(dan, new TaskCompletionSource<DesiresView>().Task);
        Reads(lena, Task.FromResult(View(acquired: new() { new()
        {
            Text = "tell her why", Source = DesireSource.Promise, TargetId = Denise, Again = 2, Status = DesireStatus.Active,
            Since = DateTimeOffset.UtcNow.AddDays(-2).ToUnixTimeMilliseconds(),
        } })));
        ParticipantView Here(Guid id, string name) => new(id, name, DriverKind.LLM);

        var wants = await new Carrying(new Infrastructure.MenuJudge(() => null), factory.Object, NullLogger<Carrying>.Instance)
            .WantsAsync(party, Denise, new[] { Here(Denise, "Denise"), Here(dan, "Dan"), Here(lena, "Lena") });

        Assert.Equal(new[] { null, "Lena" }, wants.Select(w => w.From));
    }

    private static SystemOneAnswers Answers(double crossed, double stand = 0.95, double peace = 0.05)
    {
        var answers = new SystemOneAnswers();
        answers.Choices[Crossing.Key] = new Dictionary<string, double> { [LettingOn.Nothing] = 1 - crossed, ["w1"] = crossed };
        answers.Nouls[Crossing.StandKey] = stand;
        answers.Nouls[Crossing.PeaceKey] = peace;
        return answers;
    }

    private static int Stands(double crossed, double stand, double peace, double spent = 0, long pressedAt = 0)
    {
        var random = new Random(2);
        var items = Crossing.Items(new[] { Equal }, new CarriedSnapshot { WantPressedAt = pressedAt });
        return Enumerable.Range(0, 300).Count(_ => LettingOn.Pick(Answers(crossed, stand, peace), items, 0.2, Now, random, spent: spent) is { Show: true, Kind: CarriedKind.Want });
    }

    [Fact]
    public void Pick_SomeoneWhoStandsForThingsSaysSo_AndAPeacekeeperMostlyLetsItGo()
    {
        Assert.InRange(Stands(0.98, 1, 0.02), 240, 300);
        Assert.InRange(Stands(0.98, 0.89, 0.85), 5, 90);
        Assert.Equal(0, Stands(0.38, 1, 0));
    }

    [Theory]
    [InlineData(0.49, 0.49, 280, 300)]
    [InlineData(0.2, 0.2, 0, 0)]
    public void Pick_ALineAgainstTwoWantsAtOnce_CrossesThemAsMuchAsOneAgainstOne(double first, double second, int least, int most)
    {
        var random = new Random(2);
        var items = Crossing.Items(new[] { Equal, Owed }, null);
        SystemOneAnswers Both()
        {
            var answers = new SystemOneAnswers();
            answers.Choices[Crossing.Key] = new Dictionary<string, double> { [LettingOn.Nothing] = 1 - first - second, ["w1"] = first, ["w2"] = second };
            return answers;
        }

        var drawn = Enumerable.Range(0, 300).Select(_ => LettingOn.Pick(Both(), items, 0.2, Now, random)).Where(s => s is not null).ToList();

        Assert.InRange(drawn.Count, least, most);
        if (most > 0) Assert.Equal(2, drawn.Select(s => s!.What.Option).Distinct().Count());
    }

    [Fact]
    public void Pick_ItWearsOffWhenItJustCameUpOrTheyAreSpent()
    {
        var fresh = Stands(0.98, 1, 0);
        Assert.True(Stands(0.98, 1, 0, pressedAt: Now.ToUnixTimeMilliseconds()) < fresh / 2);
        Assert.True(Stands(0.98, 1, 0, spent: 2) < fresh / 2);
    }

    [Fact]
    public void Cue_SaysWhatWasCrossed_AndLeavesTheWordsToThem()
    {
        var items = Crossing.Items(new[] { Equal, Owed }, null);

        Assert.StartsWith("What was just said goes against something you want: to be Justin's equal at The Works, not his heir. You don't let it pass.",
            LettingOn.Cue(new LettingOn.Stirred(items[0], true, 0.9), null));
        Assert.StartsWith("Dan is putting off what they told you, again: sit down with her about them. You let it pass",
            LettingOn.Cue(new LettingOn.Stirred(items[1], false, 0.3), null));
    }

    [Fact]
    public void State_AWantIsAFactForTheJudge_WithoutAKnotOrAnythingUnsaid()
    {
        var state = LettingOn.State("Denise", null, Crossing.Items(new[] { Equal, Owed }, null), Now)!;
        Assert.Contains("What Denise wants: to be Justin's equal", state);
        Assert.Contains("What Dan told Denise and hasn't done yet: sit down with her about them, 2 d ago; said again twice since", state);
    }
}
