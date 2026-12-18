using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Apps;
using PartyTown.World.Desires;
using PartyTown.World.Places;
using PartyTown.World.Self;

namespace BackendTest;

public class PromisesTest
{
    private static readonly DateTimeOffset Sat = new(2026, 11, 7, 21, 25, 0, TimeSpan.FromHours(1));
    private static readonly Guid Pieter = Guid.NewGuid();

    private static Desire Justins(string when = PromiseRules.Soon, DateTimeOffset? at = null, bool coming = false)
        => PromiseRules.Make(Pieter, coming, "I'll write properly tomorrow.", "what was my father working on at Meridiaan?", when, at ?? Sat);

    [Fact]
    public void APromise_IsTheirDesireToKeepTheirWord()
    {
        var d = Justins();

        Assert.Equal(DesireSource.Promise, d.Source);
        Assert.Equal(DesireKind.Being, d.Kind);
        Assert.Equal(Pieter, d.TargetId);
        Assert.Equal("\"I'll write properly tomorrow.\", answering \"what was my father working on at Meridiaan?\"", d.Text);
    }

    [Fact]
    public void Soon_PressesAtOnce_AndLapsesAfterADay()
    {
        var d = Justins();
        var ms = Sat.ToUnixTimeMilliseconds();

        Assert.True(DesireRules.Pressing(d, ms));
        Assert.False(DesireRules.Fades(d, intrinsic: false, Sat.AddHours(23)));
        Assert.True(DesireRules.Fades(d, intrinsic: false, Sat.AddHours(24)));
    }

    [Fact]
    public void Tomorrow_PressesFromTheirMidnight()
    {
        var d = Justins(PromiseRules.Tomorrow);
        var midnight = new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.FromHours(1));

