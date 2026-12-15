using PartyTown.World.Places;
using PartyTown.World.Self;

namespace BackendTest;

public class TouchTest
{
    private static readonly string[] All = Poses.Pair;
    private static readonly TieRead Stranger = new(0.5, 0);
    private static readonly TieRead Acquaintance = new(4, 0);
    private static readonly TieRead Friend = new(20, 0.2);
    private static readonly TieRead Close = new(20, 0.5);

    [Fact]
    public void CompanyCanWaveBackJoinADanceOrCheerFromTheSidelines()
    {
        var me = new Body { ParticipantId = Guid.NewGuid() };
        var other = new Body { ParticipantId = Guid.NewGuid(), Pose = Poses.Wave };
        Assert.Equal(Poses.Wave, Touch.Response(me, other, "Denise")?.Verb);
        other.Pose = Poses.Dance;
        Assert.Equal(Poses.Dance, Touch.Response(me, other, "Denise")?.Verb);
        me.Pose = Poses.Lounge;
        Assert.Equal(Poses.Cheer, Touch.Response(me, other, "Denise")?.Verb);
        other.Pose = Poses.Strike;
        Assert.Equal(Poses.Cheer, Touch.Response(me, other, "Denise")?.Verb);
        me.Pose = Poses.Hug;
        Assert.Null(Touch.Response(me, other, "Denise"));
        other.Pose = Poses.Cheer;
        other.PoseWith = Guid.NewGuid();
        Assert.Null(Touch.Response(me, other, "Denise"));
    }

    [Fact]
    public void Strangers_GetNothing() => Assert.Empty(Touch.Offered(All, Stranger, Friend, false));

    [Fact]
    public void Acquaintances_HighFive() => Assert.Equal(new[] { Poses.HighFive }, Touch.Offered(All, Acquaintance, Friend, false));

    [Fact]
    public void Friends_Hug() => Assert.Equal(new[] { Poses.Hug, Poses.HighFive }, Touch.Offered(All, Friend, Friend, false));

    [Fact]
    public void Close_BothWays_HoldHandsAndSlowDance()
    {
        Assert.Contains(Poses.HoldHands, Touch.Offered(All, Close, Close, mutualClosest: true));
        Assert.Contains(Poses.SlowDance, Touch.Offered(All, Close, Close, mutualClosest: true));
        Assert.DoesNotContain(Poses.HoldHands, Touch.Offered(All, Close, Friend, mutualClosest: true));
        Assert.DoesNotContain(Poses.HoldHands, Touch.Offered(All, Close, Close, mutualClosest: false));
    }

    [Fact]
    public void AHighFive_NeedsItsMoment()
    {
        const long now = 10_000_000;
        var fresh = now - 60_000;
        var old = now - (long)Touch.Fresh.TotalMilliseconds - 1;

        Assert.True(Touch.Moment(now, old, fresh, 0));
        Assert.True(Touch.Moment(now, old, old, fresh));
        Assert.False(Touch.Moment(now, old, old, old));
        Assert.False(Touch.Fits(Poses.HighFive, moment: false, null, now));
        Assert.True(Touch.Fits(Poses.HighFive, moment: true, null, now));
        Assert.True(Touch.Fits(Poses.Hug, moment: false, null, now));
    }

    [Fact]
    public void APassingGesture_IsNotRepeatedWithinTheHour_HoldingHandsIs()
    {
        const long now = 10_000_000;
        var other = Guid.NewGuid();
        var hug = new PartyTown.World.Apps.Affordance("together", "Hug Anne", 0, other, Poses.Hug);
        var done = new PartyTown.World.WorldActivity { App = "together", Action = "pose", Affordance = hug.Key, Ts = now - 600_000 };
        var refused = done with { App = "life", Action = "rest", Ts = now - 60_000 };

        Assert.Equal(done.Ts, Touch.LastDone(hug.Key, new[] { refused, done }));
        Assert.Null(Touch.LastDone(hug.Key, new[] { refused }));
        Assert.False(Touch.Fits(Poses.Hug, moment: true, done.Ts, now));
        Assert.True(Touch.Fits(Poses.Hug, moment: true, now - (long)Touch.Again.TotalMilliseconds, now));
        Assert.True(Touch.Fits(Poses.HoldHands, moment: false, done.Ts, now));
    }

    [Fact]
    public void Strain_BlocksEvenAHighFive() => Assert.Empty(Touch.Offered(All, new TieRead(30, -0.3), Friend, false));
}
