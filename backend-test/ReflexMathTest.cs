using PartyTown.Model;
using PartyTown.World.Reflex;

namespace BackendTest;

public class ReflexMathTest
{
    private static readonly Guid Someone = Guid.NewGuid();

    private static Percept P(PerceptKind kind, bool human = false, bool named = false, bool near = true)
        => new(kind, Someone, "Hana", human, Named: named, Near: near);

    private static Landscape L(double impulsivity = 0.5, double chattiness = 0.5, bool human = false) => new(impulsivity, chattiness, human);

    [Fact]
    public void Aura_ReachesWhoeverTheyWalkUpTo_AndNobodyIsLabelledHuman()
    {
        var near = P(PerceptKind.Arrival, human: true) with { FromAura = "the air feels older around him." };
        var far = near with { Near = false };

        Assert.Equal("Hana just walked up and is now right next to Justin. Up close: the air feels older around him.", ReflexWeighing.Event(near, "Justin"));
        Assert.DoesNotContain("older", ReflexWeighing.Event(far, "Justin"));
        Assert.DoesNotContain("real person", ReflexWeighing.Event(P(PerceptKind.Speech, human: true), "Justin"));
    }

    [Fact]
    public void Aura_IsOneShortLine_OrNothing()
    {
        Assert.Null(Persona.CleanAura("   "));
        Assert.Equal("cold and very old", Persona.CleanAura("  cold\n and   very old "));
        Assert.Equal(Persona.MaxAura, Persona.CleanAura(new string('x', 100))!.Length);
    }

    [Fact]
    public void Load_DemandsCombine_AndStayBelowTheCap()
    {
        var shift = ReflexMath.Load(1, onShift: true, away: false, occupied: false, talkingElsewhere: false);
        var shiftAndTalking = ReflexMath.Load(1, onShift: true, away: false, occupied: false, talkingElsewhere: true);

        Assert.Equal(0.4, ReflexMath.Load(1, false, false, false, false, distressed: true), 6);
        Assert.Equal(0, ReflexMath.Load(1, false, false, false, false));
        Assert.True(shiftAndTalking > shift);
        Assert.Equal(ReflexMath.MaxLoad, ReflexMath.Load(0, true, true, true, true));
    }

    [Fact]
    public void Phone_CostsTheRoomAroundYou_NotTheNextMessage()
    {
        Assert.False(ReflexMath.Occupies("on their phone, texting", onDevice: true, PerceptKind.Direct));
        Assert.True(ReflexMath.Occupies("on their phone, texting", onDevice: true, PerceptKind.Arrival));
        Assert.True(ReflexMath.Occupies("working", onDevice: false, PerceptKind.Direct));
        Assert.False(ReflexMath.Occupies(null, onDevice: false, PerceptKind.Arrival));
    }

    [Fact]
    public void Surprise_SomeoneJustTalkedTo_IsNoNews_StrangerIsFull()
    {
        Assert.True(ReflexMath.Surprise(0.1) < 0.02);
        Assert.Equal(1, ReflexMath.Surprise(null));
        Assert.True(ReflexMath.Surprise(24) > 0.9);
    }

    [Fact]
    public void Arrival_OfColleagueJustSeen_IsBarelyNoticedNextToAStranger()
    {
        var colleague = ReflexMath.Strength(P(PerceptKind.Arrival), new Bond(30, 0, 0.1), 0);
        var stranger = ReflexMath.Strength(P(PerceptKind.Arrival), Bond.None, 0);

        Assert.True(stranger > colleague + 0.2);
    }

    [Fact]
    public void Busy_RoomChatter_IsFilteredOut_ButOwnNameGetsThrough()
    {
        var chatter = ReflexMath.Strength(P(PerceptKind.Line), Bond.None, 0);
        var named = ReflexMath.Strength(P(PerceptKind.Line, named: true), Bond.None, 0);

        Assert.False(ReflexMath.Noticed(chatter, load: 0.8, unit: 0.99));
        Assert.True(ReflexMath.Noticed(named, load: 0.8, unit: 0));
    }

    [Fact]
    public void Idle_EvenRoomChatter_IsNoticed()
        => Assert.True(ReflexMath.Noticed(ReflexMath.Strength(P(PerceptKind.Line), Bond.None, 0), load: 0, unit: 0.5));