        Assert.False(DesireRules.Pressing(d, Sat.ToUnixTimeMilliseconds()));
        Assert.True(DesireRules.Pressing(d, midnight.ToUnixTimeMilliseconds()));
        Assert.False(DesireRules.Fades(d, intrinsic: false, midnight.AddHours(35)));
    }

    [Fact]
    public void ASetDay_IsKnown_ButNeverPresses()
    {
        var d = PromiseRules.Make(Pieter, true, "thursday yes. tell sienna i'm coming", "Thursday?", PromiseRules.SetDay, Sat);

        Assert.Null(d.DueAt);
        Assert.False(DesireRules.Pressing(d, Sat.AddDays(3).ToUnixTimeMilliseconds()));
        Assert.True(DesireRules.Fades(d, intrinsic: false, Sat.AddDays(8)));
    }

    [Fact]
    public void ALapse_LetsDownOnlyWhatWasDue()
    {
        var lapsedSoon = Justins();
        var lapsedSetDay = PromiseRules.Make(Pieter, true, "thursday", null, PromiseRules.SetDay, Sat);
        var later = Sat.AddDays(9).ToUnixTimeMilliseconds();

        Assert.True(PromiseRules.LetDown(lapsedSoon, later));
        Assert.False(PromiseRules.LetDown(lapsedSetDay, later));
        Assert.False(PromiseRules.LetDown(Justins(), Sat.ToUnixTimeMilliseconds()));
    }

    [Fact]
    public void SayingItAgain_RestatesTheOpenOne_KeepingTheFirstWords()
    {
        var open = new List<Desire> { Justins() };

        var restated = PromiseRules.Restate(open, PromiseRules.Make(Pieter, false, "Tot morgen, Pieter. Ik laat het niet liggen.", "Goed, tot morgen.", PromiseRules.Tomorrow, Sat.AddHours(11)),
            Sat.AddHours(11));

        Assert.True(restated);
        var d = Assert.Single(open);
        Assert.Equal(1, d.Again);
        Assert.Contains("I'll write properly tomorrow.", d.Text);
        Assert.Contains("Meridiaan", d.Text);
    }

    [Fact]
    public void SayingSomethingNewToTheSamePerson_KeepsTheLatestWordsToo()
    {
        var open = new List<Desire> { Justins() };

        PromiseRules.Restate(open, PromiseRules.Make(Pieter, false, "Ik stel die vraag aan de CDU zodra ik aan het bureau zit.", "Vraag het hem.", PromiseRules.Soon, Sat.AddHours(1)),
            Sat.AddHours(1));

        var d = Assert.Single(open);
        Assert.StartsWith("\"I'll write properly tomorrow.\"", d.Text);
        Assert.Contains("aan het bureau", d.Later);
        Assert.Contains("aan het bureau", PromiseRules.Words(d));
        Assert.Contains("aan het bureau", PromiseRules.Latest(d));
        Assert.Contains("aan het bureau", Assert.Single(PromiseRules.Owed(open, _ => "Pieter", Sat.AddHours(2))).Text);
        Assert.Contains("aan het bureau", DesireRules.Toward("Reply to Pieter", d));
    }

    [Fact]
    public void SayingTheSameAgain_AddsNoLaterWords()
    {
        var open = new List<Desire> { Justins() };

        PromiseRules.Restate(open, Justins(at: Sat.AddHours(1)), Sat.AddHours(1));

        Assert.Null(Assert.Single(open).Later);
    }

    [Fact]
    public void APromiseForWork_IsKeptWhereTheWorldShowsIt_NotSettledOffStage_WhileItWaits()
    {
        var d = PromiseRules.Make(Pieter, false, "I'll ask the CDU at my desk.", null, PromiseRules.Soon, Sat, at: PromiseRules.AtWork);
        var later = Sat.AddHours(5).ToUnixTimeMilliseconds();

        Assert.Equal(PromiseRules.AtWork, d.At);
        Assert.True(PromiseRules.Waits(d));
        Assert.False(PromiseRules.OffStageDue(d, later));
        Assert.True(PromiseRules.OffStageDue(Justins(), later));
    }

    [Fact]
    public void APromiseForWork_PutOffTwice_IsSettledOffStage_ByTheFirstDeadline()
    {
        var d = PromiseRules.Make(Pieter, false, "Ik lees de clausule hier aan de koffiebar voor.", null, PromiseRules.Soon, Sat, at: PromiseRules.AtWork);
        var open = new List<Desire> { d };
        var later = Sat.AddHours(5).ToUnixTimeMilliseconds();

        PromiseRules.Restate(open, PromiseRules.Make(Pieter, false, "Ik begin nu aan de eerste regel.", null, PromiseRules.Soon, Sat.AddHours(1), at: PromiseRules.AtWork), Sat.AddHours(1));
        Assert.False(PromiseRules.OffStageDue(d, later));

        PromiseRules.Restate(open, PromiseRules.Make(Pieter, false, "Ik ga het niet langer uitstellen.", null, PromiseRules.Soon, Sat.AddHours(2), at: PromiseRules.AtWork), Sat.AddHours(2));
        Assert.False(PromiseRules.Waits(d));
        Assert.False(PromiseRules.OffStageDue(d, Sat.AddHours(3).ToUnixTimeMilliseconds()));
        Assert.True(PromiseRules.OffStageDue(d, later));
    }

    [Fact]
    public void ComingOver_HasNoPlaceToDoItAt()
    {
        Assert.Null(PromiseRules.Make(Pieter, true, "on my way", null, PromiseRules.Soon, Sat, at: PromiseRules.AtWork).At);
        Assert.Null(PromiseRules.Make(Pieter, false, "I'll send it", null, PromiseRules.Soon, Sat, at: PromiseRules.Anywhere).At);
    }

    [Fact]
    public void SayingWhereLater_GivesTheOpenOneItsPlace()
    {
        var open = new List<Desire> { Justins() };

        PromiseRules.Restate(open, PromiseRules.Make(Pieter, false, "Ik doe het morgen op kantoor.", null, PromiseRules.Soon, Sat.AddHours(1), at: PromiseRules.AtWork), Sat.AddHours(1));

        var d = Assert.Single(open);
        Assert.Equal(PromiseRules.AtWork, d.At);
        Assert.True(PromiseRules.Waits(d));
        Assert.False(PromiseRules.OffStageDue(d, Sat.AddHours(5).ToUnixTimeMilliseconds()));
    }

    [Fact]
    public void Owed_APromiseForWork_SaysSo_AndLeadsOnceTheyreThere()
    {
        var d = PromiseRules.Make(Pieter, false, "I'll ask the CDU at my desk.", null, PromiseRules.Soon, Sat, at: PromiseRules.AtWork);

        var away = Assert.Single(PromiseRules.Owed(new[] { d }, _ => "Pieter", Sat.AddHours(1)));
        var there = Assert.Single(PromiseRules.Owed(new[] { d }, _ => "Pieter", Sat.AddHours(1), PromiseRules.AtWork));

        Assert.Contains("for when you're at work", away.Text);
        Assert.Contains("you said you'd do it at work, and you're there now", there.Text);
        Assert.True(there.DueAt < away.DueAt);
    }

    [Fact]
    public void AtTheDesk_ThePromiseMadeForTheDesk_IsInWhatYouOwe_PastOlderOnes()
    {
        var thursday = new DateTimeOffset(2026, 12, 10, 19, 41, 0, TimeSpan.Zero);
        var medevortius = Guid.NewGuid();
        var desires = Enumerable.Range(0, 5)
            .Select(i => PromiseRules.Make(Guid.NewGuid(), false, $"I'll get back to you {i}", null, PromiseRules.Soon, thursday.AddHours(-6 + i)))
            .ToList();
        desires.Add(PromiseRules.Make(medevortius, false, "Wat bedoel je precies met geschreven?", null, PromiseRules.Soon, thursday, answer: true));
        PromiseRules.Restate(desires, PromiseRules.Make(medevortius, false, "Goed, ik stel die vraag aan de CDU zodra ik aan het bureau zit.", null, PromiseRules.Soon,
            thursday.AddMinutes(77), answer: true, at: PromiseRules.AtWork), thursday.AddMinutes(77));
        var friday = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

        string Owe(string? here) => PartyTown.World.Work.ResponsibilityRules.Render("Your shift at The Works runs until 17:00.",
            PromiseRules.Owed(desires, id => id == medevortius ? "Medevortius" : "Pieter", friday, here));

        Assert.Contains("aan het bureau", Owe(PromiseRules.AtWork));
        Assert.DoesNotContain("aan het bureau", Owe(null));
    }

    [Fact]
    public void ComingOver_AndDoingSomething_AreSeparatePromises()
    {
        Assert.False(PromiseRules.Restate(new List<Desire> { Justins() }, Justins(coming: true), Sat));
    }

    [Fact]
    public void ALapsedOrSettledOne_IsNotRestated()
    {
        var lapsed = new List<Desire> { Justins() };
        var kept = Justins();
        kept.Status = DesireStatus.Fulfilled;

        Assert.False(PromiseRules.Restate(lapsed, Justins(at: Sat.AddDays(2)), Sat.AddDays(2)));
        Assert.False(PromiseRules.Restate(new List<Desire> { kept }, Justins(), Sat));
    }

    [Fact]
    public void Promises_AreOwed_NotWanted_SoTheyStayOutOfWhatYouWant()
    {
        var want = new Desire { Text = "get your sourdough right", Kind = DesireKind.Being, Since = Sat.ToUnixTimeMilliseconds() };
        var desires = new[] { want, Justins() };

        Assert.Equal(new[] { want }, DesireRules.OnMind(desires));
        Assert.DoesNotContain("write properly", DesireRules.Render(desires));
        Assert.Single(PromiseRules.Owed(desires, _ => "Pieter", Sat.AddHours(1)));
    }

    [Fact]
    public void Owed_ReadsAsAFact_WithWhatTheyWereAsked()
    {
        var d = Justins();
        d.Again = 2;

        var line = Assert.Single(PromiseRules.Owed(new[] { d }, _ => "Pieter", Sat.AddHours(1))).Text;

        Assert.Contains("You told Pieter \"I'll write properly tomorrow.\"", line);
        Assert.Contains("Meridiaan", line);
        Assert.Contains("said again 2 times", line);
    }

    [Fact]
    public void Owed_LeavesOutWhatsSettledOrLapsed()
    {
        var kept = Justins();
        kept.Status = DesireStatus.Fulfilled;

        Assert.Empty(PromiseRules.Owed(new[] { kept }, _ => "Pieter", Sat));
        Assert.Empty(PromiseRules.Owed(new[] { Justins() }, _ => "Pieter", Sat.AddDays(2)));
    }

    [Fact]
    public void Heard_IsReadOffThePromisersOwnDesires_ForThatHolderOnly()
    {
        var toSomeoneElse = PromiseRules.Make(Guid.NewGuid(), false, "I'll send it", null, PromiseRules.Soon, Sat);

        var line = Assert.Single(PromiseRules.Heard(new[] { Justins(), toSomeoneElse }, Pieter, "Justin", Sat.AddHours(10)));

        Assert.StartsWith("Justin told you \"I'll write properly tomorrow.\"", line);
    }

    [Fact]
    public void ADuePromise_IsAlwaysInTheHandles_PastTheTwoWantsOnTheMind()
    {
        var chat = Guid.NewGuid();
        var place = Guid.NewGuid();
        var anne = Guid.NewGuid();
        var wants = Enumerable.Range(0, 3).Select(i => new Desire
        {
            Text = $"want {i}", Kind = DesireKind.Being, TargetId = Guid.NewGuid(), Since = Sat.AddMinutes(i).ToUnixTimeMilliseconds(),
        });
        var desires = wants.Concat(new[]
        {
            Justins(),
            PromiseRules.Make(anne, true, "Ik kom er zo aan", null, PromiseRules.Soon, Sat),
            PromiseRules.Make(Guid.NewGuid(), true, "thursday", null, PromiseRules.SetDay, Sat),
        }).ToList();

        var handles = DesireRules.People(desires, Array.Empty<(Guid, string)>(), Sat.ToUnixTimeMilliseconds(),
            id => id == Pieter ? chat : null, id => id == anne ? place : Guid.NewGuid());

        Assert.Equal(DesireSource.Promise, handles[Pieter].Source);
        Assert.Equal(DesireSource.Promise, handles[chat].Source);
        Assert.Equal(DesireSource.Promise, handles[anne].Source);
        Assert.Equal(DesireSource.Promise, handles[place].Source);
        Assert.Equal(6, handles.Count);
    }

    [Fact]
    public void APromise_ReadsBeforeAWant_ForTheSamePerson()
    {
        var want = new Desire { Text = "his respect", Kind = DesireKind.Being, TargetId = Pieter, Since = Sat.ToUnixTimeMilliseconds() };

        var handles = DesireRules.People(new[] { want, Justins() }, Array.Empty<(Guid, string)>(), Sat.ToUnixTimeMilliseconds());

        Assert.StartsWith("Reply to Pieter (you said you would: \"I'll write properly tomorrow.\"", DesireRules.Toward("Reply to Pieter", handles[Pieter]));
    }

    [Fact]
    public void Addressee_InARoom_IsWhoTheyWereAnswering()
    {
        var henkie = Guid.NewGuid();
        var lines = new List<ChatMessage>
        {
            new() { SenderId = henkie, Content = "kom je nu?" },
            new() { SenderId = Narrator.PersonaId, Content = "[Happening]" },
            new() { SenderId = Pieter, Content = "ik kom eraan" },
        };

        Assert.Equal(henkie, PromiseRules.Addressee(lines, Pieter));
        Assert.Null(PromiseRules.Addressee(lines.Take(1).ToList(), henkie));
    }

    [Fact]
    public void Arrived_MeansStandingInTheSamePlace()
    {
        var cafe = Guid.NewGuid();
        Assert.True(PromiseRules.Arrived(new Body { PlaceId = cafe }, new Body { PlaceId = cafe }));
        Assert.False(PromiseRules.Arrived(new Body { PlaceId = Guid.NewGuid(), DestPlaceId = cafe }, new Body { PlaceId = cafe }));
        Assert.False(PromiseRules.Arrived(null, new Body { PlaceId = cafe }));
    }

    [Fact]
    public void Questions_AskKeptOrOffForEachOpenOne_AndTheMeetupsDayAndHome()
    {
        var questions = PromiseRules.Questions("Justin", "Pieter", new[] { Justins() }, Sat);

        Assert.Contains("promise", questions.Keys);
        Assert.Contains("kept0", questions.Keys);
        Assert.Contains("off0", questions.Keys);
        var day = Assert.IsType<ChoiceQuestion>(questions["day"]);
        Assert.Equal(7, day.Options.Count);
        Assert.Equal("Thursday 12 November", day.Options["2026-11-12"]);
        Assert.Contains("where", questions.Keys);
        Assert.Equal(new[] { PromiseRules.AtWork, PromiseRules.AtHome, PromiseRules.Anywhere }, Assert.IsType<ChoiceQuestion>(questions["at"]).Options.Keys);
        Assert.Equal(new[] { PromiseRules.Come, PromiseRules.Answer, PromiseRules.Do }, Assert.IsType<ChoiceQuestion>(questions["kind"]).Options.Keys);
    }

    [Fact]
    public void Meetup_NeedsASureDayAndAHome_PartOfDayDefaultsToTheEvening()
    {
        var thursday = ("2026-11-12", 0.8);
        var home = (PromiseRules.OtherHome, 0.7);

        var plan = PromiseRules.Meetup(thursday, (PromiseRules.Morning, 0.3), home, Sat);

        Assert.NotNull(plan);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 19, 0, 0, TimeSpan.FromHours(1)).ToUnixTimeMilliseconds(), plan.Value.StartsAt);
        Assert.Equal(PromiseRules.OtherHome, plan.Value.Where);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(1)).ToUnixTimeMilliseconds(),
            PromiseRules.Meetup(thursday, (PromiseRules.Morning, 0.9), home, Sat)!.Value.StartsAt);
        Assert.Null(PromiseRules.Meetup(("2026-11-12", 0.4), (PromiseRules.Evening, 1), home, Sat));
        Assert.Null(PromiseRules.Meetup(thursday, (PromiseRules.Evening, 1), (PromiseRules.Elsewhere, 0.9), Sat));
        Assert.Null(PromiseRules.Meetup(thursday, (PromiseRules.Evening, 1), (PromiseRules.TheirHome, 0.4), Sat));
    }

    [Fact]
    public void Already_FindsThePlannedGatheringBothGoTo_WithinADay()
    {
        var (anne, denise) = (Guid.NewGuid(), Guid.NewGuid());
        var at = Sat.AddDays(5).ToUnixTimeMilliseconds();
        var supper = new Gathering { HostId = anne, AttendeeIds = new List<Guid> { anne, denise }, StartsAt = at, Status = GatheringStatus.Planned };

        Assert.Same(supper, PromiseRules.Already(new[] { supper }, denise, anne, at + (long)TimeSpan.FromHours(20).TotalMilliseconds));
        Assert.Null(PromiseRules.Already(new[] { supper }, denise, anne, at + (long)TimeSpan.FromDays(2).TotalMilliseconds));
        Assert.Null(PromiseRules.Already(new[] { supper }, denise, Guid.NewGuid(), at));
    }

    [Fact]
    public void TiesRender_SaysWhatTheyToldYou()
    {
        var text = Ties.Render(new[] { new Acquaintance("Denise", new Tie { Exchanges = 12, LastAt = Sat.ToUnixTimeMilliseconds() }, Promised: new[] { "Denise told you \"thursday yes\" 10 h ago" }) }, Sat);

        Assert.Contains("Denise told you \"thursday yes\"", text);
    }
}

