using System.Text.Json.Nodes;
using PartyTown.Model;
using PartyTown.World;
using PartyTown.World.Apps;
using PartyTown.World.Work.Cdu;
using PartyTown.World.Work.Companies;

namespace BackendTest;

public class WorksScreenTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid Denise = Guid.NewGuid();
    private static readonly Guid Justin = Guid.NewGuid();
    private static readonly Company Works = new() { Id = Guid.NewGuid(), Name = "The Works", Mandate = "keeps this world running", Kind = CompanyKinds.Cdu };

    private static long Ago(int minutes) => Now.AddMinutes(-minutes).ToUnixTimeMilliseconds();

    private static WorksDesk Desk(TrackerState state, Guid? self = null) => new(Works, state, self ?? Denise, self == Justin ? "Justin" : "Denise", Now)
    {
        Up = true, AtWork = true, MinutesLeft = 120, Allowance = new CduAllowance(0.1, 1), Colleagues = new[] { ("Justin", true) },
    };

    private static TrackerState With(params string[] titles)
    {
        var state = new TrackerState { Staff = new List<Guid> { Denise, Justin }, ChannelId = Guid.NewGuid() };
        foreach (var title in titles) TicketRules.File(state, new TicketDraft(title, "Mara stood in the cold.", null, "bug", null, "Mara", Ready: true), Ago(60));
        return state;
    }

    private static TrackerState HandedIn(Guid by)
    {
        var state = With("The café door stays open at night");
        TicketRules.Take(state, 1, by, by == Denise ? "Denise" : "Justin", Ago(50));
        NewsRules.Apply(state, new[] { new News(1, Ago(40), NewsKinds.HandedIn) { Ticket = 1, Pr = new PullRequest(131, "u", "pending", false), Title = "Shut it" } }, Ago(40));
        return state;
    }

    private static List<string?> Verbs(WorksDesk desk) => WorksScreen.Affordances(desk).Select(a => a.Verb).ToList();

    [Fact]
    public void AColleaguesHandIn_ComesFirst_OnlyForTheColleague()
    {
        var state = HandedIn(Denise);

        Assert.Equal("review:1", WorksScreen.Affordances(Desk(state, Justin)).OrderByDescending(a => a.Priority).First().Verb);
        Assert.DoesNotContain("review:1", Verbs(Desk(state)));
    }

    [Fact]
    public void WhatIsInHand_IsGoneOnWith_BeforeAnythingNew()
    {
        var state = With("The café door stays open at night", "The library never closes");
        Assert.Equal(2, Verbs(Desk(state)).Count(v => v!.StartsWith("build:", StringComparison.Ordinal)));

        TicketRules.Take(state, 2, Denise, "Denise", Ago(5));

        Assert.Equal(new[] { "build:2" }, Verbs(Desk(state)).Where(v => v!.StartsWith("build:", StringComparison.Ordinal)));
    }

    [Fact]
    public void EnoughWaitingForTheOne_StartsNothingNew()
    {
        var state = With("The café door sticks", "The library never closes", "Paintings cannot be sold", "Ferries leave early", "Lamps burn all day");
        foreach (var t in state.Tickets.Take(TicketRules.MaxWaiting)) TicketRules.Stand(t, TicketStatus.Waiting);

        Assert.DoesNotContain(Verbs(Desk(state)), v => v!.StartsWith("build:", StringComparison.Ordinal));
        Assert.Contains("nothing new is started until one lands", WorksScreen.Board(Desk(state)));
    }

    [Theory]
    [InlineData(true, false, 1.0, 120)]
    [InlineData(false, true, 0.1, 120)]
    [InlineData(true, true, 1.0, 120)]
    [InlineData(true, true, 0.1, 3)]
    public void NoBench_IsOfferedWhenTheresNoneToSitAt(bool up, bool atWork, double spent, int left)
    {
        var desk = Desk(With("The café door stays open at night")) with { Up = up, AtWork = atWork, Allowance = new CduAllowance(spent, 1), MinutesLeft = left };

        Assert.Equal(new[] { WorksScreen.VerbSay, WorksScreen.VerbFile }, Verbs(desk));
    }

    [Fact]
    public void Sorting_PullsUntilSomeoneLooked_AndAgainWhenSomethingComesIn()
    {
        var state = new TrackerState { Staff = new List<Guid> { Denise, Justin }, SortedAt = Ago(120) };
        var ticket = TicketRules.File(state, new TicketDraft("The café door sticks", "Mara stood in the cold.", null, "bug", null, "Mara"), Ago(60)).Ticket!;
        bool Sorts() => Verbs(Desk(state)).Contains(WorksScreen.VerbSort);
        Assert.True(Sorts());

        TicketRules.Comment(state, 1, Denise, "Denise", "Which door?", staff: true, Ago(50));
        NewsRules.Apply(state, new[] { new News(1, Ago(45), NewsKinds.Ended) { Stint = new Stint { Id = Guid.NewGuid(), Who = Denise, Name = "Denise", Kind = StintKinds.Sort, StartedAt = Ago(55), EndedAt = Ago(45), Outcome = StintOutcomes.Left } } }, Ago(45));
        Assert.False(Sorts());
        Assert.Contains("(from Mara). Last,", WorksScreen.Board(Desk(state)));

        TicketRules.Comment(state, 1, null, "Mara", "The back one.", staff: false, Ago(5));
        Assert.True(Sorts());

        TicketRules.Comment(state, 1, Justin, "Justin", "Looking into it.", staff: true, Ago(4));
        Assert.False(Sorts());
        Assert.Contains(ticket, TicketRules.ToSort(state, Now.AddDays(2).ToUnixTimeMilliseconds()));
    }

    [Fact]
    public void Filing_IsOfferedForWhatTheyFoundNoWayToThemselves_UntilItsFiled()
    {
        var state = With("The café door sticks", "The library never closes", "Paintings cannot be sold");
        Signal Lack(Guid who, int minutes) => new("lack", "Someone", "post a letter", 1, Ago(minutes), who);
        Affordance? Filing(params Signal[] signals) => WorksScreen.Affordances(Desk(state) with { Signals = signals }).SingleOrDefault(a => a.Verb == WorksScreen.VerbFile);

        Assert.Null(Filing(Lack(Justin, 10)));
        Assert.Contains("post a letter", Filing(Lack(Denise, 10))!.Label);

        TicketRules.File(state, new TicketDraft("Nobody can post a letter", "No postbox anywhere.", null, "feature", Denise, "Denise"), Ago(5));

        Assert.Null(Filing(Lack(Denise, 10)));
    }

    [Fact]
    public void AThinTracker_InvitesATicket_ButNotAStreamOfThem()
    {
        var state = With("The café door sticks");
        Assert.Contains(WorksScreen.VerbFile, Verbs(Desk(state)));

        var filed = TicketRules.File(state, new TicketDraft("Nobody can post a letter", "No postbox anywhere.", null, "feature", Denise, "Denise"), Ago(5)).Ticket!;
        TicketRules.Stand(filed, TicketStatus.Dropped);

        Assert.DoesNotContain(WorksScreen.VerbFile, Verbs(Desk(state)));
        Assert.Contains(WorksScreen.VerbFile, Verbs(Desk(state, Justin)));
    }

    [Fact]
    public void Down_GivesTheReason_AndSinceWhen()
    {
        var state = With();
        (state.Trouble, state.TroubleSince) = ("403 the subscription has ended", new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds());

        var said = WorksScreen.Down(Desk(state));

        Assert.Contains("since 15 December", said);
        Assert.Contains("403 the subscription has ended", said);
        Assert.Contains("nobody here can fix it", said);
        Assert.Null(WorksScreen.Down(Desk(With())));
        Assert.Contains("open again tomorrow", WorksScreen.Down(Desk(With()) with { Allowance = new CduAllowance(1, 1) }));
    }

    [Fact]
    public void WhoIsAtABench_IsAFactInTheChannel_AndSoIsThatNothingRunsOtherwise()
    {
        var state = With("The café door stays open at night");
        Assert.Contains("The benches work. Nobody is at one right now", WorksScreen.InTheChannel(Desk(state)));

        TicketRules.Sit(state, new Stint { Id = Guid.NewGuid(), Who = Denise, Name = "Denise", Kind = StintKinds.Build, Ticket = 1, StartedAt = Ago(5), Minutes = 25 }, Ago(5));

        Assert.Contains("At one now: Denise, on #1", WorksScreen.InTheChannel(Desk(state, Justin)));
        Assert.Contains("At one now: you, on #1", WorksScreen.Render(Desk(state)));

        state.Trouble = "403 the subscription has ended";
        Assert.DoesNotContain("The benches work", WorksScreen.InTheChannel(Desk(state)));
    }

    [Fact]
    public void AReviewThatComesBack_SaysItWasHandedInAgain()
    {
        var state = HandedIn(Denise);
        string Review() => WorksScreen.Affordances(Desk(state, Justin)).Single(a => a.Verb == "review:1").Label;
        Assert.DoesNotContain("again", Review());

        TicketRules.TakeReview(state, 1, Justin, "Justin", Ago(30));
        NewsRules.Apply(state, new[] { new News(2, Ago(20), NewsKinds.Reviewed) { Ticket = 1, Body = "No test." }, new News(3, Ago(10), NewsKinds.HandedIn) { Ticket = 1, Pr = new PullRequest(131, "u", "pending", false), Title = "Shut it" } }, Ago(10));

        Assert.Contains("handed in again since your verdict", Review());

        NewsRules.Apply(state, new[] { new News(4, Ago(5), NewsKinds.Reviewed) { Ticket = 1, Body = "Now it holds.", Approves = true } }, Ago(5));
        TicketRules.Find(state, 1)!.Entries[^1] = TicketRules.Find(state, 1)!.Entries[^1] with { ById = Justin, By = "Justin" };
        Assert.Contains("by you, approved by Justin, since", WorksScreen.Board(Desk(state)));
    }

    [Fact]
    public void TheChannel_PullsWhenSomeoneSpoke_LessOnceItRanItsCourse()
    {
        int Pull(WorksDesk desk) => WorksScreen.Affordances(desk).Single(a => a.Verb == WorksScreen.VerbSay).Priority;
        var desk = Desk(With());

        Assert.Equal((0, 2, 3, 0), (Pull(desk), Pull(desk with { Unread = true }), Pull(desk with { Unread = true, Named = true }), Pull(desk with { Unread = true, Named = true, Settled = true })));
    }

    [Fact]
    public void AtTheBench_ThereIsNothingElseToPick()
    {
        var state = With("The café door stays open at night");
        TicketRules.Sit(state, new Stint { Id = Guid.NewGuid(), Who = Denise, Name = "Denise", Kind = StintKinds.Build, Ticket = 1, StartedAt = Ago(5), Minutes = 25 }, Ago(5));

        Assert.Empty(WorksScreen.Affordances(Desk(state)));
        Assert.Contains("At one now: you, on #1", WorksScreen.Render(Desk(state)));
    }

    [Fact]
    public void ATicket_ReadsAsYours_WhenItIs()
    {
        var state = With("The café door stays open at night");
        TicketRules.Take(state, 1, Denise, "Denise", Ago(50));
        TicketRules.Comment(state, 1, Justin, "Justin", "Mind the back door.", staff: true, Ago(10));

        Assert.Contains("Assignee: you", WorksScreen.Ticket(state.Tickets[0], Denise, Now));
        Assert.Contains("Assignee: Denise", WorksScreen.Ticket(state.Tickets[0], Justin, Now));
        Assert.Contains("you (comment): Mind the back door.", WorksScreen.Ticket(state.Tickets[0], Justin, Now));
    }

    [Fact]
    public void TheBrief_SaysWhatTheySatDownFor()
    {
        var state = HandedIn(Justin);

        var review = WorksScreen.Brief(Desk(state), StintKinds.Review, state.Tickets[0], "be strict about the back door", 20);
        Assert.Contains("review Justin's work on ticket #1", review);
        Assert.Contains("PR #131", review);
        Assert.Contains("be strict about the back door", review);

        TicketRules.File(state, new TicketDraft("Nobody can sell a painting", "Mara tried.", null, "feature", null, "Mara"), Ago(1));
        var sorting = WorksScreen.Brief(Desk(state) with { Signals = new[] { new Signal("lack", "Pieter", "post a letter", 1, Ago(3)) } }, StintKinds.Sort, null, "", 20);
        Assert.Contains("Mara tried.", sorting);
        Assert.Contains("post a letter", sorting);
        Assert.Contains("#1 [review]", sorting);
    }

    [Fact]
    public void WhatTheTalkTurnsOn_CanBeLookedUp_OncePerQuestion()
    {
        var state = With("The café door stays open at night");
        var asked = Desk(state) with { HeardAt = Ago(5), Unread = true, Named = true, Channel = new[] { "Justin: is cdu-db published?" } };
        int? Pull(WorksDesk desk) => WorksScreen.Affordances(desk).SingleOrDefault(a => a.Verb == WorksScreen.VerbLook)?.Priority;

        Assert.Equal((3, 2, 1), (Pull(asked), Pull(asked with { Named = false }), Pull(asked with { Named = false, Unread = false })));
        Assert.Null(Pull(Desk(state)));
        Assert.Null(Pull(asked with { HeardAt = Ago(60) }));
        Assert.Null(Pull(asked with { Settled = true }));
        Assert.Contains("is cdu-db published?", WorksScreen.Brief(asked, StintKinds.Look, null, "read the AppHost", 20));

        var stint = new Stint { Id = Guid.NewGuid(), Who = Denise, Name = "Denise", Kind = StintKinds.Look, StartedAt = Ago(4), Minutes = 25 };
        TicketRules.Sit(state, stint, Ago(4));
        var told = NewsRules.Apply(state, new[] { new News(1, Ago(2), NewsKinds.Ended) { Stint = stint with { EndedAt = Ago(2), Outcome = StintOutcomes.Told } } }, Ago(2)).Single();

        Assert.Contains("told the others", told.Deed);
        Assert.Null(Pull(asked));
        Assert.Equal(0, Pull(asked with { HeardAt = Ago(1) }));
        state.Stints.Add(stint with { Id = Guid.NewGuid(), StartedAt = Ago(1) });
        Assert.Null(Pull(asked with { HeardAt = Ago(0) }));
        Assert.Equal(3, Pull(asked with { Self = Justin, HeardAt = Ago(0) }));
    }

    [Fact]
    public void Signals_AreWhatPeopleRanInto_AndWhatKeptBreaking()
    {
        WorldActivity Act(string who, string action, string summary, int minutes) => new() { PersonaId = Guid.NewGuid(), PersonaName = who, App = "life", Action = action, Summary = summary, Ts = Ago(minutes) };
        var signals = WorksScreen.Signals(new[]
        {
            Act("Mara", PartyTown.World.Desires.Lack.Action, "sell a painting", 30),
            Act("Pieter", "error", "tried to Say something: timed out for message 91", 20),
            Act("Dan", "error", "tried to Say something: timed out for message 92", 10),
            Act("Dan", "error", "only once", 10),
            Act("Eva", PartyTown.World.Desires.Lack.Action, "long ago", 60 * 24 * 3),
        }, Now);

        Assert.Equal(new[] { ("failure", 2), ("lack", 1) }, signals.Select(s => (s.Kind, s.Times)));
        Assert.Contains("Pieter", signals[0].Who);
    }

    [Fact]
    public void ADraft_NeedsATitleAndABody()
    {
        var draft = WorksScreen.ReadDraft(JsonNode.Parse("""{"title":"Nobody can sell a painting","body":"Mara tried.","done_when":"none","kind":"feature"}""") as JsonObject, Denise, "Denise")!;

        Assert.Equal(("Nobody can sell a painting", (string?)null, "feature", false), (draft.Title, draft.DoneWhen, draft.Kind, draft.Ready));
        Assert.Null(WorksScreen.ReadDraft(JsonNode.Parse("""{"title":"x"}""") as JsonObject, Denise, "Denise"));
        Assert.Null(WorksScreen.ReadDraft(null, Denise, "Denise"));
    }

    [Theory]
    [InlineData("pieter", "the back door sticks", true)]
    [InlineData("tracker", "Tracker: The One, on #3, \"Door\": \"why?\"", true)]
    [InlineData("tracker", "Tracker: Justin handed in #31, \"Ferry\"", false)]
    [InlineData("denise", "noted", false)]
    public void AtTheBench_TheyHearPeople_AndWhatIsAboutTheirTicket(string from, string text, bool reaches)
    {
        var stint = new Stint { Who = Denise, Ticket = 3 };
        var sender = from switch { "denise" => Denise, "tracker" => Narrator.PersonaId, _ => Guid.NewGuid() };

        Assert.Equal(reaches, WorksSite.Reaches(new ChatMessage { SenderId = sender, Content = text, SenderType = "user" }, stint));
    }

    [Theory]
    [InlineData(StintKinds.Build, 0.10, 0.20)]
    [InlineData(StintKinds.Build, 0.95, 0.05)]
    [InlineData(StintKinds.Review, 1.20, 0)]
    public void ABench_SpendsNoMoreThanWhatsLeftToday(string kind, double spent, double budget)
        => Assert.Equal(budget, Bench.Budget(kind, new CduAllowance(spent, 1)), 3);
}