    [Fact]
    public void Repetition_Habituates_AndRecoversWithTime()
    {
        var fresh = ReflexMath.Strength(P(PerceptKind.Speech), Bond.None, 0);
        var worn = ReflexMath.Strength(P(PerceptKind.Speech), Bond.None, 4);

        Assert.True(worn < fresh / 2);
        Assert.Equal(2, ReflexMath.Recover(4, ReflexMath.HabitHalfLifeMinutes), 6);
    }

    [Theory]
    [InlineData(PerceptKind.Direct)]
    [InlineData(PerceptKind.Knock)]
    public void BeingAddressed_DoesNotHabituateAway(PerceptKind kind)
    {
        var nagged = ReflexMath.Strength(P(kind), Bond.None, 50);

        Assert.True(ReflexMath.Noticed(nagged, load: 0.3, unit: 0));
    }

    [Fact]
    public void Human_IsNeverHabituatedAway()
    {
        var pestered = ReflexMath.Strength(P(PerceptKind.Direct, human: true), Bond.None, 50);

        Assert.True(ReflexMath.Noticed(pestered, load: 0.3, unit: 0));
    }

    [Fact]
    public void Landscape_AverageTraits_LeaveSystemOnesWeighingAlone()
    {
        var weighed = new Dictionary<string, double> { [ReflexOptions.Now] = 0.19, [ReflexOptions.Brief] = 0.43, [ReflexOptions.Soon] = 0.37, [ReflexOptions.Leave] = 0.01 };

        var shaped = ReflexMath.Shape(weighed, L());

        foreach (var (option, p) in weighed) Assert.Equal(p, shaped[option], 6);
    }

    [Fact]
    public void Landscape_ImpulsivePeopleAnswer_DeliberatePeopleFinishFirst()
    {
        var weighed = new Dictionary<string, double> { [ReflexOptions.Now] = 0.5, [ReflexOptions.Soon] = 0.5 };

        Assert.True(ReflexMath.Shape(weighed, L(impulsivity: 0.9))[ReflexOptions.Now] > 0.6);
        Assert.True(ReflexMath.Shape(weighed, L(impulsivity: 0.1))[ReflexOptions.Soon] > 0.6);
    }

    [Fact]
    public void Landscape_ChattyPeopleGreet_QuietPeopleNod()
    {
        var weighed = new Dictionary<string, double> { [ReflexOptions.Greet] = 0.5, [ReflexOptions.Nod] = 0.5 };

        Assert.True(ReflexMath.Shape(weighed, L(chattiness: 0.9))[ReflexOptions.Greet] > 0.6);
        Assert.True(ReflexMath.Shape(weighed, L(chattiness: 0.1))[ReflexOptions.Nod] > 0.6);
    }

    [Fact]
    public void Landscape_AHumanIsNeverLeftOnRead()
    {
        var weighed = new Dictionary<string, double> { [ReflexOptions.Soon] = 0.2, [ReflexOptions.Leave] = 0.8 };

        Assert.Equal(0, ReflexMath.Shape(weighed, L(human: true))[ReflexOptions.Leave]);
    }

    [Fact]
    public void Landscape_EvenIfSystemOneSaysLeaveOutright_AHumanStillGetsAnAnswer()
    {
        var weighed = new Dictionary<string, double> { [ReflexOptions.Soon] = 0, [ReflexOptions.Leave] = 1 };

        var shaped = ReflexMath.Shape(weighed, L(human: true));

        Assert.Equal(1, shaped[ReflexOptions.Soon], 6);
    }

    [Fact]
    public void Torn_OnlyWhenNoClearWinner()
    {
        Assert.True(ReflexMath.Torn(new Dictionary<string, double> { ["a"] = 0.46, ["b"] = 0.44, ["c"] = 0.1 }));
        Assert.False(ReflexMath.Torn(new Dictionary<string, double> { ["a"] = 0.7, ["b"] = 0.3 }));
    }

    [Theory]
    [InlineData(0.0001, 0.0)]
    [InlineData(0.5, 0.25)]
    [InlineData(0.9999, 0.5)]
    public void Timing_StaysInBounds(double u1, double u2)
    {
        Assert.InRange(ReflexMath.ReplyLag(PerceptKind.Speech, 0, u1, u2).TotalSeconds, 0.2, 2);
        Assert.InRange(ReflexMath.ReplyLag(PerceptKind.Direct, 1, u1, u2).TotalSeconds, 0.2, 12);
        Assert.InRange(ReflexMath.PutOff(1, owed: true, u1, u2).TotalMinutes, 0.75, ReflexMath.OwedWithin.TotalMinutes);
        Assert.InRange(ReflexMath.PutOff(1, owed: false, u1, u2).TotalMinutes, 0.75, 45);
    }