public class InitiativeHandleTest
{
    private static LifeContext Ctx(IReadOnlyDictionary<Guid, Desire>? wanted)
    {
        var self = new CastMember { Id = Guid.NewGuid(), Name = "Justin" };
        return new LifeContext(Guid.Empty, self, new List<CastMember> { self }, new List<ChatGroupInfo>(), new List<WorldActivity>(),
            DateTimeOffset.UtcNow, new Dictionary<Guid, AttentionLook>(), wanted);
    }

    [Fact]
    public void Owes_IsAPromiseInTheHandle_NotAWant()
    {
        var (pieter, anne) = (Guid.NewGuid(), Guid.NewGuid());
        var ctx = Ctx(new Dictionary<Guid, Desire>
        {
            [pieter] = PromiseRules.Make(pieter, false, "I'll write properly tomorrow.", null, PromiseRules.Soon, DateTimeOffset.UtcNow),
            [anne] = new Desire { Text = "her approval", Kind = DesireKind.Being, TargetId = anne },
        });

        Assert.True(ctx.Owes(pieter));
        Assert.False(ctx.Owes(anne));
        Assert.NotNull(ctx.WantAbout(anne));
    }

    [Fact]
    public void NothingOwedOrWanted_LeavesTheLabel()
    {
        var ctx = Ctx(null);
        var a = new Affordance("messenger", "Reply to Pieter", 0, Guid.NewGuid(), "reply");

        Assert.Null(ctx.WantAbout(a.TargetId));
        Assert.False(ctx.Owes(a.TargetId));
        Assert.Equal("Reply to Pieter", DesireRules.Toward(a.Label, ctx.WantAbout(a.TargetId)));
    }

