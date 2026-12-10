using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.World;
using PartyTown.World.Apps;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace BackendTest;

public sealed class MindProbe(IGrainFactory grains) : IWorldApp
{
    public const string Label = "Check the probe";
    public const string Title = "The probe";
    public const string Action = "probe";
    public static readonly ConcurrentDictionary<Guid, byte> Active = new();
    public static readonly ConcurrentDictionary<Guid, MindSnapshot> Seen = new();

    public string Id => "probe";

    public Task<AppPerception?> PerceiveAsync(LifeContext ctx, CancellationToken ct)
        => Task.FromResult<AppPerception?>(Active.ContainsKey(ctx.Self.Id)
            ? new AppPerception(Id, Title, "A probe hums quietly.", new[] { new Affordance(Id, Label, 5, null, "check") })
            : null);

    public async Task<ActOutcome?> ActAsync(LifeContext ctx, Affordance affordance, string intent, string? thought, CancellationToken ct)
    {
        Seen[ctx.Self.Id] = await grains.GetGrain<IPersonaMindGrain>(WorldKeys.Life(ctx.PartyId, ctx.Self.Id)).GetAsync();
        return new ActOutcome(Action, "checked the probe", null);
    }
}

public partial class WorldLifeTest
{
    private const string Mulled = "Maybe the tram timetable was never the point, and I only wanted someone to ask me something.";

    private static string Someone() => $"Ilse{Guid.NewGuid():N}"[..10];

