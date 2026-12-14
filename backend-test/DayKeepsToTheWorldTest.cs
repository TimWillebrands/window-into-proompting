using PartyTown.Model;
using PartyTown.World.Places;
using PartyTown.World.Self;

namespace BackendTest;

public class DayKeepsToTheWorldTest
{
    private static readonly Guid Justin = Guid.NewGuid();
    private static readonly Guid Pieter = Guid.NewGuid();
    private static readonly Guid Anne = Guid.NewGuid();
    private static readonly Guid Denise = Guid.NewGuid();
    private static readonly Guid Narrator = Guid.NewGuid();
    private static readonly DateTimeOffset Morning = new(2026, 12, 12, 7, 30, 0, TimeSpan.Zero);

    private static readonly CastMember[] Cast =
    {
        new() { Id = Justin, Name = "Justin Ruysch", DefaultDriver = DriverKind.LLM },
        new() { Id = Denise, Name = "Denise", DefaultDriver = DriverKind.LLM },
        new() { Id = Anne, Name = "Anne de Castelnaudary", DefaultDriver = DriverKind.User },
        new() { Id = Narrator, Name = "Narrator", DefaultDriver = DriverKind.System },
    };

    private static Place Herenhuis(params Guid[] mates) => new()
    {
        Kind = PlaceKinds.Home, Name = "Justin's herenhuis", OwnerId = Justin, Description = "a bel-etage herenhuis on one floor",
        Housemates = mates.ToList(),
    };

    private static List<Body> Bodies() => new()
    {
        new Body { ParticipantId = Justin, Name = "Justin Ruysch" },
        new Body { ParticipantId = Pieter, Name = "Pieter Voss" },
    };

    [Fact]
    public void TheDaysMaterial_HasTheirHome_AndWhoLivesThere()
    {
        var alone = SelfMath.PlacesYouGo(new DayPlaces { Home = Homes.About(new[] { Herenhuis() }, Bodies(), Justin) }, new[] { "the centre" });
        var shared = SelfMath.PlacesYouGo(new DayPlaces { Home = Homes.About(new[] { Herenhuis(Pieter) }, Bodies(), Justin) }, new[] { "the centre" });

        Assert.Contains("Their home (anything about it has to fit this): Justin's herenhuis, a bel-etage herenhuis on one floor. They live there alone; nobody else lives there.", alone);
        Assert.Contains("They live there with Pieter Voss; nobody else lives there.", shared);
        Assert.DoesNotContain("Their home", SelfMath.PlacesYouGo(new DayPlaces(), new[] { "the centre" }));
    }

    [Fact]
    public void TheDaysMaterial_TellsThePlacesTheWorldShows_FromThoseItDoesnt()
    {
        var text = SelfMath.PlacesYouGo(new DayPlaces { OnScreen = new() { "the Café", "the Lobby" }, OffScreen = new() { "the market on the Noordermarkt" } },
            new[] { "the centre", "Noord" });

        Assert.Contains("Places you go in this World (whoever is there is seen there): the Café; the Lobby", text);
        Assert.Contains("Other places you go: the market on the Noordermarkt", text);
        Assert.Contains("Parts of town (reuse these names for the district): the centre, Noord", text);
    }

    [Fact]
    public void TheDaysMaterial_NamesThePeopleInTheWorld_ButNotThemselves_OrTheNarrator()
    {
        var people = SelfMath.People(Cast, Justin);

        Assert.Equal("\nPeople in this World: Denise; Anne de Castelnaudary", people);
        Assert.Equal(string.Empty, SelfMath.People(Cast.Take(1), Justin));

        var state = SelfMath.DayState(new SelfState(), Morning, Justin, false,
            SelfMath.PlacesYouGo(new DayPlaces { Home = Homes.About(new[] { Herenhuis() }, Bodies(), Justin) }, new[] { "the centre" }) + people, "", "", "");
        Assert.Contains("Their home (anything about it has to fit this): Justin's herenhuis", state);
        Assert.Contains("People in this World: Denise; Anne de Castelnaudary", state);
    }

    [Fact]
    public void TheDayBrief_KeepsPeopleAndEventsOffTheWorldsPlaces_AndPutsNoActsInTheCastsHands()
    {
        var brief = SelfMath.DayBrief("You are Justin Ruysch.", "Justin Ruysch");

        Assert.StartsWith("You are Justin Ruysch.\n\nWrite Justin Ruysch's ordinary day today", brief);
        Assert.Contains("nobody lives or stays there that it doesn't name", brief);
        Assert.Contains("A beat in one of them is what Justin does there, or something that reaches them from elsewhere (a call, a message, a letter, news)", brief);
        Assert.Contains("Nobody comes by, knocks or joins them there", brief);
        Assert.Contains("none of them is in a beat, and nothing today says what one of them did, said, sent, asked or decided", brief);
        Assert.Contains("the One included", brief);
        Assert.Contains("no ticket, issue or PR number appears that it doesn't give", brief);
        Assert.DoesNotContain("its people", brief);
    }

    [Fact]
    public void WhatStays_NamesTheRoomFromTheirSide_WithTheNamesPeopleGoByNow()
    {
        var present = new List<ParticipantView> { new(Justin, "Justin Ruysch", DriverKind.LLM), new(Pieter, "Pieter Voss", DriverKind.LLM) };
        const string frozen = "Justin de Castelnaudary Ruysch & Pieter Voss";

        var his = Appraisal.Where(ChatGroupKinds.Direct, frozen, Justin, present);
        var theirs = Appraisal.Where(ChatGroupKinds.Direct, frozen, Pieter, present);

        Assert.Equal("your chat with Pieter Voss", his);
        Assert.Equal("your chat with Justin Ruysch", theirs);
        Assert.Equal("Still with you from your chat with Pieter Voss: Pieter saying \"fine\"", Residue.Text(his, "Pieter Voss", own: false, "fine"));
        Assert.DoesNotContain("Castelnaudary", Residue.Text(theirs, "Justin Ruysch", own: false, "fine"));
    }

    [Fact]
    public void WhatStays_NamesAGroupByTheOthersInIt_AndAPlaceByItsTalk()
    {
        var present = new List<ParticipantView>
        {
            new(Justin, "Justin Ruysch", DriverKind.LLM), new(Pieter, "Pieter Voss", DriverKind.LLM),
            new(Anne, "Anne de Castelnaudary", DriverKind.User), new(Narrator, "Narrator", DriverKind.System),
        };

        Assert.Equal("the group chat with Pieter Voss and Anne de Castelnaudary",
            Appraisal.Where(ChatGroupKinds.Group, "Justin de Castelnaudary Ruysch, Pieter Voss and Anne de Castelnaudary", Justin, present));
        Assert.Equal("#Café", Appraisal.Where(ChatGroupKinds.Place, "Café", Justin, present));
        Assert.Equal("a chat", Appraisal.Where(ChatGroupKinds.Direct, "Justin Ruysch & Pieter Voss", Justin, present.Take(1).ToList()));
    }
}