    [Fact]
    public void APromiseDue_OutlastsSettling()
    {
        var go = new Affordance("places", "Go to the Café", 1, Guid.NewGuid(), "go");

        Assert.Equal(2, Settling.Penalty(go, TimeSpan.FromMinutes(2)));
        Assert.Equal(0, Settling.Penalty(go, TimeSpan.FromMinutes(2), promised: true));
    }

    [Fact]
    public void ASettledChat_IsNotChased_UnlessYouOweThem()
    {
        Assert.True(MessengerManners.Chase(settled: false, owed: false));
        Assert.False(MessengerManners.Chase(settled: true, owed: false));
        Assert.True(MessengerManners.Chase(settled: true, owed: true));
    }

    [Fact]
    public void BoardThread_RunsItsCourse_OnRepeatsNotOnTopic()
    {
        Assert.True(Thermostat.RunItsCourse(new ThermostatRead(0, 0, 0.7, 0, true)));
        Assert.True(Thermostat.RunItsCourse(new ThermostatRead(0, 0, 0, 0, true, Reconfirming: 0.65)));
        Assert.False(Thermostat.RunItsCourse(new ThermostatRead(0, 0.9, 0.2, 0, true)));
    }

    [Fact]
    public void Diary_RestingIsNothingToWriteAbout()
    {
        var entry = 1000L;
        var night = Enumerable.Range(1, 6).Select(i => new WorldActivity { App = "life", Action = "rest", Ts = entry + i }).ToList();

        Assert.Equal(0, DiaryApp.Lived(night, entry));
        night.Add(new WorldActivity { App = "board", Action = "post", Ts = entry + 10 });
        night.Add(new WorldActivity { App = "board", Action = PersonaLifeGrain.LookAction, Ts = entry + 11 });
        Assert.Equal(1, DiaryApp.Lived(night, entry));
        night.Add(new WorldActivity { App = "diary", Action = "diary", Ts = entry + 12 });
        Assert.Equal(1, DiaryApp.Lived(night, entry));
    }

