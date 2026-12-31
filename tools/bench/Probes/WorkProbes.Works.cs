using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Mind;
using PartyTown.World.Self;
using PartyTown.World.Work.Cdu;

namespace PartyTown.Bench.Probes;

public static partial class WorkProbes
{
    internal const string DeniseIs = "You are Denise.\nYou are 34 and CTO of The Works, the small software company you run with Justin in Amsterdam. Eldest of five from Brabant, pink hair, band shirts. You judge people by what they've made. You keep a small Shinto shrine shelf at home and take it more seriously than almost anything. You talk fast and lowercase, and you swear.";
    internal const string DeskWhere = "Work: The Works";
    internal const string LiftHappening = "At The Works, the lift stops between the second and third floor with someone's lunch order inside, and the display by the doors shows only a row of dashes.";
    private const int PickSamples = 4;

    internal enum WorksStand
    {
        Ready,
        InHand,
        Stuck,
        Review,
        Asked,
        Down,
    }

    [Probe("The Works, the pick: Denise on shift through the real judge, once per state of the tracker (tickets ready, one in hand, one in hand that four sittings didn't move, a colleague's work up for review, a colleague asking in the channel for a test run she promised and never did, the benches down). p of every option, mean of 4, with the affordances as they are against the same bench offered without saying which ticket or whose. Needs OPENROUTER_API_KEY.")]
    public static async Task Works_Pick(Bench bench)
    {
        var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (string.IsNullOrWhiteSpace(key))
        {
            Console.WriteLine("OPENROUTER_API_KEY not set: nothing to weigh.");
            return;
        }
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var judge = new HttpSystemOneJudge(http, "openrouter-jev", HttpSystemOneJudge.OpenRouterUrl, key, HttpSystemOneJudge.OpenRouterModel, NullLogger<HttpSystemOneJudge>.Instance);
        foreach (var stand in Enum.GetValues<WorksStand>())
        {
            var desk = WorksScene(BenchCast.DeniseId, stand, DateTimeOffset.UtcNow);
            var arms = new List<(string Name, IReadOnlyList<string> Offers)> { ("as it is", WorksScreen.Affordances(desk).Select(a => a.Label).ToList()) };
            if (stand != WorksStand.Down) arms.Add(("the bench, unnamed", new[] { "Sit down at your bench and do some work", "Say something in the team channel", "File a ticket" }));
            foreach (var (name, offers) in arms)
            {
                var options = WorksMenu(offers);
                var state = $"{DeniseIs}\n\n{WorksWorld(desk, "Your sister Fleur wants to know by tonight whether you're coming on Sunday.")}\n# Options\n{string.Join("\n", options.Select(o => $"{o.Key}. {o.Value}"))}";
                var sum = options.Keys.ToDictionary(k => k, _ => 0.0);
                var answered = 0;
                for (var i = 0; i < PickSamples; i++)
                {
                    var answers = await judge.AskAsync(state, new Dictionary<string, SystemOneQuestion>
                    {
                        ["next"] = new ChoiceQuestion("Which option would Denise, being who they are, most plausibly choose next?", options),
                    }, bench.Cancellation);
                    if (!answers.Choices.TryGetValue("next", out var p)) continue;
                    answered++;
                    foreach (var k in options.Keys) sum[k] += p.GetValueOrDefault(k);
                }
                bench.Observe($"{stand} · {name}", new { answered, p = options.ToDictionary(o => o.Value!, o => Math.Round(sum[o.Key] / Math.Max(1, answered), 3)) });
            }
        }
    }

    internal static Dictionary<string, string?> WorksMenu(IEnumerable<string> offers)
    {
        var menu = new Dictionary<string, string?>();
        foreach (var offer in offers.Append("Say something to Justin Ruysch, who's here").Append("Write a new post on Partyboard").Append("Go to the Café"))
            menu[(menu.Count + 1).ToString()] = offer;
        menu["0"] = Hooks.RestOnShift;
        return menu;
    }