    private async Task<(Guid PartyId, Guid Id, string Name)> MindWorldAsync(bool on = true, bool probe = false)
    {
        var name = Someone();
        var (partyId, id) = await _fx.CreateWorldAsync(name: name);
        if (!on) await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).UpdateAsync(null, null, null, mind: false);
        if (probe) MindProbe.Active.TryAdd(id, 0);
        return (partyId, id, name);
    }

    private IPersonaMindGrain MindOf(Guid partyId, Guid id) => _fx.GrainFactory.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, id));

    private Task<WorldActivity> TurnAsync(Guid partyId, Guid id) => _fx.GrainFactory.GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, id)).LiveAsync(null);

    private Task DidAsync(Guid partyId, Guid id, string name, string app, string action, string summary, string? thought, int minutesAgo, string? affordance = null)
        => _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).RecordAsync(new WorldActivity
        {
            PersonaId = id, PersonaName = name, App = app, Action = action, Summary = summary, Thought = thought, Affordance = affordance,
            Ts = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo).ToUnixTimeMilliseconds(),
        });

    private async Task<bool> AwakeAsync(Guid partyId, Guid id)
        => (await _fx.GrainFactory.GetGrain<PartyTown.World.Places.IPlacesGrain>(partyId).GetSnapshotAsync()).Bodies
            .FirstOrDefault(b => b.ParticipantId == id) is not { Asleep: true };

    private static List<ScriptedLlm.Call> CallsOf(Guid id) => ScriptedLlm.Calls.Where(c => c.Persona == id).ToList();

    private static ScriptedLlm.Call VoicingOf(Guid id) => CallsOf(id).Last(c => c.User.Contains("# What you've decided"));

    private static ScriptedLlm.Call MullOf(Guid id) => CallsOf(id).Single(c => c.User.Contains("your mind drifts"));

    private static List<ScriptedLlm.Judged> JudgedOf(string name)
        => ScriptedLlm.States.Where(s => s.Questions.Contains("next") && s.State.StartsWith($"You are {name}.", StringComparison.Ordinal)).ToList();

    private static void Unscript()
    {
        ScriptedLlm.ChooseOptionContaining = null;
        ScriptedLlm.Nouls = null;
        ScriptedLlm.Text = null;
        ScriptedLlm.JsonWith = null;
    }

    private static Func<string, string, string?> Mulls(string said) => (_, user) => user.Contains("your mind drifts") ? said : null;

    [Fact]
    public async Task Mind_TheVoicingContinuesTheMind_WithoutWhatTheyDidRecently_WhileSystemOneStillReadsIt()
    {
        var (partyId, id, name) = await MindWorldAsync(probe: true);
        await DidAsync(partyId, id, name, "board", "post", "posted about the tram timetable", "maybe someone knows", 30);
        ScriptedLlm.ChooseOptionContaining = MindProbe.Label;
        try
        {
            var activity = await TurnAsync(partyId, id);

            Assert.Equal(MindProbe.Action, activity.Action);
            var voicing = VoicingOf(id);
            Assert.DoesNotContain("# What you did recently", voicing.User);
            Assert.Contains($"# What you've decided\n{MindProbe.Label} ({MindProbe.Title})", voicing.User);
            var turns = Assert.IsAssignableFrom<IReadOnlyList<PartyTown.Grains.Generation.LlmChatMessage>>(voicing.Turns);
            Assert.Contains(turns, t => t.Role == "assistant" && t.Content == "{\"aside\": \"maybe someone knows\", \"intent\": \"\", \"decline\": false}");
            Assert.Contains(turns, t => t.Role == "user" && t.Content.Contains(">posted about the tram timetable</did>"));
            var judged = Assert.Single(JudgedOf(name));
            Assert.Contains("# What you did recently", judged.State);
            Assert.Contains("post posted about the tram timetable", judged.State);
            if (await AwakeAsync(partyId, id)) Assert.Contains(Mulling.Key, judged.Questions);
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_TheThoughtIsNotedBeforeTheAppActs_AndTheDeedAfter()
    {
        var (partyId, id, _) = await MindWorldAsync(probe: true);
        ScriptedLlm.ChooseOptionContaining = MindProbe.Label;
        try
        {
            var activity = await TurnAsync(partyId, id);

            var before = MindProbe.Seen[id];
            var thought = before.Entries.Last(e => e.Kind == MindKinds.Thought);
            Assert.Equal("scripted thought", thought.Text);
            Assert.Equal("say hello to everyone", thought.Intent);
            Assert.False(thought.Declined);
            Assert.Null(thought.Privy);
            Assert.DoesNotContain(before.Entries, e => e.Kind == MindKinds.Deed);
            var after = (await MindOf(partyId, id).GetAsync()).Entries.Where(e => MindKinds.Own(e.Kind) || e.Kind == MindKinds.Deed).ToList();
            Assert.Equal(new[] { MindKinds.Thought, MindKinds.Deed }, after.Select(e => e.Kind));
            Assert.Equal("checked the probe", after[1].Text);
            Assert.Equal(MindProbe.Action, after[1].Action);
            Assert.Equal(activity.Id.ToString("N"), after[1].Key);
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_APickThoughtBetterOf_IsNotedAsDeclined_AndIsNoOwnTurnInTheNextVoicing()
    {
        var (partyId, id, _) = await MindWorldAsync(probe: true);
        ScriptedLlm.ChooseOptionContaining = MindProbe.Label;
        ScriptedLlm.JsonWith = (_, user) => user.Contains("# What you've decided")
            ? new JsonObject { [PartyTown.World.LifeChoice.Aside] = "not the probe again, honestly", ["intent"] = "check it", ["decline"] = "true" }
            : null;
        try
        {
            var declined = await TurnAsync(partyId, id);
            Assert.Equal("rest", declined.Action);
            var mind = await MindOf(partyId, id).GetAsync();
            var thought = Assert.Single(mind.Entries, e => e.Kind == MindKinds.Thought);
            Assert.True(thought.Declined);
            Assert.Equal("not the probe again, honestly", thought.Text);
            var deed = Assert.Single(mind.Entries, e => e.Kind == MindKinds.Deed);
            Assert.Equal($"thought better of it ({MindProbe.Label})", deed.Text);
            Assert.True(thought.Ts < deed.Ts);

            ScriptedLlm.JsonWith = null;
            var done = await TurnAsync(partyId, id);

            Assert.Equal(MindProbe.Action, done.Action);
            var turns = VoicingOf(id).Turns!;
            Assert.DoesNotContain(turns, t => t.Content.Contains("not the probe again"));
            Assert.Contains(turns, t => t.Role == "user" && t.Content.Contains($"thought better of it ({MindProbe.Label})"));
            Assert.DoesNotContain(turns, t => t.Role == "assistant");
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_ARestTurnWithTheChanceAtOne_Mulls_IsNoted_AndIsTheTailForTheNextSystemOne_ButNotForTheVoicing()
    {
        var (partyId, id, name) = await MindWorldAsync(probe: true);
        await DidAsync(partyId, id, name, "board", "post", "posted about the tram timetable", "maybe someone knows", 30);
        if (!await AwakeAsync(partyId, id)) return;
        ScriptedLlm.Nouls = key => key == Mulling.Key ? 1 : null;
        ScriptedLlm.Text = Mulls(Mulled);
        try
        {
            var mulled = await TurnAsync(partyId, id);

            Assert.Equal("life", mulled.App);
            Assert.Equal(Mulling.Action, mulled.Action);
            Assert.Equal(Mulling.Summary, mulled.Summary);
            Assert.Equal(Mulled, mulled.Thought);
            var mind = await MindOf(partyId, id).GetAsync();
            Assert.Single(mind.Entries, e => e.Kind == MindKinds.Mull && e.Text == Mulled);
            Assert.True(mind.MulledAt > 0);
            Assert.Equal(0, mind.MullFruitless);
            var call = MullOf(id);
            Assert.Contains("nobody reads them", call.System);
            Assert.Contains(call.Turns!, t => t.Role == "assistant" && t.Content.Contains("maybe someone knows"));
            Assert.DoesNotContain("What you were turning over", Assert.Single(JudgedOf(name)).State);

            ScriptedLlm.Nouls = null;
            ScriptedLlm.ChooseOptionContaining = MindProbe.Label;
            await TurnAsync(partyId, id);

            var next = JudgedOf(name).Last().State;
            Assert.Contains($"\n\nWhat you were turning over when you last had a moment (just now): {Mulled}\n", next);
            Assert.True(next.IndexOf("# On your mind", StringComparison.Ordinal) < next.IndexOf("What you were turning over", StringComparison.Ordinal));
            var voicing = VoicingOf(id);
            Assert.DoesNotContain("What you were turning over", voicing.User);
            Assert.Contains(voicing.Turns!, t => t.Role == "user" && t.Content.Contains($">{System.Security.SecurityElement.Escape(Mulled)}</aside>"));
        }
        finally { Unscript(); }
    }

    [Theory]
    [InlineData("(nothing)")]
    [InlineData("Maybe the tram timetable was never really the point; I only wanted someone to ask me something.")]
    public async Task Mind_AQuietOrRepeatedMull_IsPlainRest_AndCountsAsFruitless(string said)
    {
        var (partyId, id, _) = await MindWorldAsync();
        var now = DateTimeOffset.UtcNow;
        await MindOf(partyId, id).NoteAsync(new List<MindEntry>
        {
            MindEntries.Mull(Mulled, now.AddMinutes(-90).ToUnixTimeMilliseconds()),
            MindEntries.World("A tram breaks down outside.", now.AddMinutes(-10).ToUnixTimeMilliseconds(), Guid.NewGuid().ToString("N")),
        });
        if (!await AwakeAsync(partyId, id)) return;
        ScriptedLlm.Nouls = key => key == Mulling.Key ? 1 : null;
        ScriptedLlm.Text = Mulls(said);
        try
        {
            var rest = await TurnAsync(partyId, id);

            Assert.Equal("rest", rest.Action);
            Assert.Equal("is taking it easy", rest.Summary);
            Assert.Null(rest.Thought);
            MullOf(id);
            var mind = await MindOf(partyId, id).GetAsync();
            Assert.Equal(1, mind.MullFruitless);
            Assert.True(mind.MulledAt > now.ToUnixTimeMilliseconds());
            Assert.Single(mind.Entries, e => e.Kind == MindKinds.Mull);
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_AMullSeesWhatCameUpInADm_ButNotAMemoryRecalledThere()
    {
        var (partyId, id, _) = await MindWorldAsync();
        var now = DateTimeOffset.UtcNow;
        await MindOf(partyId, id).NoteAsync(new List<MindEntry>
        {
            MindEntries.Thought("what Sparky told me about the boat", "keep it to myself", false, now.AddMinutes(-20).ToUnixTimeMilliseconds()),
            MindEntries.Recalled(Guid.NewGuid(), "Sparky once lost a harmonica at sea.", now.AddMinutes(-19).ToUnixTimeMilliseconds()),
            MindEntries.World("A tram breaks down outside.", now.AddMinutes(-10).ToUnixTimeMilliseconds(), Guid.NewGuid().ToString("N")),
        });
        if (!await AwakeAsync(partyId, id)) return;
        ScriptedLlm.Nouls = key => key == Mulling.Key ? 1 : null;
        ScriptedLlm.Text = Mulls(Mulled);
        try
        {
            Assert.Equal(Mulling.Action, (await TurnAsync(partyId, id)).Action);

            var call = MullOf(id);
            Assert.Contains(call.Turns!, t => t.Content.Contains("A tram breaks down outside."));
            Assert.Contains(call.Turns!, t => t.Content.Contains("boat"));
            Assert.DoesNotContain(call.Turns!, t => t.Content.Contains("harmonica"));
            Assert.DoesNotContain("harmonica", call.User);
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_DecidingToMessageAPlayer_LeavesTheThoughtAndDeedInTheMind_LikeAnyOther()
    {
        var (partyId, id, _) = await MindWorldAsync();
        var player = (await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).ClaimPlayerAsync($"user_{Guid.NewGuid():N}", "Sparky"))!.Value;
        await _fx.GrainFactory.GetGrain<PartyTown.World.Places.IPlacesGrain>(partyId).GetSnapshotAsync();
        var dm = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetOrCreateDirectChatAsync(player, id);
        await _fx.GrainFactory.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(partyId, id)).NoteExchangeAsync(new List<Guid> { player }, direct: true);
        ScriptedLlm.ChooseOptionContaining = "Sparky";
        try
        {
            var activity = await TurnAsync(partyId, id);

            var mind = await MindOf(partyId, id).GetAsync();
            var thought = Assert.Single(mind.Entries, e => e.Kind == MindKinds.Thought);
            Assert.Null(thought.Privy);
            var deed = Assert.Single(mind.Entries, e => e.Kind == MindKinds.Deed && e.Key == activity.Id.ToString("N"));
            Assert.Null(deed.Privy);
            Assert.Null(activity.Thought);
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_AFirstTurn_SeedsAnEmptyMindFromRecentActivities_LeavingOutMessenger()
    {
        var (partyId, id, name) = await MindWorldAsync();
        await DidAsync(partyId, id, name, "board", "post", "posted about the ferry", "someone will know the ferry times", 50);
        await DidAsync(partyId, id, name, "messenger", "dm", "to Sparky: \"meet me at the pier\"", "only Sparky can know this", 40);
        await DidAsync(partyId, id, name, "places", "walk", "walked to the Café", null, 30);
        await DidAsync(partyId, id, name, "life", "rest", "thought better of it (Ask Pieter again)", "I already asked him", 20, "messenger|open|x");
        await DidAsync(partyId, id, name, "life", "rest", "thought better of it (Post again)", "nobody reads the board", 10, "board|post|");
        try
        {
            await TurnAsync(partyId, id);

            var mind = await MindOf(partyId, id).GetAsync();
            var seeded = mind.Entries.Where(e => e.Kind is MindKinds.Thought or MindKinds.Deed).ToList();
            Assert.Equal(
                new[] { "someone will know the ferry times", "posted about the ferry", "nobody reads the board", "thought better of it (Post again)" },
                seeded.Take(4).Select(e => e.Text));
            Assert.True(seeded[2].Declined);
            Assert.True(mind.Seeded);
            Assert.DoesNotContain(mind.Entries, e => e.Text.Contains("Sparky") || e.Text.Contains("Café") || e.Text.Contains("Pieter") || e.Text.Contains("asked him"));
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_BodyAndHappenings_AreNotedOnceAcrossTwoTurns()
    {
        var (partyId, id, _) = await MindWorldAsync();
        await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).RecordAsync(new WorldActivity
        {
            PersonaId = Narrator.PersonaId, PersonaName = Narrator.DisplayName, App = "world", Action = "happening",
            Summary = "A tram breaks down outside and blocks the street.", Ts = DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeMilliseconds(),
        });
        var (bed, wake) = PartyTown.World.Places.Sleep.Window(id);
        var local = DateTimeOffset.Now;
        var day = !PartyTown.World.Places.Sleep.IsNight(local.Hour * 60 + local.Minute, bed, wake);
        if (day)
        {
            var self = _fx.GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, id));
            await _fx.GrainFactory.GetGrain<PartyTown.World.Places.IPlacesGrain>(partyId).GetSnapshotAsync();
            await self.LiveBodyAsync(false, SelfMath.Alone);
            await self.RiseAsync(8);
        }
        try
        {
            await TurnAsync(partyId, id);
            await TurnAsync(partyId, id);

            var mind = await MindOf(partyId, id).GetAsync();
            Assert.Single(mind.Entries, e => e.Kind == MindKinds.World && e.Text == "A tram breaks down outside and blocks the street.");
            if (day) Assert.Single(mind.Entries, e => e.Kind == MindKinds.Body && e.Text.Contains("hungry"));
        }
        finally { Unscript(); }
    }

    [Fact]
    public async Task Mind_SwitchedOff_ThePromptsAreWhatTheyWereWithoutIt_AndNothingIsNoted()
    {
        var (partyId, id, name) = await MindWorldAsync(on: false, probe: true);
        await DidAsync(partyId, id, name, "board", "post", "posted about the tram timetable", "maybe someone knows", 30);
        ScriptedLlm.ChooseOptionContaining = MindProbe.Label;
        ScriptedLlm.Nouls = _ => 1;
        try
        {
            var activity = await TurnAsync(partyId, id);

            Assert.Equal(MindProbe.Action, activity.Action);
            Assert.All(CallsOf(id), c => Assert.Null(c.Turns));
            var voicing = VoicingOf(id);
            var world = voicing.User[..voicing.User.LastIndexOf("\n# What you've decided", StringComparison.Ordinal)];
            Assert.Equal($"{world}\n# What you've decided\n{MindProbe.Label} ({MindProbe.Title})", voicing.User);
            var judged = Assert.Single(JudgedOf(name));
            Assert.Contains($"\n\n{world}# Options\n", judged.State);
            Assert.Contains("# What you did recently\n- 30 min ago: post posted about the tram timetable\n", world);
            Assert.DoesNotContain("What you were turning over", judged.State);
            Assert.DoesNotContain(Mulling.Key, judged.Questions);
            var mind = await MindOf(partyId, id).GetAsync();
            Assert.Empty(mind.Entries);
            Assert.Equal(0, mind.MulledAt);
        }
        finally { Unscript(); }
    }


    [Fact]
    public async Task Mind_AMessageToAPlayerThoughtBetterOf_KeepsItsThoughtOutOfTheFeed_AndInTheMind()
    {
        var (partyId, id, _) = await MindWorldAsync();
        var player = (await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).ClaimPlayerAsync($"user_{Guid.NewGuid():N}", "Sparky"))!.Value;
        await _fx.GrainFactory.GetGrain<PartyTown.World.Places.IPlacesGrain>(partyId).GetSnapshotAsync();
        var dm = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetOrCreateDirectChatAsync(player, id);
        await _fx.GrainFactory.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(partyId, id)).NoteExchangeAsync(new List<Guid> { player }, direct: true);
        ScriptedLlm.ChooseOptionContaining = "Sparky";
        ScriptedLlm.JsonWith = (_, user) => user.Contains("# What you've decided")
            ? new JsonObject { [PartyTown.World.LifeChoice.Aside] = "what Sparky said about the boat is not mine to bring up", ["intent"] = "ask about the boat", ["decline"] = "true" }
            : null;
        try
        {
            var activity = await TurnAsync(partyId, id);

            Assert.Equal("rest", activity.Action);
            Assert.StartsWith("thought better of it", activity.Summary);
            Assert.Null(activity.Thought);
            var mind = await MindOf(partyId, id).GetAsync();
            var thought = Assert.Single(mind.Entries, e => e.Kind == MindKinds.Thought);
            Assert.True(thought.Declined);
            Assert.Null(thought.Privy);
            Assert.Contains("boat", thought.Text);
        }
        finally { Unscript(); }
    }
}