    [Fact]
    public void Diary_WrittenDownIsPutDown_UntilSomethingIsLived()
    {
        var now = new DateTimeOffset(2026, 11, 10, 0, 12, 0, TimeSpan.Zero);
        var entry = now.AddMinutes(-20).ToUnixTimeMilliseconds();

        Assert.True(DiaryApp.Due(0, null, now));
        Assert.False(DiaryApp.Due(0, entry, now));
        Assert.False(DiaryApp.Due(DiaryApp.Worth - 1, entry, now));
        Assert.True(DiaryApp.Due(DiaryApp.Worth, entry, now));
        Assert.True(DiaryApp.Due(0, now.Add(-DiaryApp.Anyway).ToUnixTimeMilliseconds(), now));
    }

    [Fact]
    public void Sleep_ADayWrittenAfterMidnight_StillLeavesANight()
    {
        var (bed, wake) = Sleep.Window(Guid.Empty, firstBeat: 3 * 60, lastBeat: 4 * 60 + 30);

        Assert.Equal(Sleep.EarliestWake, wake);
        Assert.True(Sleep.IsNight(4 * 60, bed, wake), $"bed {bed} wake {wake}");
        Assert.False(Sleep.IsNight(12 * 60, bed, wake));
    }
}

public class HappeningsTest
{
    private static readonly DateTimeOffset Now = new(2026, 11, 8, 9, 30, 0, TimeSpan.Zero);

