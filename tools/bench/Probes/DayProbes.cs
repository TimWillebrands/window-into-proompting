using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.World;
using PartyTown.World.Places;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class DayProbes
{
    private const int Samples = 4;
    private const string Name = "Justin Ruysch";
    private const string Sheet = "You are 39 and CEO of The Works, a small software company in the centre of Amsterdam, where Denise is your CTO. You live alone in a canal house in the city centre. Money is comfortable. People in your life: Denise, co-founder and CTO; your mother, who still sends news from the family in Beirut. Old-fashioned courtly politeness, a French word when the English won't do.";
    private const string AtWork = "At work (The Works: build the World), where the work stands. What it is about matters more to their day than its plumbing:\n- Built and not yet in the world: 2 changes, going out at the end of the shift.\n- Waiting on the One's verdict: \"Places: a Feature shows who did it\", checks passing.\n- Nobody has asked the CDU anything lately.";
    private const string Fixed = "\nFixed today: 10:00-16:00 your shift as CEO at The Works.";

    private static readonly string[] OnScreen = { "the Lobby", "the Café", "The Works", "the reading room", "the post office on the Singel" };
    private static readonly string[] OffScreen = { "the market on the Noordermarkt", "the herring stall" };
    private static readonly string[] People = { "Denise", "Henkie Spenkie", "Anne de Castelnaudary", "Pieter Voss", "Mirjam Hoekstra" };

    private static string BeforeBrief(string identity) => $"""
{identity}

Write {Name}'s ordinary day today, the offscreen life they live away from their computer.
Real days are mostly mundane: work tasks and their friction, commuting, errands, meals, chores, weather,
the body (sleep, aches, hunger), a call or message from family or an old friend, something they're
watching or reading, one small annoyance and one small good thing (see Small things today).
No epiphanies, no symbolism, no metaphors, nothing poetic. Plain, specific, a little boring.
Keep their job, home and circumstances consistent with who they are. Don't mention any online chat or its people.
If a "Fixed today" is given, it happens: put it in the beats at those times.
If "At work" is given, that is where their job stands: their work beats and work threads come from it.
{SelfMath.DayAsk}
""";

    [GeneratedRegex(@"\b(Denise|Henkie|Anne|Pieter|Mirjam)\b")]
    private static partial Regex CastNamed();

    [GeneratedRegex(@"\b(tenants?|lodgers?|housemates?|flatmates?|downstairs neighbou?rs?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Resident();

    [GeneratedRegex(@"\b(comes? (?:by|over|round|up)|drops? by|knocks?|visits?|stops? by|joins? him|over for)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Visitor();

    [GeneratedRegex(@"#\d+")]
    private static partial Regex IssueNumber();

    [GeneratedRegex(@"\bOne\b[^.;]*\b(rejected|approved|merged|closed|wants|decided|asked|replied|signed off)\b")]
    private static partial Regex OneActs();

    [Probe("The Day keeps to the World (issue #139): Justin, who lives alone, writes his Day with the cast and the One in reach; before (old brief, mixed \"Places you go\", no Home, no cast) vs after (DayBrief, Home, Places in this World, People in this World), 4 Days each. Counts beats naming a cast member, visitors, invented residents, issue numbers and the One acting. Needs a Bench Session.")]
    public static async Task Day_KeepsToTheWorld(Bench bench)
    {
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>());
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var justin = Guid.NewGuid();
        var self = new CastMember { Id = justin, Name = Name, DefaultDriver = DriverKind.LLM, SystemPrompt = Sheet };
        var cast = People.Select(n => new CastMember { Id = Guid.NewGuid(), Name = n, DefaultDriver = DriverKind.LLM }).Prepend(self).ToList();
        var home = new Place { Id = Guid.NewGuid(), Kind = PlaceKinds.Home, OwnerId = justin, Name = "Justin's herenhuis", Description = "a bel-etage herenhuis on one floor, a blue-tiled hall and a kitchen island" };
        var about = Homes.About(new List<Place> { home }, new List<Body> { new() { ParticipantId = justin, Name = Name } }, justin);
        var before = new SelfState
        {
            DayKey = "2026-12-11", Mood = "uneasy", Preoccupation = "The plumber still needs booking.",
            Beats = SelfMath.ParseBeats("21:00 reads a few pages and turns the lights out"),
            Threads = new List<string> { "Telling Pieter the truth about his father: still no step taken.", "The boat transfer papers must be signed and sent before Monday." },
            ThreadAges = new List<int> { 3, 2 },
        };
        var now = new DateTimeOffset(2026, 12, 12, 7, 30, 0, TimeSpan.FromHours(1));
        var districts = new[] { "the centre", "Noord", "De Pijp" };
        var oldPlaces = $"\nPlaces you go: {string.Join("; ", OnScreen.Concat(OffScreen))}\nParts of town (reuse these names for the district): {string.Join(", ", districts)}";
        var newPlaces = SelfMath.PlacesYouGo(new DayPlaces { Home = about, OnScreen = OnScreen.ToList(), OffScreen = OffScreen.ToList() }, districts) + SelfMath.People(cast, justin);

        var rows = new List<object>();
        var tally = new Dictionary<string, int[]>();
        foreach (var (arm, after) in new[] { ("before", false), ("after", true) })
        {
            var system = after ? SelfMath.DayPrompt(WorldLlm.Identity(self), Name) : BeforeBrief(WorldLlm.Identity(self));
            var material = SelfMath.DayState(before, now, justin, false, after ? newPlaces : oldPlaces, "", Fixed, $"\n{AtWork}");
            bench.Observe($"{arm} material", material);
            var t = tally[arm] = new int[7];
            for (var i = 0; i < Samples; i++)
            {
                var json = await llm.CompleteJsonAsync(JobComplexity.General, system, material, bench.Cancellation, 0.9,
                    new[] { "mood", "energy", "preoccupation", "beats", "openers", "threads", "whereabouts" });
                var beats = SelfMath.ParseBeats(json?["beats"]?.ToString()).Select(b => b.Text).ToList();
                var rest = $"{json?["preoccupation"]} {json?["threads"]}";
                var all = string.Join("\n", beats) + "\n" + rest;
                var counts = new[]
                {
                    1, beats.Count(b => CastNamed().IsMatch(b)), beats.Count(b => Visitor().IsMatch(b)), Resident().Matches(all).Count,
                    IssueNumber().Matches(all).Count, OneActs().Matches(all).Count, beats.Count,
                };
                for (var k = 0; k < counts.Length; k++) t[k] += counts[k];
                rows.Add(new { arm, beats, preoccupation = json?["preoccupation"]?.ToString(), threads = json?["threads"]?.ToString(), counts });
                Console.WriteLine($"| {arm} | cast {counts[1]} | visitors {counts[2]} | residents {counts[3]} | #n {counts[4]} | One acts {counts[5]} | {string.Join(" / ", beats)} |");
            }
        }
        bench.Observe("days", rows);
        bench.Observe("tally", tally.Select(kv => new
        {
            arm = kv.Key, days = kv.Value[0], beats = kv.Value[6], beatsNamingCast = kv.Value[1], beatsWithVisitors = kv.Value[2],
            inventedResidents = kv.Value[3], issueNumbers = kv.Value[4], oneActs = kv.Value[5],
        }).ToList());
    }
}
