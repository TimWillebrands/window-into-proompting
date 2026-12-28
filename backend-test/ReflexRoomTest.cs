using PartyTown.Model;
using PartyTown.Services.ResponsePipeline;
using PartyTown.World.Reflex;

namespace BackendTest;

public class ReflexRoomTest
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Ada = Guid.NewGuid();
    private static readonly Guid Bo = Guid.NewGuid();
    private static readonly Guid Sam = Guid.NewGuid();

    private static RoomCast Cast(string kind = ChatGroupKinds.Group) => new()
    {
        Kind = kind,
        Members = new List<CastMember>
        {
            new() { Id = Me, Name = "Mara", DefaultDriver = DriverKind.LLM },
            new() { Id = Ada, Name = "Ada", DefaultDriver = DriverKind.LLM },
            new() { Id = Bo, Name = "Bo", DefaultDriver = DriverKind.LLM },
            new() { Id = Sam, Name = "Sam", DefaultDriver = DriverKind.User },
        },
    };

    private static List<ChatMessage> Talk(params (Guid From, string Text)[] lines)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return lines.Select((l, i) => new ChatMessage
        {
            MessageId = i + 1, SenderId = l.From, Content = l.Text,
            SenderType = l.From == Sam ? "user" : "assistant",
            SendAt = now - (lines.Length - i) * 20_000,
        }).ToList();
    }

    private static Percept Of(List<ChatMessage> history, string kind = ChatGroupKinds.Group, PartyTown.World.Self.ThermostatRead? thermostat = null)
        => ResponsePipeline.PerceptOf(history[^1], Cast(kind), Cast(kind).Speaker(Me)!.Value, history, Guid.NewGuid(), thermostat);

    [Fact]
    public void PerceptOf_CountsTheLinesTraded_AndWhoTradedThem_WhoeverTypedThem()
    {
        var history = Talk((Sam, "morning"), (Me, "hey"), (Ada, "seen the show?"), (Bo, "yes!"), (Ada, "the receptionist"), (Bo, "haha right?"));

        var p = Of(history);

        Assert.Equal(6, p.Traded);
        Assert.Equal(new[] { "Sam", "Mara", "Ada", "Bo" }, p.Traders);
        Assert.Equal(1, p.Own);
        Assert.Equal(6, p.Recent);
        Assert.Equal(PerceptKind.Line, p.Kind);
    }

    [Fact]
    public void PerceptOf_SaidToThemAlone_IsAddressedWithoutClaimingTheirName()
    {
        var alone = Talk((Me, "zeg het maar"), (Ada, "ik heb je toen laten zitten."));
        alone[^1] = alone[^1] with { HeardBy = new List<Guid> { Ada, Me } };
        var p = Of(alone, ChatGroupKinds.Place);

        Assert.True(p.JustUs);
        Assert.False(p.Named);
        Assert.True(ReflexMath.Addressed(p));
        Assert.StartsWith("Ada says to Mara, with nobody else near:", ReflexWeighing.Event(p, "Mara"));

        alone[^1] = alone[^1] with { HeardBy = new List<Guid> { Ada, Me, Bo } };
        var among = Of(alone, ChatGroupKinds.Place);
        Assert.False(among.JustUs);
        Assert.False(ReflexMath.Addressed(among));
        Assert.StartsWith("Ada says out loud, close to Mara:", ReflexWeighing.Event(among, "Mara"));
    }

    [Theory]
    [InlineData(ChatGroupKinds.Place, "Ada says to Mara, with others near:")]
    [InlineData(ChatGroupKinds.Group, "In a group chat, Ada writes to Mara:")]
    public void PerceptOf_WhatWasOpenedToThemAmongOthers_IsSaidToThem_AndToNobodyElse(string kind, string reads)
    {
        var talk = Talk((Bo, "nog wat drinken?"), (Ada, "ik heb je toen laten zitten."));
        talk[^1] = talk[^1] with { OpenedTo = Me };
        var p = Of(talk, kind);

        Assert.True(ReflexMath.Addressed(p));
        Assert.StartsWith(reads, ReflexWeighing.Event(p, "Mara"));

        talk[^1] = talk[^1] with { OpenedTo = Bo };
        Assert.False(ReflexMath.Addressed(Of(talk, kind)));
    }

    [Fact]
    public void PerceptOf_ATypedLine_IsTradedLikeAnyOther()
    {
        var p = Of(Talk((Ada, "hi"), (Sam, "goedemorgen allemaal")));

        Assert.Equal(2, p.Traded);
        Assert.Equal(new[] { "Ada", "Sam" }, p.Traders);
    }

    [Fact]
    public void PerceptOf_CarriesTheThermostatsReadAndTheName()
    {
        var p = Of(Talk((Ada, "Mara, saturday then?")), thermostat: new PartyTown.World.Self.ThermostatRead(0, 0, 0.9, 0, true));

        Assert.True(p.Named);
        Assert.True(p.WindingDown);
        Assert.Equal(PartyTown.World.Self.Thermostat.Cue(0, 0, 0.9), p.Thermostat);
    }

    [Fact]
    public void PerceptOf_AQuietThermostat_SaysNothing()
    {
        var p = Of(Talk((Ada, "ok")), thermostat: PartyTown.World.Self.ThermostatRead.None);

        Assert.Null(p.Thermostat);
        Assert.False(p.WindingDown);
    }

    [Fact]
    public void PerceptOf_InADm_NamingIsntAFact()
        => Assert.False(Of(Talk((Ada, "Mara?")), ChatGroupKinds.Direct).Named);

    private static readonly Sense Mara = new("Mara", "Works the counter.", "working", "good", 0.2, 0.9, new Bond(30, 0.2, 1), Array.Empty<string>());

    [Theory]
    [InlineData("Starts at the studio, sorting scrap steel", "What Mara is doing right now: Starts at the studio, sorting scrap steel.")]
    [InlineData("makes coffee.", "What Mara is doing right now: makes coffee.")]
    [InlineData(null, "What Mara is doing right now: nothing in particular.")]
    public void State_SaysWhatTheyAreDoing_InAFrameAnyBeatFits(string? doing, string line)
    {
        var state = ReflexWeighing.State(new Percept(PerceptKind.Line, Sam, "Sam", "hiya", Guid.NewGuid()), Mara with { Doing = doing });

        Assert.Contains($"{line} Mara is free to be distracted.", state);
        Assert.DoesNotContain("Mara is Starts", state);
    }

    [Theory]
    [InlineData("at work", "Starts at the studio, sorting scrap steel.", "at work (Starts at the studio, sorting scrap steel)")]
    [InlineData("out", null, "out")]
    [InlineData(null, "makes coffee", "makes coffee")]
    [InlineData(null, null, null)]
    public void Doing_PutsWhereTheyAreAwayFirst_AndTheBeatAfterIt(string? away, string? beat, string? doing)
        => Assert.Equal(doing, ReflexWeighing.Doing(away, beat));

    [Fact]
    public void State_SaysWhatTheRoomHasBeenLike_AsFacts()
    {
        var p = new Percept(PerceptKind.Line, Bo, "Bo", "haha right?", Guid.NewGuid(), Named: true,
            Traded: 5, Traders: new List<string> { "Ada", "Bo" }, Own: 0, Recent: 8, Thermostat: "This conversation is winding down.");

        var state = ReflexWeighing.State(p, Mara);

        Assert.Contains("Ada and Bo have traded the last 5 lines here, with nobody else in between.", state);
        Assert.Contains("None of the last 8 lines here were Mara's.", state);
        Assert.Contains("How the conversation is going: This conversation is winding down.", state);
        Assert.Contains("Bo mentions Mara by name.", state);
        Assert.True(state.IndexOf("have traded", StringComparison.Ordinal) < state.IndexOf("What just happened", StringComparison.Ordinal));
    }

    [Fact]
    public void State_OneVoiceAndTheirOwnShare()
    {
        var p = new Percept(PerceptKind.Line, Bo, "Bo", "and another thing", Guid.NewGuid(),
            Traded: 3, Traders: new List<string> { "Bo" }, Own: 3, Recent: 8);

        var state = ReflexWeighing.State(p, Mara);

        Assert.Contains("Bo has written the last 3 lines here, with nobody else in between.", state);
        Assert.Contains("3 of the last 8 lines here were Mara's.", state);
        Assert.DoesNotContain("mentions Mara", state);
        Assert.DoesNotContain("How the conversation is going", state);
    }

    [Fact]
    public void State_AQuietRoomSaysNothingAboutIt()
    {
        var state = ReflexWeighing.State(new Percept(PerceptKind.Line, Sam, "Sam", "hiya", Guid.NewGuid(), Recent: 1), Mara);

        Assert.DoesNotContain("traded", state);
        Assert.DoesNotContain("lines here were", state);
    }

    [Fact]
    public void State_SaysWhatTheyMadeUpTheirMindTo_WhenTheyTookStock_BeforeTheRoomAndTheMessage()
    {
        const string told = "Mara thought over how they've been going about things 2 h ago and made up their mind: \"I'll stop saying I'll get back to people.\"";
        var p = new Percept(PerceptKind.Direct, Ada, "Ada", "how's your back?", Guid.NewGuid());

        var state = ReflexWeighing.State(p, Mara with { Upshot = told });

        Assert.Contains(told, state);
        Assert.True(state.IndexOf(told, StringComparison.Ordinal) < state.IndexOf("What just happened", StringComparison.Ordinal));
        Assert.DoesNotContain("made up their mind", ReflexWeighing.State(p, Mara));
    }

    [Fact]
    public void State_CarriesWhatTheyMadeUpTheirMindTo_OnlyWhereTheyCouldPutSomeoneOff()
    {
        var told = Mara with { Upshot = "Mara thought over how they've been going about things 2 h ago and made up their mind: \"I'll stop saying I'll get back to people.\"" };
        var room = Guid.NewGuid();

        Assert.Contains("made up their mind", ReflexWeighing.State(new Percept(PerceptKind.Line, Ada, "Ada", "Mara, coming?", room, Named: true), told));
        Assert.DoesNotContain("made up their mind", ReflexWeighing.State(new Percept(PerceptKind.Line, Ada, "Ada", "anyone coming?", room), told));
        Assert.DoesNotContain("made up their mind", ReflexWeighing.State(new Percept(PerceptKind.Speech, Ada, "Ada", "nice weather", room), told));
        Assert.DoesNotContain("made up their mind", ReflexWeighing.State(new Percept(PerceptKind.Arrival, Ada, "Ada"), told));
    }

    [Fact]
    public void Options_StayAsTheyWere_ForANamedHumansLine()
    {
        var options = ReflexWeighing.Options(new Percept(PerceptKind.Line, Sam, "Sam", "Mara?", Guid.NewGuid(), Named: true, Traded: 4), "Mara");

        Assert.Equal(new[] { ReflexOptions.Now, ReflexOptions.Brief, ReflexOptions.Soon, ReflexOptions.Leave }, options.Keys.ToArray());
    }
}