    private static (List<Place> Places, Place Cafe, Place Centre, Place Zuid) World()
    {
        var cafe = new Place { Id = Guid.NewGuid(), Name = "the Café", Kind = PlaceKinds.Public, DistrictId = Districts.Centre, Purpose = "where people get coffee" };
        var centre = new Place { Id = Guid.NewGuid(), Name = "the city centre", At = "in", Kind = PlaceKinds.Public, DistrictId = Districts.Centre };
        var zuid = new Place { Id = Guid.NewGuid(), Name = "the office", Kind = PlaceKinds.Public, DistrictId = "zuid" };
        return (new List<Place> { cafe, centre, zuid }, cafe, centre, zuid);
    }

    private static WorldActivity At(Guid? place, DateTimeOffset when)
        => new() { PersonaId = Narrator.PersonaId, App = "world", Action = "happening", Summary = "A gull steals a mackerel off the counter.", TargetId = place, Ts = when.ToUnixTimeMilliseconds() };

    [Fact]
    public void Relate_Here_Nearby_Away_Anywhere()
    {
        var (places, cafe, centre, zuid) = World();
        var gull = At(cafe.Id, Now.AddMinutes(-5));

        Assert.Equal(HappeningNear.Here, HappeningRules.Relate(gull, new Body { PlaceId = cafe.Id }, places, Guid.NewGuid()).Near);
        Assert.Equal(HappeningNear.Nearby, HappeningRules.Relate(gull, new Body { PlaceId = centre.Id }, places, Guid.NewGuid()).Near);
        Assert.Equal(HappeningNear.Away, HappeningRules.Relate(gull, new Body { PlaceId = zuid.Id }, places, Guid.NewGuid()).Near);
        Assert.Equal(HappeningNear.Anywhere, HappeningRules.Relate(At(null, Now), new Body { PlaceId = cafe.Id }, places, Guid.NewGuid()).Near);
    }

