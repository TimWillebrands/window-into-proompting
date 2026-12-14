using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BackendTest.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Orleans.Hosting;
using Orleans.TestingHost;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Apps;

namespace BackendTest;

[Collection(nameof(WorldLifeTest.ScriptedLlm))]
public partial class WorldLifeTest : IClassFixture<WorldLifeTest.Fixture>
{
    private readonly Fixture _fx;

    public WorldLifeTest(Fixture fx) => _fx = fx;

    [Fact]
    public async Task LifeTurn_ChoosingBoardPost_WritesThreadAuthoredByPersona()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        ScriptedLlm.ChooseOptionContaining = "Write a new post";

        var activity = await _fx.GrainFactory
            .GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, denise)).LiveAsync(null);

        Assert.Equal("board", activity.App);
        Assert.Equal("post", activity.Action);
        var threads = await _fx.GrainFactory.GetGrain<IBoardGrain>(partyId).GetThreadsAsync();
        var thread = Assert.Single(threads);
        Assert.Equal(denise, thread.AuthorId);
        Assert.Equal("Scripted post", thread.Body);
        Assert.Equal("Scripted post", thread.Title);
    }

    [Fact]
    public async Task LifeTurn_AnOptionTheyKnowHowToDo_SaysSo_AndOnlyTheVoiceGetsTheHow()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        await _fx.GrainFactory.GetGrain<PartyTown.World.Skills.ISkillsGrain>(WorldKeys.Life(partyId, denise)).AddAsync(new PartyTown.World.Skills.Skill
        {
            Name = "writing short posts", How = "You cut the first sentence and keep the second.", Cues = new List<string> { "post" },
            Practice = 12, PractisedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
        ScriptedLlm.ChooseOptionContaining = "(you know how: writing short posts)";

        var activity = await _fx.GrainFactory
            .GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, denise)).LiveAsync(null);

        Assert.Equal("post", activity.Action);
        var voiced = Assert.Single(ScriptedLlm.Prompts, p => p.Contains("You cut the first sentence"));
        Assert.Contains("- Writing short posts (practised): You cut the first sentence", voiced);
        Assert.Contains("# What you've decided", voiced);
    }

    [Fact]
    public async Task LifeTurn_BoardPostThatIsOnlyANoteAboutWriting_Fizzles_AndPublishesNothing()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        ScriptedLlm.ChooseOptionContaining = "Write a new post";
        ScriptedLlm.Post = "Post something light, in English, under 40 words. Avoid stale words.";
        try
        {
            var activity = await _fx.GrainFactory
                .GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, denise)).LiveAsync(null);

            Assert.Equal("fizzle", activity.Action);
            Assert.Empty(await _fx.GrainFactory.GetGrain<IBoardGrain>(partyId).GetThreadsAsync());
        }
        finally { ScriptedLlm.Post = "Scripted post"; }
    }

    [Fact]
    public async Task LifeTurn_ChoosingPlan_SchedulesGatheringHostedByPersona()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync(withRoom: true);
        ScriptedLlm.ChooseOptionContaining = "Plan to meet people";
        var day = await _fx.GrainFactory.GetGrain<PartyTown.World.Self.IPersonaSelfGrain>(WorldKeys.Life(partyId, denise)).GetDayWindowAsync();
        var (bed, wake) = PartyTown.World.Places.Sleep.Window(denise, day.FirstBeatMinute, day.LastBeatMinute);
        var local = DateTimeOffset.Now;
        if (!GatheringRules.MayPlan(local.Hour * 60 + local.Minute, bed, wake)) return;

        var activity = await _fx.GrainFactory
            .GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, denise)).LiveAsync(null);

        Assert.Equal("plan", activity.Action);
        var g = Assert.Single(await _fx.GrainFactory.GetGrain<ICalendarGrain>(partyId).GetGatheringsAsync());
        Assert.Equal(denise, g.HostId);
        Assert.Contains(denise, g.AttendeeIds);
        Assert.True(g.StartsAt > DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task DueGathering_StartsOnceAndOnlyWhenDue()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync(withRoom: true);
        var calendar = _fx.GrainFactory.GetGrain<ICalendarGrain>(partyId);
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await calendar.PlanAsync(denise, "Denise", "Soon", Guid.NewGuid(), "x", now + 60_000);
        var past = await calendar.PlanAsync(denise, "Denise", "Now", Guid.NewGuid(), "x", now - 1);

        var started = await calendar.StartDueAsync(now);
        var again = await calendar.StartDueAsync(now);

        Assert.Equal(past.Id, Assert.Single(started).Id);
        Assert.Empty(again);
    }

    [Fact]
    public async Task DuePlaceGathering_WalksAttendeesThere()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var places = _fx.GrainFactory.GetGrain<PartyTown.World.Places.IPlacesGrain>(partyId);
        var cafe = (await places.GetSnapshotAsync()).Places.Single(p => p.Name == "the Café");
        await _fx.GrainFactory.GetGrain<ICalendarGrain>(partyId)
            .PlanAsync(denise, "Denise", "Coffee", cafe.Id, cafe.Name, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 1);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        await clock.UpdateAsync(true, 5, 0);

        await clock.PulseAsync();

        var body = (await places.GetSnapshotAsync()).Bodies.Single(b => b.ParticipantId == denise);
        Assert.True(body.DestPlaceId == cafe.Id || body.PlaceId == cafe.Id || body.Asleep);
        var started = await clock.GetActivitiesAsync(10, null);
        Assert.Contains(started, a => a.Action == "start" && a.Summary.Contains("at the Café"));
    }

    [Fact]
    public async Task LifeTurn_ChoosingZero_Rests()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        ScriptedLlm.ChooseOptionContaining = null;

        var activity = await _fx.GrainFactory
            .GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, denise)).LiveAsync(null);

        Assert.Equal("rest", activity.Action);
        Assert.Empty(await _fx.GrainFactory.GetGrain<IBoardGrain>(partyId).GetThreadsAsync());
    }

    [Fact]
    public async Task Player_IsCreatedOnceAndSurvivesAsUserDriven()
    {
        var (partyId, _) = await _fx.CreateWorldAsync();
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);

        var a = await clock.ClaimPlayerAsync("user_a", "Sparky");
        var again = await clock.ClaimPlayerAsync("user_a", "Renamed");
        var taken = await clock.ClaimPlayerAsync("user_b", "sparky");

        Assert.Equal(a, again);
        Assert.Null(taken);
        Assert.Equal(a, await clock.FindPlayerAsync("user_a"));
        var party = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetParty();
        Assert.Equal(DriverKind.User, party.Participants.Single(p => p.Id == a).Driver);
    }

    [Fact]
    public async Task TakingAPersona_MakesThemYoursOnce_AndOnlyIfNobodyConfidedInThem()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync(withRoom: true);
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var pieter = (await party.GetParty()).Participants.Single(p => p.Name == "Pieter").Id;
        var sparky = (await clock.ClaimPlayerAsync("user_b", "Sparky"))!.Value;
        await party.GetOrCreateDirectChatAsync(sparky, pieter);

        Assert.False(await clock.TakePersonaAsync("user_a", pieter));
        Assert.False(await clock.TakePersonaAsync("user_b", denise));
        Assert.True(await clock.TakePersonaAsync("user_a", denise));
        Assert.False(await clock.TakePersonaAsync("user_c", denise));

        Assert.Equal(denise, await clock.FindPlayerAsync("user_a"));
        var info = await party.GetParty();
        Assert.Equal(DriverKind.User, info.Participants.Single(p => p.Id == denise).Driver);
        Assert.Empty(await Takeover.FreeAsync(_fx.GrainFactory, info.Participants, await clock.GetClaimedAsync(), await party.GetChatGroups()));
        Assert.Equal("You are Denise.", await _fx.Auto.SheetAsync(denise));
    }

    [Fact]
    public async Task PlayerOnAuto_LivesLikeAPersona_AndComesBackUnchanged()
    {
        var (partyId, _) = await _fx.CreateWorldAsync();
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var places = _fx.GrainFactory.GetGrain<PartyTown.World.Places.IPlacesGrain>(partyId);
        var player = (await clock.ClaimPlayerAsync("user_a", "Sparky"))!.Value;
        var auto = _fx.Auto;
        await places.GetSnapshotAsync();
        await places.SetAppearanceAsync(player, new Dictionary<string, string?> { ["hair"] = "red" });
        await places.SetIdleAsync(player, true);
        Assert.Null(await auto.SheetAsync(player));

        await auto.SetAsync(partyId, player, true, "make Denise laugh");

        Assert.True(await _fx.GrainFactory.IsOnAutoAsync(partyId, player));
        Assert.Equal(player, await clock.FindPlayerAsync("user_a"));
        var sheet = await auto.SheetAsync(player);
        Assert.Contains("Sparky", sheet);
        Assert.Equal("make Denise laugh", await auto.MissionAsync(partyId, player));
        Assert.Contains(player, await _fx.GrainFactory.HumansAsync(partyId));
        var body = (await places.GetSnapshotAsync()).Bodies.Single(b => b.ParticipantId == player);
        Assert.False(body.IsHuman);
        Assert.Null(body.Activity);
        Assert.Equal("red", body.Appearance!.Hair);
        Assert.True(body.Appearance.Kept);
        Assert.False((await _fx.GrainFactory.GetGrain<PartyTown.World.Work.IOccupationGrain>(WorldKeys.Life(partyId, player)).GetAsync()).Seeded);

        ScriptedLlm.ChooseOptionContaining = "Write a new post";
        var turn = await _fx.GrainFactory.GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, player)).LiveAsync(null);
        Assert.Equal("post", turn.Action);
        Assert.Equal(player, Assert.Single(await _fx.GrainFactory.GetGrain<IBoardGrain>(partyId).GetThreadsAsync()).AuthorId);
        Assert.Contains(ScriptedLlm.Prompts, p => p.Contains("Make Denise laugh."));

        await auto.SetAsync(partyId, player, false, null);

        Assert.False(await _fx.GrainFactory.IsOnAutoAsync(partyId, player));
        Assert.Equal(DriverKind.User, (await party.GetParty()).Participants.Single(p => p.Id == player).Driver);
        Assert.True((await places.GetSnapshotAsync()).Bodies.Single(b => b.ParticipantId == player).IsHuman);
        Assert.Equal(sheet, await auto.SheetAsync(player));
        Assert.Null(await auto.MissionAsync(partyId, player));
    }

    [Fact]
    public async Task PlayerOnAuto_SheetComesFromPublicTrace_NotDms()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var player = (await clock.ClaimPlayerAsync("user_a", "Sparky"))!.Value;
        await _fx.GrainFactory.GetGrain<IBoardGrain>(partyId).CreateThreadAsync(player, "Sparky", "I love sourdough");
        var dm = await party.GetOrCreateDirectChatAsync(player, denise);
        await _fx.GrainFactory.GetGrain<IChatGroupGrain>(dm.Id).SendNewMessageAsync(player, "my secret", null, null);

        var evidence = await _fx.Auto.EvidenceAsync(partyId, player, "Sparky");
        await _fx.Auto.SetAsync(partyId, player, true, null);

        Assert.Contains("sourdough", evidence);
        Assert.DoesNotContain("my secret", evidence);
        Assert.Contains("Sparky", await _fx.Auto.SheetAsync(player));
    }

    [Fact]
    public async Task Mission_NewOneReplacesTheOld_BlankClearsIt()
    {
        var (partyId, _) = await _fx.CreateWorldAsync();
        var player = (await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).ClaimPlayerAsync("user_a", "Sparky"))!.Value;

        await _fx.Auto.SetAsync(partyId, player, true, "find a job");
        await _fx.Auto.SetAsync(partyId, player, true, "find a job");
        await _fx.Auto.SetAsync(partyId, player, true, "learn to bake");

        Assert.Equal("learn to bake", await _fx.Auto.MissionAsync(partyId, player));
        var acquired = (await _fx.GrainFactory.GetGrain<PartyTown.World.Desires.IDesiresGrain>(WorldKeys.Life(partyId, player)).GetAsync()).Acquired;
        Assert.Equal(2, acquired.Count);

        await _fx.Auto.SetAsync(partyId, player, true, " ");

        Assert.Null(await _fx.Auto.MissionAsync(partyId, player));
    }

    [Fact]
    public async Task RemovedPlayer_LeavesNoGatheringBehind()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var calendar = _fx.GrainFactory.GetGrain<ICalendarGrain>(partyId);
        var player = (await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).ClaimPlayerAsync("user_a", "Sparky"))!.Value;
        var at = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeMilliseconds();
        await calendar.PlanAsync(player, "Sparky", "Mine", Guid.NewGuid(), "x", at);
        var hers = await calendar.PlanAsync(denise, "Denise", "Hers", Guid.NewGuid(), "x", at);
        await calendar.RsvpAsync(hers.Id, player, true);

        Assert.True(await new PlayerRemoval(_fx.GrainFactory).RemoveAsync(partyId, player));

        var left = Assert.Single(await calendar.GetGatheringsAsync());
        Assert.Equal(hers.Id, left.Id);
        Assert.DoesNotContain(player, left.AttendeeIds);
    }

    [Fact]
    public async Task PlayerOnAuto_CanStillBeRemoved()
    {
        var (partyId, _) = await _fx.CreateWorldAsync();
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var player = (await clock.ClaimPlayerAsync("user_a", "Sparky"))!.Value;
        await _fx.Auto.SetAsync(partyId, player, true, null);

        Assert.True(await new PlayerRemoval(_fx.GrainFactory).RemoveAsync(partyId, player));

        Assert.Null(await clock.FindPlayerAsync("user_a"));
    }

    [Fact]
    public async Task RemovedPlayer_TakesTheirTraceAndCanMakeANewCharacter()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var clock = _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        var board = _fx.GrainFactory.GetGrain<IBoardGrain>(partyId);
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var places = _fx.GrainFactory.GetGrain<PartyTown.World.Places.IPlacesGrain>(partyId);
        var player = (await clock.ClaimPlayerAsync("user_a", "Sparky"))!.Value;

        var mine = await board.CreateThreadAsync(player, "Sparky", "mine");
        var hers = await board.CreateThreadAsync(denise, "Denise", "hers");
        await board.ReplyAsync(hers.Id, player, "Sparky", "my reply");
        await board.ReplyAsync(hers.Id, denise, "Denise", "her reply");
        await board.RespectAsync(hers.Id, null, player, "Sparky", true);
        await clock.RecordAsync(new WorldActivity { PersonaId = player, PersonaName = "Sparky", App = "board", Action = "post" });
        await clock.RecordAsync(new WorldActivity { PersonaId = denise, WithPersonaId = player, App = "messenger", Action = "dm" });
        await clock.RecordAsync(new WorldActivity { PersonaId = denise, App = "board", Action = "post" });
        var dm = await party.GetOrCreateDirectChatAsync(player, denise);
        await places.GetSnapshotAsync();

        Assert.True(await new PlayerRemoval(_fx.GrainFactory).RemoveAsync(partyId, player));

        var threads = await board.GetThreadsAsync();
        var kept = Assert.Single(threads);
        Assert.Equal(hers.Id, kept.Id);
        Assert.Equal("her reply", Assert.Single(kept.Replies).Body);
        Assert.Empty(kept.Respect);
        Assert.DoesNotContain(await clock.GetActivitiesAsync(50, null), a => a.PersonaId == player || a.WithPersonaId == player);
        Assert.DoesNotContain(await party.GetChatGroups(), g => g.Id == dm.Id);
        Assert.DoesNotContain((await party.GetParty()).Participants, p => p.Id == player);
        var snapshot = await places.GetSnapshotAsync();
        Assert.DoesNotContain(snapshot.Bodies, b => b.ParticipantId == player);
        Assert.DoesNotContain(snapshot.Places, p => p.OwnerId == player);
        Assert.False(await _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty).HasPersonaId(player));
        Assert.Null(await clock.FindPlayerAsync("user_a"));
        Assert.NotEqual(player, await clock.ClaimPlayerAsync("user_a", "Sparky"));
    }

    [Fact]
    public async Task Removal_LeavesPersonasAlone()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();

        Assert.False(await new PlayerRemoval(_fx.GrainFactory).RemoveAsync(partyId, denise));

        Assert.Contains((await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetParty()).Participants, p => p.Id == denise);
    }

    [Fact]
    public async Task DecliningAFoodOption_Unfed_OfferedAgainAndTheyCanEat()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var (bed, wake) = PartyTown.World.Places.Sleep.Window(denise);
        var local = DateTimeOffset.Now;
        if (PartyTown.World.Places.Sleep.IsNight(local.Hour * 60 + local.Minute, bed, wake)) return;
        var self = _fx.GrainFactory.GetGrain<PartyTown.World.Self.IPersonaSelfGrain>(WorldKeys.Life(partyId, denise));
        await self.LiveBodyAsync(false, PartyTown.World.Self.SelfMath.Alone);
        await self.RiseAsync(8);
        Assert.Equal(PartyTown.World.Self.Hunger.Hungry,
            (await self.LiveBodyAsync(false, PartyTown.World.Self.SelfMath.Alone)).Hunger);
        var meal = PartyTown.World.Places.Sustenance.Meal(DateTimeOffset.Now);
        ScriptedLlm.ChooseOptionContaining = $"Make yourself {meal}";
        ScriptedLlm.JsonWith = (_, user) => user.Contains("# What you've decided")
            ? new JsonObject { [PartyTown.World.LifeChoice.Aside] = "not now", ["decline"] = "true" }
            : null;
        try
        {
            var declined = await _fx.GrainFactory
                .GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, denise)).LiveAsync(null);
            Assert.Equal("rest", declined.Action);
            Assert.StartsWith("thought better of it", declined.Summary);
            Assert.Null(declined.Affordance);

            ScriptedLlm.JsonWith = null;
            var ate = await _fx.GrainFactory
                .GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, denise)).LiveAsync(null);
            Assert.Equal("eat", ate.Action);
            Assert.Contains($"makes {meal}", ate.Summary);
        }
        finally
        {
            ScriptedLlm.ChooseOptionContaining = null;
            ScriptedLlm.JsonWith = null;
        }
    }

    public sealed class ScriptedLlm : IWorldLlm
    {
        public static volatile string? ChooseOptionContaining;
        public static volatile Func<string, double?>? Nouls;
        public static volatile string Post = "Scripted post";
        public static readonly ConcurrentQueue<string> Prompts = new();

        public sealed record Call(Guid? Persona, string System, IReadOnlyList<LlmChatMessage>? Turns, string User);

        public static readonly ConcurrentQueue<Call> Calls = new();

        public sealed record Judged(string State, IReadOnlyCollection<string> Questions);

        public static readonly ConcurrentQueue<Judged> States = new();

        private readonly Guid? _persona;

        public ScriptedLlm() { }

        private ScriptedLlm(Guid persona) => _persona = persona;

        public IWorldLlm For(Guid personaId) => new ScriptedLlm(personaId);

        public static volatile Func<string, string, string?>? Text;

        public Task<string?> CompleteAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
        {
            Calls.Enqueue(new Call(_persona, system, null, user));
            return Said(system, user);
        }

        public Task<string?> CompleteAsync(JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null)
        {
            Calls.Enqueue(new Call(_persona, system, turns.ToList(), user));
            return Said(system, user);
        }

        private static Task<string?> Said(string system, string user)
        {
            if (Text?.Invoke(system, user) is not { } said) return Task.FromResult<string?>(null);
            Prompts.Enqueue(user);
            return Task.FromResult<string?>(said);
        }

        public static Func<string, JsonObject?>? Json;

        public static Func<string, string, JsonObject?>? JsonWith;

        public Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, IReadOnlyList<LlmChatMessage> turns, string user, CancellationToken ct, double? temperature = null,
            IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        {
            Calls.Enqueue(new Call(_persona, system, turns.ToList(), user));
            return Answer(system, user);
        }

        public Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null, IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        {
            Calls.Enqueue(new Call(_persona, system, null, user));
            return Answer(system, user);
        }

        private static Task<JsonObject?> Answer(string system, string user)
        {
            Prompts.Enqueue(user);
            if (JsonWith?.Invoke(system, user) is { } with) return Task.FromResult<JsonObject?>(with);
            if (Json?.Invoke(system) is { } scripted) return Task.FromResult<JsonObject?>(scripted);
            if (user.Contains("# What you've decided"))
                return Task.FromResult<JsonObject?>(new JsonObject { [PartyTown.World.LifeChoice.Aside] = "scripted thought", ["intent"] = "say hello to everyone" });
            return Task.FromResult<JsonObject?>(new JsonObject { ["title"] = "Scripted title", ["post"] = Post, ["body"] = "Scripted body", ["respect"] = "no" });
        }
    }

    private static long NextSaturdayNine()
    {
        var now = DateTimeOffset.Now;
        var days = ((int)DayOfWeek.Saturday - (int)now.DayOfWeek + 7) % 7;
        var d = now.Date.AddDays(days == 0 && now.Hour >= 9 ? 7 : days).AddHours(9);
        if (d <= now) d = d.AddDays(7);
        return new DateTimeOffset(d, now.Offset).ToUnixTimeMilliseconds();
    }

    [Fact]
    public async Task SweepSlot_SecondVolunteerRefusedFirstKept()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync();
        var calendar = _fx.GrainFactory.GetGrain<ICalendarGrain>(partyId);
        var ines = Guid.NewGuid();
        var shrine = Guid.NewGuid();
        var startsAt = NextSaturdayNine();
        await calendar.PlanAsync(denise, "Denise", "Saturday shrine sweep", shrine, "the shrine", startsAt);
        var slot = (await calendar.GetGatheringsAsync()).Single(g => g.Title.Contains("sweep"));

        var (first, firstReason) = await calendar.RsvpAsync(slot.Id, ines, true);
        Assert.Null(firstReason);
        Assert.Contains(ines, first!.AttendeeIds);

        var other = Guid.NewGuid();
        var (second, secondReason) = await calendar.RsvpAsync(slot.Id, other, true);
        Assert.NotNull(secondReason);
        Assert.Contains("already has its volunteer", secondReason);
        Assert.DoesNotContain(other, second!.AttendeeIds);
        Assert.Contains(ines, second.AttendeeIds);

        await calendar.PlanAsync(denise, "Denise", "Saturday morning coffee", Guid.NewGuid(), "the Café", startsAt);
        var coffee = (await calendar.GetGatheringsAsync()).Single(g => g.Title.Contains("coffee"));
        var (ok, okReason) = await calendar.RsvpAsync(coffee.Id, other, true);
        Assert.Null(okReason);
        Assert.Contains(other, ok!.AttendeeIds);

        await calendar.PlanAsync(denise, "Denise", "Shrine sweep sign-up", shrine, "the shrine", startsAt);
        var dup = (await calendar.GetGatheringsAsync()).Last(g => g.Title.Contains("sweep"));
        var (dupTry, dupReason) = await calendar.RsvpAsync(dup.Id, other, true);
        Assert.NotNull(dupReason);
        Assert.DoesNotContain(other, dupTry!.AttendeeIds);
    }

    public sealed class Fixture : IAsyncLifetime
    {
        public TestCluster Cluster { get; private set; } = null!;
        public IGrainFactory GrainFactory => Cluster.GrainFactory;
        public PlayerAuto Auto => new(GrainFactory, new ScriptedLlm(), Microsoft.Extensions.Logging.Abstractions.NullLogger<PlayerAuto>.Instance);

        public Task InitializeAsync()
        {
            var builder = new TestClusterBuilder(1);
            builder.AddSiloBuilderConfigurator<SiloConfigurator>();
            Cluster = builder.Build();
            return Cluster.DeployAsync();
        }

        public Task DisposeAsync() => Cluster.DisposeAsync().AsTask();

        public async Task<(Guid PartyId, Guid Denise)> CreateWorldAsync(bool withRoom = false, string name = "Denise")
        {
            var partyId = Guid.NewGuid();
            var denise = Guid.NewGuid();
            await GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty)
                .AddPersona(new Persona(denise, name, $"You are {name}.", "A hacker."));
            var participants = new List<PartyParticipant> { new() { Id = denise, Name = name, Driver = DriverKind.LLM } };
            await GrainFactory.GetGrain<IPartyRootGrain>(Guid.Empty)
                .AddParty(new PartyInfo { Id = partyId, Name = "world", Participants = participants });
            if (withRoom)
            {
                var pieter = Guid.NewGuid();
                await GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty)
                    .AddPersona(new Persona(pieter, "Pieter", "You are Pieter.", "An architect."));
                participants.Add(new PartyParticipant { Id = pieter, Name = "Pieter", Driver = DriverKind.LLM });
            }
            await GrainFactory.GetGrain<IPartyGrain>(partyId).SetParticipants(participants);
            if (withRoom)
                await GrainFactory.GetGrain<IPartyGrain>(partyId).CreateChatGroup("kitchen");
            return (partyId, denise);
        }

        private sealed class SiloConfigurator : ISiloConfigurator
        {
            public void Configure(ISiloBuilder siloBuilder)
            {
                siloBuilder.ConfigureDefaults();
                siloBuilder.ConfigureServices(services =>
                {
                    services.AddSingleton<IWorldLlm, ScriptedLlm>();
                    services.AddSingleton(Mock.Of<IStanceConsolidator>());
                    services.AddSingleton<ConsolidationService>();
                    services.AddSingleton<WorldMemory>();
                    services.AddSingleton<ISystemOneJudge>(new MenuJudge(() => ScriptedLlm.ChooseOptionContaining, key => ScriptedLlm.Nouls?.Invoke(key),
                        (state, questions) => ScriptedLlm.States.Enqueue(new ScriptedLlm.Judged(state, questions))));
                    services.AddSingleton<IWorldApp, MessengerApp>();
                    services.AddSingleton<IWorldApp, BoardApp>();
                    services.AddSingleton<IWorldApp, DiaryApp>();
                    services.AddSingleton<IWorldApp, CalendarApp>();
                    services.AddSingleton<IWorldApp, PartyTown.World.Places.PlacesApp>();
                    services.AddSingleton<IWorldApp, MindProbe>();
                    services.AddSingleton<PartyTown.World.Work.Workplaces>();
                    services.AddSingleton<PartyTown.World.Work.Responsibilities>();
                });
            }
        }
    }
}