    private static Intention Held(long due, long? owed = null, long forget = long.MaxValue)
        => new() { DueAt = due, OwedBy = owed, ForgetAt = forget, FromName = "Hana", Gist = "lunch?" };

    [Fact]
    public void Intention_Waits_UntilDue()
        => Assert.Equal(IntentionStep.Wait, Intentions.Step(Held(100), 50, 0));

    [Fact]
    public void Intention_WhenBusy_WaitsForABreakpoint()
    {
        Assert.Equal(IntentionStep.Postpone, Intentions.Step(Held(100), 100, 0.9));
        Assert.Equal(IntentionStep.Surface, Intentions.Step(Held(100), 100, 0.2));
    }

    [Theory]
    [InlineData(true, false, 200)]
    [InlineData(false, true, 200)]
    [InlineData(false, false, 5_500)]
    public void APostponedIntention_NeverLooksBackInTime(bool asleep, bool talking, long owedBy)
    {
        var held = Held(100, owed: owedBy, forget: 10_000_000);
        held.PromiseId = Guid.NewGuid();
        const long now = 5_000;

        Assert.Equal(IntentionStep.Postpone, Intentions.Step(held, now, 0.9, asleep, talking));
        Intentions.Postpone(held, now, asleep);

        Assert.True(Intentions.NextLook(new[] { held }) > now);
        Assert.Equal(owedBy <= now ? held.DueAt : owedBy, held.OwedBy);
    }

    [Fact]
    public void TheQuickLine_IsRecorded_TheReplyOnItsWayIsnt_AndOtherSpeechSettlesOnlyReflexsHolds()
    {
        var room = Guid.NewGuid();
        var acking = Held(100);
        acking.RoomId = room;
        acking.Acking = true;
        var promised = Held(100);
        promised.RoomId = room;
        promised.PromiseId = Guid.NewGuid();
        var elsewhere = Held(100);
        elsewhere.RoomId = Guid.NewGuid();
        var held = new List<Intention> { acking, promised, elsewhere };

        Assert.Equal(Spoken.Ignored, Intentions.Spoke(held, room, 990, initiated: false));
        Assert.Equal((true, (int?)null), (acking.Acking, acking.AckedId));

        Assert.Equal(Spoken.Acked, Intentions.Spoke(held, room, 991, initiated: true));
        Assert.Equal((false, (int?)991), (acking.Acking, acking.AckedId));
        Assert.Equal(3, held.Count);

        Assert.Equal(Spoken.Settles, Intentions.Spoke(held, room, 992, initiated: false));
        Assert.Equal(new[] { promised, elsewhere }, held);
    }

    [Fact]
    public void StillOwed_LooksAtWhatCameAfterThePromiseLine_ByIdWhenItHasOne()
    {
        static ChatMessage Line(int id, long at) => new() { MessageId = id, SendAt = at, Content = "x" };
        var lines = new[] { Line(4, 9_000), Line(5, 1_000), Line(6, 2_000) };
        var byId = Held(100);
        byId.SaidId = 5;
        byId.HeldAt = 50_000;
        var byTime = Held(100);
        byTime.HeldAt = 1_500;

        Assert.Equal(new[] { 5, 6 }, StillOwed.Since(lines, byId).Select(m => m.MessageId));
        Assert.Equal(new[] { 6 }, lines.Where(m => StillOwed.After(m, byId)).Select(m => m.MessageId));
        Assert.Equal(new[] { 4, 6 }, lines.Where(m => StillOwed.After(m, byTime)).Select(m => m.MessageId));
    }

    [Fact]
    public void Asleep_TheyLookAgainLessOften()
    {
        var held = Held(100, owed: 200);
        Intentions.Postpone(held, 5_000, asleep: true);
        Assert.Equal(5_000 + (long)ReflexMath.AsleepCheck.TotalMilliseconds, held.DueAt);
    }

    [Fact]
    public void Talking_HoldsBackOnlyAPromisesGetBack()
    {
        var hold = Held(100, owed: 200);
        var promise = Held(100, owed: 200);
        promise.PromiseId = Guid.NewGuid();

        Assert.Equal(IntentionStep.Surface, Intentions.Step(hold, 300, 0, talking: true));
        Assert.Equal(IntentionStep.Postpone, Intentions.Step(promise, 300, 0, talking: true));
        Assert.Equal(IntentionStep.Wait, Intentions.Step(promise, 50, 0, talking: true));
    }