    [Fact]
    public void Line_SaysWhereItWasFromHere()
    {
        var (places, cafe, _, _) = World();
        var h = HappeningRules.Relate(At(cafe.Id, Now.AddMinutes(-5)), new Body { PlaceId = cafe.Id }, places, Guid.NewGuid());

        Assert.Equal("- 5 min ago, right here at the Café: A gull steals a mackerel off the counter.", HappeningRules.Line(h, Now));
    }

    [Fact]
    public void PickPlace_IsPublic_AndLeansToWherePeopleAre()
    {
        var (places, cafe, _, _) = World();
        places.Add(new Place { Id = Guid.NewGuid(), Name = "Anne's", Kind = PlaceKinds.Home });
        places.Add(new Place { Id = Guid.NewGuid(), Name = "the old mill", Kind = PlaceKinds.Public, Dormant = true });
        var bodies = Enumerable.Range(0, 5).Select(_ => new Body { ParticipantId = Guid.NewGuid(), PlaceId = cafe.Id }).ToList();
        var random = new Random(7);

        var picks = Enumerable.Range(0, 400).Select(_ => HappeningRules.PickPlace(places, bodies, random)!).ToList();

        Assert.All(picks, p => Assert.Equal(PlaceKinds.Public, p.Kind));
        Assert.DoesNotContain(picks, p => p.Dormant);
        Assert.True(picks.Count(p => p.Id == cafe.Id) > 200);
    }

    [Fact]
    public void Kind_IsPickedForTheNarrator_NeverOneOfTheLastFew()
    {
        var random = new Random(5);
        var lately = new Queue<int>();
        for (var i = 0; i < 200; i++)
        {
            var kind = HappeningRules.PickKind(lately, random);
            Assert.DoesNotContain(kind, lately);
            lately.Enqueue(kind);
            if (lately.Count > HappeningRules.KindMemory) lately.Dequeue();
        }
        Assert.InRange(HappeningRules.PickKind(Enumerable.Range(0, HappeningRules.Kinds.Length).ToList(), random), 0, HappeningRules.Kinds.Length - 1);
    }