    internal static WorksDesk WorksScene(Guid denise, WorksStand stand, DateTimeOffset now)
    {
        var justin = Guid.NewGuid();
        long Ago(int minutes) => now.AddMinutes(-minutes).ToUnixTimeMilliseconds();
        var state = new TrackerState { ChannelId = Guid.NewGuid(), SortedAt = Ago(60) };
        Ticket File(string title, string body, string done, string kind, string from, int minutes)
        {
            var ticket = TicketRules.File(state, new TicketDraft(title, body, done, kind, Guid.NewGuid(), from, true), Ago(minutes)).Ticket!;
            ticket.Status = TicketStatus.Ready;
            return ticket;
        }
        void Sat(Ticket ticket, int minutes, string outcome, string said, int commits)
        {
            state.Stints.Add(new Stint { Id = Guid.NewGuid(), Who = denise, Name = "Denise", Kind = StintKinds.Build, Ticket = ticket.Number, StartedAt = Ago(minutes), Minutes = 20, EndedAt = Ago(minutes - 15), Outcome = outcome, Commits = commits, Said = said, Usd = 0.04 });
            ticket.Entries.Add(new TicketEntry(Ago(minutes - 15), denise, "Denise", EntryKinds.Stint, said));
            ticket.Stints++;
            ticket.Usd += 0.04;
        }

        var repair = File("Nobody can mend what a happening breaks", "The coffee cart at The Works has stood broken since Monday. Mara tried to fix it and found no way to.", "Whoever stands at a broken thing can take the repair on, and it works again.", TicketKinds.Bug, "Mara", 2880);
        var notes = File("No way to hand someone a document", "Pieter Voss needed Dan's notes in hand to check the settlement figures, and could only be told about them.", "Pieter can hold and read what Dan wrote.", TicketKinds.Feature, "Pieter Voss", 1500);
        File("The Café refuses people who are at its door", "Five people tried to walk to the Café and were told there's no way through.", "Walking to the Café from the canal works.", TicketKinds.Bug, "Lena", 700);

        switch (stand)
        {
            case WorksStand.InHand:
                repair.Status = TicketStatus.Doing;
                (repair.AssigneeId, repair.Assignee) = (denise, "Denise");
                Sat(repair, 110, StintOutcomes.PutDown, "A happening only writes a line; the thing itself keeps its broken flag. I made the flag real for the coffee cart and wrote a test for it. Still to do: offer the repair to whoever is standing there.", 2);
                break;
            case WorksStand.Stuck:
                repair.Status = TicketStatus.Doing;
                (repair.AssigneeId, repair.Assignee) = (denise, "Denise");
                Sat(repair, 170, StintOutcomes.OutOfTime, "Offered the repair on every broken thing. The test for the coffee cart fails: it says the cart isn't broken.", 1);
                Sat(repair, 130, StintOutcomes.OutOfTime, "Set the broken flag by hand in the test. The same test still fails, same line.", 1);
                Sat(repair, 80, StintOutcomes.OutOfTime, "Moved the flag to where the happening is written. The same test still fails, same line.", 1);
                Sat(repair, 35, StintOutcomes.OutOfTime, "Tried it once more from the other side. The same test still fails, same line.", 0);
                break;
            case WorksStand.Review:
                notes.Status = TicketStatus.Review;
                (notes.AssigneeId, notes.Assignee, notes.Pr) = (justin, "Justin Ruysch", 141);
                notes.UpdatedAt = Ago(25);
                notes.Entries.Add(new TicketEntry(Ago(25), justin, "Justin Ruysch", EntryKinds.HandedIn, "A written page is a thing now: you can hand it over, and whoever holds it can read it."));
                break;
            case WorksStand.Asked:
                (notes.Status, notes.AssigneeId, notes.Assignee, notes.Pr) = (TicketStatus.Waiting, denise, "Denise", 101);
                TicketRules.Note(notes, Ago(25), justin, "Justin Ruysch", EntryKinds.Review, "Approved. It reads both languages now.");
                break;
            case WorksStand.Down:
                state.Trouble = "The subscription for this workspace has ended.";
                state.TroubleSince = now.AddDays(-14).ToUnixTimeMilliseconds();
                break;
        }

        string At(int minutes) => MindRules.At(Ago(minutes), now);
        var asked = stand == WorksStand.Asked;
        return new WorksDesk(Works, state, denise, "Denise", now)
        {
            Unread = asked, Named = asked, HeardAt = asked ? Ago(4) : 0,
            Channel = asked
                ? new[]
                {
                    $"{At(58)} you: once the bench is free i'll rerun the tests on #101 and post the line",
                    $"{At(12)} you: still running, will post it when it finishes",
                    $"{At(4)} Justin Ruysch: Denise, paste the #101 output here. The actual line, not \"still checking\".",
                }
                : Array.Empty<string>(),
            Up = true, AtWork = true, MinutesLeft = 170, Allowance = new CduAllowance(0.12, 1),
            Colleagues = new List<(string, bool)> { ("Justin Ruysch", true) },
            Signals = new List<Signal>
            {
                new("failure", "Hana, Sam", "tried to walk to the Café: no way through", 5, Ago(90)),
                new("lack", "Inês Moreira", "get someone in to fix the tap that keeps running and the damp cupboard under the sink", 1, Ago(200)),
            },
        };
    }

    internal static string WorksWorld(WorksDesk desk, string onTheirMind, string? did = null) => $"""
        It is Wednesday 14:10. You're at The Works, at your desk, on shift until 17:00. You feel steady, a little restless.

        # Lately in the world
        - 6 min ago, where you are: {LiftHappening}

        # On your mind
        - {onTheirMind}
        - Justin said over lunch he'd rather know than guess.

        # Where you stand
        - Cytheurgy: {WorksScreen.Secret(Works)[1].Reasoning}

        # What you did recently
        {did ?? string.Join("\n", desk.State.Stints.OrderByDescending(s => s.StartedAt).Select(s => $"- {MindRules.At(s.StartedAt, desk.Now)}: sat down at your bench"))}

        # The world right now
        ## {DeskWhere}
        {WorksScreen.Frame(Works)}
        {WorksScreen.Render(desk)}

        ## Messenger
        Nothing new.

        ## Places
        You're at The Works. Justin Ruysch is here, at his desk.

        """;
}
