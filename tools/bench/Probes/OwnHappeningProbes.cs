using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PartyTown.Grains.Generation;
using PartyTown.World;
using PartyTown.World.Places;
using PartyTown.World.Self;

namespace PartyTown.Bench.Probes;

public static partial class OwnHappeningProbes
{
    private const int Samples = 4;
    private const int HomeKind = 2;
    private const int LetterKind = 1;
    private const string Name = "Justin Ruysch";
    private const string Sheet = "You are Justin Ruysch, 58, a notary with his own small practice on the Prinsengracht. You live alone in a narrow canal house on the Keizersgracht that you bought in the nineties, and you are comfortably off. Divorced, one grown daughter in Utrecht. Precise, dry, a little lonely; you like a correct form and a quiet evening.";

    private static readonly string[] CastLately =
    {
        "came home to a dead boiler; the landlord's man doesn't call back",
        "found the kitchen tap leaking under the sink",
        "had the radiator start hissing in the night",
        "got a letter from the landlord about the boiler deposit",
        "had to photograph water damage for the insurer",
        "rang a plumber about the drain at the observatory",
    };

    private const string BeforeKind = "something at their home breaks, leaks or runs out, and needs sorting";

    private static string BeforeBrief(string kind) => $$"""
You are the narrator of {{Name}}'s life away from the screen: their family, home, work, body and the people in their life outside the people they chat with. Let ONE thing happen to them now.
This time: {{kind}}.
It has to matter to them: something to deal with, decide, take up or do without. Small enough for an ordinary week, big enough that they'd mention it to a friend. Make it new, not more of what's already on their mind, unless this time is about one of those things.
Keep to who they are: their people, trade, home and money as given. People from their life the sheet implies (a sister, a client, a landlord) may appear.
Stop at the thing itself: don't say what they do, think or feel about it. Plain words, nothing poetic.
Output ONLY JSON: {"happening": "<one or two sentences to them, second person, present tense: 'Your sister calls: …'>", "summary": "<the same in under 15 words, a past-tense verb phrase about them without their name: 'got a call from their sister: …'>"}
""";

    [GeneratedRegex(@"\b(tenants?|lodgers?|housemates?|flatmates?|roommates?|(?:downstairs|upstairs) (?:neighbou?rs?|flat|tenants?))\b", RegexOptions.IgnoreCase)]
    private static partial Regex Resident();

    [GeneratedRegex(@"\b(leak\w*|drip\w*|boiler|plumber|pipes?|taps?|radiators?|landlord|damp|water pressure|water damage)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Repair();

    [Probe("Own happenings (issue #138): Justin, who lives alone in a canal house he owns, gets a home and a letter happening while the cast's recent ones are all leaks and landlords; before (old Brief, no Home, no cast) vs after (Home and cast in Material, widened kind), 4 runs each. Counts invented residents and home-repair words. Needs a Bench Session.")]
    public static async Task OwnHappenings_Home(Bench bench)
    {
        var llm = new WorldLlm(bench.Grains, bench.LoggerFactory.CreateLogger<WorldLlm>());
        bench.Observe("routes", await BenchRouting.DescribeAsync(bench.Grains));
        var justin = Guid.NewGuid();
        var home = new Place
        {
            Id = Guid.NewGuid(), Kind = PlaceKinds.Home, OwnerId = justin, Name = "Justin's place",
            Description = "a narrow canal house on the Keizersgracht, four floors, a steep stair and a garden at the back",
        };
        var about = Homes.About(new List<Place> { home }, new List<Body> { new() { ParticipantId = justin, Name = Name } }, justin);
        var day = new SelfState { Beats = SelfMath.ParseBeats("07:30 coffee and the paper\n09:00 the office: two deeds to pass"), Threads = new List<string> { "the Hendriks estate paperwork" } };
        var at = new DateTimeOffset(2026, 12, 12, 11, 0, 0, TimeSpan.FromHours(1));

        var rows = new List<object>();
        var tally = new Dictionary<string, (int Runs, int Residents, int Repairs)>();
        foreach (var (arm, after) in new[] { ("before", false), ("after", true) })
        foreach (var kind in new[] { HomeKind, LetterKind })
        {
            var brief = after ? OwnHappenings.Brief(Name, OwnHappenings.Kinds[kind]) : BeforeBrief(kind == HomeKind ? BeforeKind : OwnHappenings.Kinds[kind]);
            var material = after ? OwnHappenings.Material(Name, Sheet, day, at, home: about, others: CastLately) : OwnHappenings.Material(Name, Sheet, day, at);
            bench.Observe($"{arm} {kind} material", material);
            for (var i = 0; i < Samples; i++)
            {
                var json = await llm.CompleteJsonAsync(JobComplexity.General, brief, material, bench.Cancellation, 1.0, new[] { "happening", "summary" });
                var text = json?["happening"]?.ToString() ?? "(none)";
                var (resident, repair) = (Resident().IsMatch(text), Repair().IsMatch(text));
                var key = $"{arm} kind {kind}";
                var t = tally.GetValueOrDefault(key);
                tally[key] = (t.Runs + 1, t.Residents + (resident ? 1 : 0), t.Repairs + (repair ? 1 : 0));
                rows.Add(new { arm, kind, resident, repair, text });
                Console.WriteLine($"| {arm} | {kind} | {(resident ? "resident" : "")} | {(repair ? "repair" : "")} | {text} |");
            }
        }
        bench.Observe("happenings", rows);
        bench.Observe("tally", tally.Select(kv => new { arm = kv.Key, runs = kv.Value.Runs, inventedResidents = kv.Value.Residents, homeRepair = kv.Value.Repairs }).ToList());
    }
}