    [Fact]
    public void Brief_NamesTheKind_TheStake_AndWhoIsThere()
    {
        var (_, cafe, _, _) = World();
        var brief = HappeningRules.Brief(HappeningRules.Setting(cafe, new[] { Districts.Seed() }), HappeningRules.Kinds[1], HappeningRules.Seen(2), "{}");

        Assert.Contains("at the Café", brief);
        Assert.Contains("This time: a stranger comes through", brief);
        Assert.Contains("It has to matter to whoever is there", brief);
        Assert.Contains("People are there right now", brief);
        Assert.Contains("What the people who live here do about it is theirs", brief);
        Assert.Contains("will find", HappeningRules.Seen(0));
        Assert.DoesNotContain("2", HappeningRules.Seen(2));
    }

    [Fact]
    public void TheNarrator_KnowsNightFromDay_AndWaitsWhenNobodyIsUp()
    {
        Assert.Contains("dark outside", HappeningRules.DayPart(new DateTimeOffset(2026, 11, 10, 0, 29, 0, TimeSpan.Zero)));
        Assert.Equal("afternoon", HappeningRules.DayPart(new DateTimeOffset(2026, 11, 10, 15, 9, 0, TimeSpan.Zero)));

        var asleep = new Body { ParticipantId = Guid.NewGuid(), Asleep = true };
        var idle = new Body { ParticipantId = Guid.NewGuid(), IsHuman = true, Activity = PlacesGrain.Dozing };
        Assert.False(HappeningRules.AnyoneUp(new[] { asleep, idle }));
        Assert.True(HappeningRules.AnyoneUp(new[] { asleep, idle, new Body { ParticipantId = Guid.NewGuid() } }));
    }

    [Fact]
    public void Setting_NamesARealPlace_AndForbidsInventedStreets()
    {
        var (_, cafe, _, _) = World();
        var setting = HappeningRules.Setting(cafe, new[] { Districts.Seed() });

        Assert.StartsWith("at the Café, in the centre (where people get coffee)", setting);
        Assert.Contains("don't invent street", setting);
    }

    [Fact]
    public void Around_IsThePlaceAndItsDistrict_WitnessesAreThoseAwakeThere()
    {
        var (places, cafe, centre, zuid) = World();
        var here = new Body { ParticipantId = Guid.NewGuid(), PlaceId = cafe.Id };
        var asleep = new Body { ParticipantId = Guid.NewGuid(), PlaceId = cafe.Id, Asleep = true };
        var near = new Body { ParticipantId = Guid.NewGuid(), PlaceId = centre.Id };
        var far = new Body { ParticipantId = Guid.NewGuid(), PlaceId = zuid.Id };
        var bodies = new[] { here, asleep, near, far };

        Assert.Equal(new[] { here.ParticipantId }, HappeningRules.Witnesses(bodies, cafe.Id));
        Assert.DoesNotContain(far.ParticipantId, HappeningRules.Around(places, bodies, cafe.Id));
        Assert.Contains(near.ParticipantId, HappeningRules.Around(places, bodies, cafe.Id));
    }

    [Fact]
    public void Witnessed_IsFresh_UntilThatChannelIsUsed()
    {
        var (places, cafe, _, _) = World();
        var h = HappeningRules.Relate(At(cafe.Id, Now.AddMinutes(-5)), new Body { PlaceId = cafe.Id }, places, Guid.NewGuid());
        var stale = h with { Ts = Now.AddHours(-2).ToUnixTimeMilliseconds() };
        var said = new WorldActivity { App = "places", Action = "say", Ts = Now.AddMinutes(-1).ToUnixTimeMilliseconds() };

        Assert.Equal(h, HappeningRules.Witnessed(new[] { h }, Array.Empty<WorldActivity>(), "places", "say", Now));
        Assert.Null(HappeningRules.Witnessed(new[] { stale }, Array.Empty<WorldActivity>(), "places", "say", Now));
        Assert.Null(HappeningRules.Witnessed(new[] { h }, new[] { said }, "places", "say", Now));
        Assert.Equal(h, HappeningRules.Witnessed(new[] { h }, new[] { said }, "board", "post", Now));
    }

    [Fact]
    public void Hooks_CarryTheHappening()
    {
        Assert.Equal("Say something to Anne about what just happened here (a gull)", Hooks.Saw("Anne", "a gull"));
        Assert.StartsWith("Post on Partyboard about what just happened at the Café", Hooks.PostAbout("at the Café", "a gull"));
    }
}