    [Fact]
    public void StillOwed_KeptOrLetOff_OrNoView()
    {
        var given = new PartyTown.Services.SystemOne.SystemOneAnswers();
        given.Nouls[StillOwed.Given] = 0.8;
        var released = new PartyTown.Services.SystemOne.SystemOneAnswers();
        released.Nouls[StillOwed.Released] = 0.8;

        Assert.Equal(PartyTown.World.Desires.DesireStatus.Fulfilled, StillOwed.Settled(given));
        Assert.Equal(PartyTown.World.Desires.DesireStatus.Abandoned, StillOwed.Settled(released));
        Assert.Null(StillOwed.Settled(new PartyTown.Services.SystemOne.SystemOneAnswers()));
    }

    [Fact]
    public void Intention_Asleep_WaitsForThemToWake_ButCanStillSlipTheirMind()
    {
        Assert.Equal(IntentionStep.Wait, Intentions.Step(Held(100, owed: 200), 50, 0, asleep: true));
        Assert.Equal(IntentionStep.Postpone, Intentions.Step(Held(100, owed: 200), 300, 0, asleep: true));
        Assert.Equal(IntentionStep.Forget, Intentions.Step(Held(100, forget: 150), 300, 0, asleep: true));
    }

    [Fact]
    public void APromisedGetBack_IsHeldTillItsWhen_AndForgottenOnlyAfterThat()
    {
        var promised = new Promised(Guid.NewGuid(), Guid.NewGuid(), "Hana", false, "lunch?", Guid.NewGuid(), 10_000_000);

        var held = Intentions.Hold(promised, "drafting", 1_000);
        var owed = Intentions.Hold(promised with { ToHuman = true }, "", 1_000);

        Assert.Equal((10_000_000L, 10_000_000 + (long)ReflexMath.ForgottenAfter.TotalMilliseconds), (held.DueAt, held.ForgetAt));
        Assert.Null(held.OwedBy);
        Assert.Equal(10_000_000 + (long)ReflexMath.OwedWithin.TotalMilliseconds, owed.OwedBy);
        Assert.Equal(promised.PromiseId, held.PromiseId);
    }

    [Fact]
    public void Mind_LeavesPromisesToWhatTheyOwe()
        => Assert.Equal(string.Empty, Intentions.Render(new[] { Intentions.Hold(new Promised(Guid.NewGuid(), Guid.NewGuid(), "Hana", false, "lunch?", Guid.NewGuid(), 5), "", 1) }));

    [Fact]
    public void Intention_OwedToAHuman_HappensByTheDeadlineHoweverBusy()
    {
        Assert.Equal(IntentionStep.Surface, Intentions.Step(Held(100, owed: 200), 200, 0.95));
        Assert.Equal(IntentionStep.Postpone, Intentions.Step(Held(100, owed: 200), 150, 0.95));
    }

    [Fact]
    public void Intention_NobodyOwed_SlipsTheirMind()
        => Assert.Equal(IntentionStep.Forget, Intentions.Step(Held(100, forget: 300), 300, 0.1));

    [Fact]
    public void Intention_FollowUp_ComesToMindSooner_KeepingWhatTheyMeantToAnswer()
    {
        var i = Held(1000);
        var asked = i.Gist;

        Intentions.Renew(i, "Fine. Take the night.", 200);

        Assert.Equal(600, i.DueAt);
        Assert.Equal(asked, i.Gist);
        Assert.Equal("Fine. Take the night.", i.Latest);
        Assert.Equal($"\"{asked}\", then later \"Fine. Take the night.\"", Intentions.Said(i));
    }

    [Fact]
    public void Verdict_PastTheGatesDeadline_IsLate()
    {
        var p = new Percept(PerceptKind.Direct, Guid.NewGuid(), "Ana", true, "hi", Deadline: 1000);

        Assert.False(ReflexMath.Late(p, 1000));
        Assert.True(ReflexMath.Late(p, 1001));
        Assert.False(ReflexMath.Late(p with { Deadline = null }, 99_999));
    }

    [Fact]
    public void Intention_NextLook_IsTheEarliest_CountingDeadlines()
    {
        Assert.Null(Intentions.NextLook(Array.Empty<Intention>()));
        Assert.Equal(150, Intentions.NextLook(new[] { Held(300), Held(400, owed: 150) }));
    }

    [Fact]
    public void Intention_Render_NamesWhoTheyMeantToGetBackTo()
    {
        Assert.Equal(string.Empty, Intentions.Render(Array.Empty<Intention>()));
        Assert.Contains("get back to Hana", Intentions.Render(new[] { Held(1) }));
    }
}
