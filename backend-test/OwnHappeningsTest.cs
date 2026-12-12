using PartyTown.World;
using PartyTown.World.Places;
using PartyTown.World.Self;

namespace BackendTest;

public class OwnHappeningsTest
{
    private static readonly DateTimeOffset Sat = new(2026, 12, 12, 10, 30, 0, TimeSpan.FromHours(1));
    private static readonly long Now = Sat.ToUnixTimeMilliseconds();
    private static readonly (Guid Justin, Guid Mara, Guid Ada) Ids = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static List<Body> Bodies() => new()
    {
        new Body { ParticipantId = Ids.Justin, Name = "Justin Ruysch" },
        new Body { ParticipantId = Ids.Mara, Name = "Mara Visser" },
        new Body { ParticipantId = Ids.Ada, Name = "Ada de Boer" },
    };

    private static Place CanalHouse(params Guid[] housemates) => new()
    {
        Id = Guid.NewGuid(), Kind = PlaceKinds.Home, OwnerId = Ids.Justin, Name = "Justin's place",
        Description = "a narrow canal house on the Herengracht, four floors and a garden at the back.",
        Housemates = housemates.ToList(),
    };

    private static WorldActivity Lived(Guid who, string summary, TimeSpan ago, string action = OwnHappenings.Action)
        => new() { PersonaId = who, App = "life", Action = action, Summary = summary, Ts = Now - (long)ago.TotalMilliseconds };

    [Fact]
    public void Material_HoldsTheirHome_AndWhatLatelyHappenedAcrossTheCast()
    {
        var home = Homes.About(new List<Place> { CanalHouse() }, Bodies(), Ids.Justin);
        var activities = new List<WorldActivity>
        {
            Lived(Ids.Ada, "came home to a dead boiler and a landlord who doesn't call back", TimeSpan.FromDays(3)),
            Lived(Ids.Mara, "found the kitchen tap leaking under the sink", TimeSpan.FromHours(5)),
            Lived(Ids.Justin, "got a call from his mother about cousin Nadia", TimeSpan.FromHours(4)),
            Lived(Ids.Ada, "had a letter from the tax office about last year's return", TimeSpan.FromHours(2)),
            Lived(Ids.Mara, "went to the Café", TimeSpan.FromHours(1), action: "go"),
        };
        var others = OwnHappenings.Others(activities, Ids.Justin, Now);
        var day = new SelfState { Beats = SelfMath.ParseBeats("08:00 coffee") };

        var material = OwnHappenings.Material("Justin Ruysch", "A notary. Lives alone in a canal house, comfortably off.", day, Sat, home: home, others: others);

        Assert.Contains("Their home (anything about it has to fit this): Justin's place, a narrow canal house on the Herengracht, four floors and a garden at the back. They live there alone; nobody else lives there.", material);
        Assert.Contains("Lately in other people's lives (expected by now):\n- had a letter from the tax office about last year's return\n- found the kitchen tap leaking under the sink", material);
        Assert.DoesNotContain("dead boiler", material);
        Assert.DoesNotContain("cousin Nadia", material);
        Assert.DoesNotContain("went to the Café", material);
    }

    [Fact]
    public void Others_AreTheMostRecentFew()
    {
        var activities = Enumerable.Range(1, 10).Select(i => Lived(Ids.Ada, $"thing {i}", TimeSpan.FromMinutes(i))).ToList();

        var others = OwnHappenings.Others(activities, Ids.Justin, Now);

        Assert.Equal(OwnHappenings.OthersShown, others.Count);
        Assert.Equal("thing 1", others[0]);
    }

    [Fact]
    public void Brief_NamesNoLandlordAndNoLeak_AndAsksForSomethingUnlikeTheCast()
    {
        foreach (var kind in OwnHappenings.Kinds)
        {
            var brief = OwnHappenings.Brief("Justin Ruysch", kind);
            Assert.DoesNotContain("landlord", brief, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("leak", brief, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("What lately happened in other people's lives is expected by now, so make this unlike those.", brief);
        }
    }

    [Fact]
    public void AHomeNobodyElseLivesIn_IsSaidToBeSo()
    {
        var about = Homes.About(new List<Place> { CanalHouse() }, Bodies(), Ids.Justin);

        Assert.EndsWith("They live there alone; nobody else lives there.", about);
    }

    [Fact]
    public void AHomeTheyShare_NamesWhoElseLivesThere_AndWhoseItWas()
    {
        var places = new List<Place> { CanalHouse(Ids.Mara, Ids.Ada) };

        Assert.EndsWith("They live there with Mara Visser and Ada de Boer; nobody else lives there.", Homes.About(places, Bodies(), Ids.Justin));
        Assert.EndsWith("It is Justin Ruysch's place; they moved in. They live there with Justin Ruysch and Ada de Boer; nobody else lives there.", Homes.About(places, Bodies(), Ids.Mara));
        Assert.Null(Homes.About(places, Bodies(), Guid.NewGuid()));
    }

    [Fact]
    public void AnUndesignedHome_SaysOnlyWhoLivesThere_SoTheSheetStillDescribesIt()
    {
        var home = PlaceSeeds.Home(Ids.Justin, "Justin Ruysch");

        var about = Homes.About(new List<Place> { home }, Bodies(), Ids.Justin);

        Assert.DoesNotContain(Homes.Placeholder, about);
        Assert.Equal($"{home.Name}. They live there alone; nobody else lives there.", about);
    }
}
