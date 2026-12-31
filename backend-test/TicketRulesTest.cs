using PartyTown.World.Work.Cdu;

namespace BackendTest;

public class TicketRulesTest
{
    private static readonly Guid Denise = Guid.NewGuid();
    private static readonly Guid Justin = Guid.NewGuid();
    private const long T = 1_000_000;

    private static TrackerState Tracker(params Guid[] staff) => new() { Staff = staff.Length == 0 ? new List<Guid> { Denise, Justin } : staff.ToList() };

    private static Ticket File(TrackerState state, string title, bool ready = true, string kind = TicketKinds.Bug)
        => TicketRules.File(state, new TicketDraft(title, "It happened to Mara.", null, kind, null, "Mara", ready), T).Ticket!;

    private static Stint Sit(Guid who, string kind, int? ticket, long at = T, int minutes = 20)
        => new() { Id = Guid.NewGuid(), Who = who, Name = who == Denise ? "Denise" : "Justin", Kind = kind, Ticket = ticket, StartedAt = at, Minutes = minutes };

    [Fact]
    public void Filing_NumbersThem_AndSendsALikeOneToTheOneThatIsThere()
    {
        var state = Tracker();
        var first = File(state, "The café door stays open at night", ready: false);

        var again = TicketRules.File(state, new TicketDraft("the café door stays open at night!", "Same thing.", null, "bug", null, "Pieter"), T);
        var other = File(state, "The library never closes");

        Assert.Equal((1, TicketStatus.Inbox), (first.Number, first.Status));
        Assert.Contains("#1", again.Refusal);
        Assert.Equal(2, other.Number);
        Assert.NotNull(TicketRules.File(state, new TicketDraft(" ", "x", null, "bug", null, "Pieter"), T).Refusal);
    }

    [Fact]
    public void Filing_WhatLandedBefore_MayBeFiledAgain()
    {
        var state = Tracker();
        TicketRules.Stand(File(state, "The café door stays open at night"), TicketStatus.Dropped);

        Assert.Equal(2, File(state, "The café door stays open at night").Number);
    }

    [Fact]
    public void Sitting_TakesTheTicket_AndOnlyOnePersonCan()
    {
        var state = Tracker();
        var door = File(state, "The café door stays open at night");
        var other = File(state, "The library never closes");

        Assert.Null(TicketRules.Sit(state, Sit(Denise, StintKinds.Build, door.Number), T).Refusal);

        Assert.Equal((TicketStatus.Doing, Denise), (door.Status, door.AssigneeId));
        Assert.NotNull(TicketRules.AtBench(state, Denise, T));
        Assert.Contains("with Denise", TicketRules.Sit(state, Sit(Justin, StintKinds.Build, door.Number), T).Refusal);
        Assert.Contains("already", TicketRules.Sit(state, Sit(Denise, StintKinds.Build, other.Number), T).Refusal);
        Assert.Single(state.Stints);
    }

    [Fact]
    public void ARefusedBench_LeavesNoTrace_ButATicketInHandStaysInHand()
    {
        var state = Tracker();
        var door = File(state, "The café door stays open at night");
        var first = Sit(Denise, StintKinds.Build, door.Number);
        TicketRules.Sit(state, first, T);

        TicketRules.Refused(state, first.Id);

        Assert.Equal((TicketStatus.Ready, (Guid?)null, 0, 0), (door.Status, door.AssigneeId, door.Entries.Count, state.Stints.Count));

        var worked = Sit(Denise, StintKinds.Build, door.Number);
        TicketRules.Sit(state, worked, T);
        NewsRules.Apply(state, new[] { new News(1, T + 60_000, NewsKinds.Ended) { Ticket = door.Number, Stint = worked with { EndedAt = T + 60_000, Outcome = StintOutcomes.OutOfTime } } }, T + 60_000);
        var second = Sit(Denise, StintKinds.Build, door.Number, T + 120_000);
        TicketRules.Sit(state, second, T + 120_000);
        TicketRules.Refused(state, second.Id);

        Assert.Equal((TicketStatus.Doing, Denise), (door.Status, door.AssigneeId));
    }

    [Fact]
    public void NobodyReviewsTheirOwn_AndOneReviewerIsEnough()
    {
        var state = Tracker(Denise, Justin, Guid.NewGuid());
        var door = InReview(state);

        Assert.Contains("own work", TicketRules.Sit(state, Sit(Denise, StintKinds.Review, door.Number), T).Refusal);
        Assert.Empty(TicketRules.ToReview(state, Denise, T));
        Assert.Null(TicketRules.Sit(state, Sit(Justin, StintKinds.Review, door.Number), T).Refusal);
        Assert.Empty(TicketRules.ToReview(state, state.Staff[2], T));
        Assert.Contains("already", TicketRules.Sit(state, Sit(state.Staff[2], StintKinds.Review, door.Number), T).Refusal);
    }

    [Fact]
    public void PuttingItDown_AsksTheOne_WhoseAnswerHandsItBackToWhoAsked()
    {
        var state = Tracker();
        var door = File(state, "The café door stays open at night");
        TicketRules.Take(state, door.Number, Denise, "Denise", T);
        TicketRules.PutDown(state, door.Number, Denise, "Denise", "needs a key nobody has", TicketNeeds.TheOne, null, T);

        Assert.Equal((TicketStatus.Waiting, true, false), (door.Status, door.AsksTheOne, TicketRules.Full(state)));
        TicketRules.Comment(state, door.Number, Justin, "Justin", "I wondered too", staff: true, T);
        Assert.Equal(TicketStatus.Waiting, door.Status);
        TicketRules.Comment(state, door.Number, null, TicketRules.TheOne, "Use the spare one.", staff: false, T);
        Assert.Equal((TicketStatus.Doing, (Guid?)Denise, false), (door.Status, door.AssigneeId, door.AsksTheOne));

        Assert.NotNull(TicketRules.PutDown(state, door.Number, Justin, "Justin", "not mine", TicketNeeds.Nothing, null, T).Refusal);
    }

    [Fact]
    public void AnAnswer_ToSomeoneWithOtherWorkInHand_LeavesItForWhoeverTakesIt()
    {
        var state = Tracker();
        var (door, library) = (File(state, "The café door stays open at night"), File(state, "The library never closes"));
        TicketRules.Take(state, door.Number, Denise, "Denise", T);
        TicketRules.PutDown(state, door.Number, Denise, "Denise", "needs a key nobody has", TicketNeeds.TheOne, null, T);
        TicketRules.Take(state, library.Number, Denise, "Denise", T);

        TicketRules.Comment(state, door.Number, null, TicketRules.TheOne, "Use the spare one.", staff: false, T);

        Assert.Equal((TicketStatus.Ready, (Guid?)null), (door.Status, door.AssigneeId));
    }

    [Fact]
    public void WhatWaitsForAnotherTicket_IsTakenOnlyOnceThatLanded()
    {
        var state = Tracker();
        var (parse, fallback) = (File(state, "Dutch day names are not read"), File(state, "Unreadable days fall back silently"));
        TicketRules.Take(state, fallback.Number, Justin, "Justin", T);

        Assert.Contains("Say which", Down(state, fallback, null));
        Assert.Contains("no ticket #9", Down(state, fallback, 9));
        Assert.Null(Down(state, fallback, parse.Number));

        Assert.DoesNotContain(fallback, TicketRules.Takeable(state));
        Assert.Contains("hasn't landed", TicketRules.Take(state, fallback.Number, Denise, "Denise", T).Refusal);

        TicketRules.Take(state, parse.Number, Denise, "Denise", T);
        Assert.Contains("neither would ever start", TicketRules.PutDown(state, parse.Number, Denise, "Denise", "r", TicketNeeds.Another, fallback.Number, T).Refusal);
        Assert.Equal(TicketStatus.Doing, parse.Status);

        var told = NewsRules.Apply(state, new[] { new News(1, T, NewsKinds.Merged) { Ticket = parse.Number, Number = 101 } }, T);

        Assert.Contains(told, t => t.Kind == NewsKinds.Freed && t.Channel!.Contains(fallback.Name));
        Assert.Contains(fallback, TicketRules.Takeable(state));
        Assert.Null(TicketRules.Take(state, fallback.Number, Justin, "Justin", T).Refusal);
        Assert.Contains("nothing to wait for", Down(state, fallback, parse.Number));

        static string? Down(TrackerState state, Ticket ticket, int? first) => TicketRules.PutDown(state, ticket.Number, Justin, "Justin", "builds on it", TicketNeeds.Another, first, T).Refusal;
    }

    [Fact]
    public void WhatPeopleRanInto_GoesBeforeWhatTheTeamFoundItself()
    {
        var state = Tracker();
        var own = TicketRules.File(state, new TicketDraft("The scratch database has no port", "Cannot reach it.", null, TicketKinds.Bug, Denise, "Denise", Ready: true), T).Ticket!;
        var door = File(state, "The café door stays open at night", kind: TicketKinds.Feature);

        Assert.Equal(new[] { door, own }, TicketRules.Takeable(state));
    }

    [Fact]
    public void ARestart_IsToldAsOver_AndNotAsAnOutage()
    {
        var state = Tracker();
        var door = File(state, "The café door stays open at night");
        var stint = Sit(Denise, StintKinds.Build, door.Number);
        TicketRules.Sit(state, stint, T);

        var told = NewsRules.Apply(state, new[] { new News(1, T, NewsKinds.Ended) { Ticket = door.Number, Stint = stint with { EndedAt = T, Outcome = StintOutcomes.Restarted } } }, T).Single();

        Assert.Contains("They work again", told.Channel);
        Assert.Contains("it can go on", told.Deed);
        Assert.Equal((TicketStatus.Doing, (Guid?)Denise), (door.Status, door.AssigneeId));
    }

    [Fact]
    public void WhoeverBuiltOnIt_DoesntReviewIt_UnlessEveryoneDid()
    {
        var third = Guid.NewGuid();
        var state = Tracker(Denise, Justin, third);
        var door = File(state, "The café door stays open at night");
        void Built(Guid who)
        {
            var stint = Sit(who, StintKinds.Build, door.Number);
            NewsRules.Apply(state, new[] { new News(state.News + 1, T, NewsKinds.Ended) { Stint = stint with { EndedAt = T, Outcome = StintOutcomes.PutDown, Commits = 1 } } }, T);
        }
        Built(Denise);
        TicketRules.Take(state, door.Number, Justin, "Justin", T);
        TicketRules.Stand(door, TicketStatus.Review);

        Assert.Empty(TicketRules.ToReview(state, Denise, T));
        Assert.Empty(TicketRules.ToReview(state, Justin, T));
        Assert.Single(TicketRules.ToReview(state, third, T));
        Assert.NotNull(TicketRules.Sit(state, Sit(Denise, StintKinds.Review, door.Number), T).Refusal);

        Built(third);

        Assert.Single(TicketRules.ToReview(state, Denise, T));
        Assert.Empty(TicketRules.ToReview(state, Justin, T));
    }

    [Fact]
    public void MovingByHand_CantClaimWhatThePullRequestDecides()
    {
        var state = Tracker();
        var door = File(state, "The café door stays open at night");

        foreach (var status in new[] { TicketStatus.Review, TicketStatus.Waiting, TicketStatus.Merged, TicketStatus.Live, "done" })
            Assert.NotNull(TicketRules.Move(state, door.Number, status, null, null, TicketRules.TheOne, T).Refusal);
        Assert.NotNull(TicketRules.Move(state, door.Number, TicketStatus.Doing, null, null, TicketRules.TheOne, T).Refusal);
        Assert.Null(TicketRules.Move(state, door.Number, TicketStatus.Doing, Justin, "Justin", TicketRules.TheOne, T).Refusal);
        Assert.Equal(door, TicketRules.InHand(state, Justin));
    }

    [Fact]
    public void WhoLeaves_LeavesTheirTicketsToOthers()
    {
        var state = Tracker();
        var (mine, reviewed) = (File(state, "The café door stays open at night"), InReview(state, "The library never closes"));
        TicketRules.Take(state, mine.Number, Justin, "Justin", T);

        state.Staff = new List<Guid> { Denise };
        TicketRules.Staffed(state, T);

        Assert.Equal((TicketStatus.Ready, (Guid?)null), (mine.Status, mine.AssigneeId));
        Assert.Equal((TicketStatus.Waiting, Denise), (reviewed.Status, reviewed.AssigneeId));
    }

    [Fact]
    public void AStintThatWentQuiet_HoldsNobodyForGood()
    {
        var state = Tracker();
        TicketRules.Sit(state, Sit(Denise, StintKinds.Sort, null, minutes: 20), T);

        Assert.NotNull(TicketRules.AtBench(state, Denise, T + (29 * 60_000)));
        Assert.Null(TicketRules.AtBench(state, Denise, T + (31 * 60_000)));
    }

    [Fact]
    public void WhatMovesToANewWorld_IsWhatNobodyBuiltYet()
    {
        var state = Tracker();
        var (inbox, doing) = (File(state, "The café door stays open at night", ready: false), File(state, "The library never closes"));
        TicketRules.Take(state, doing.Number, Denise, "Denise", T);
        InReview(state, "Nobody can sell a painting");

        var carried = TicketRules.Carried(state, new HashSet<Guid> { Denise });

        Assert.Equal(new[] { inbox, doing }, carried);
        Assert.Equal((TicketStatus.Ready, (Guid?)null), (doing.Status, doing.AssigneeId));
    }

    [Fact]
    public void AHandIn_GoesPastAColleague_ThenToTheOne_ThenIntoTheWorld()
    {
        var state = Tracker();
        var mara = Guid.NewGuid();
        var door = TicketRules.File(state, new TicketDraft("The café door stays open at night", "It let the cold in.", null, "bug", mara, "Mara", Ready: true), T).Ticket!;
        TicketRules.Sit(state, Sit(Denise, StintKinds.Build, 1), T);

        var handed = Hear(state, new News(1, T, NewsKinds.HandedIn) { Ticket = 1, Pr = new PullRequest(131, "u", "pending", false), Title = "Shut it", Body = "It closes at ten." });
        Assert.Equal(TicketStatus.Review, door.Status);
        Assert.Contains("needs a colleague's eyes", handed!.Channel);

        TicketRules.Sit(state, Sit(Justin, StintKinds.Review, 1), T);
        var sentBack = Hear(state, new News(2, T, NewsKinds.Reviewed) { Ticket = 1, Approves = false, Body = "The back door too." });
        Assert.Equal((TicketStatus.Doing, Denise), (door.Status, door.AssigneeId));
        Assert.Contains("Justin wants changes", sentBack!.Channel);

        Hear(state, new News(3, T, NewsKinds.HandedIn) { Ticket = 1, Pr = new PullRequest(131, "u", "pending", false), Title = "Shut both", Body = "Both close." });
        state.Stints.Clear();
        var again = Sit(Justin, StintKinds.Review, 1);
        TicketRules.Sit(state, again, T);
        var approved = Hear(state, new News(4, T, NewsKinds.Reviewed) { Ticket = 1, Approves = true, Body = "Good." });
        Assert.Equal((TicketStatus.Waiting, Denise), (door.Status, approved!.ToId));
        Assert.Contains("Justin approved your work", approved.ToThem);
        var got = Hear(state, new News(5, T, NewsKinds.Ended) { Ticket = 1, Stint = again with { EndedAt = T, Outcome = StintOutcomes.Reviewed } });
        Assert.Contains("approved it", got!.Deed);

        var merged = Hear(state, new News(6, T, NewsKinds.Merged) { Ticket = 1, Number = 131 });
        Assert.Equal(new[] { Denise, Justin }, merged!.Lifted);
        var live = Hear(state, new News(7, T, NewsKinds.Live) { Ticket = 1, Number = 131 });
        Assert.Equal((TicketStatus.Live, mara), (door.Status, live!.ToId));
        Assert.Contains("The café door stays open at night", live.ToThem);
        Assert.Contains("Mara asked for it", live.Channel);
    }

    [Fact]
    public void AHandIn_WithNobodyToReview_GoesStraightToTheOne()
    {
        var state = Tracker(Denise);
        var door = File(state, "The café door stays open at night");
        TicketRules.Take(state, 1, Denise, "Denise", T);

        Hear(state, new News(1, T, NewsKinds.HandedIn) { Ticket = 1, Pr = new PullRequest(131, "u", "pending", false), Title = "Shut it" });

        Assert.Equal(TicketStatus.Waiting, door.Status);
    }

    [Fact]
    public void ChecksThatFail_OrAWordFromTheOne_BringItBackToWhoMadeIt()
    {
        var state = Tracker();
        var door = InReview(state);
        TicketRules.Stand(door, TicketStatus.Waiting);

        var failing = new News(10, T, NewsKinds.Pr) { Ticket = 1, Pr = new PullRequest(131, "u", "failing", false) };
        Assert.Contains("Back to Denise", Hear(state, failing)!.Channel);
        Assert.Equal((TicketStatus.Doing, Denise), (door.Status, door.AssigneeId));
        Assert.Null(Hear(state, failing with { N = 11 }));

        TicketRules.Stand(door, TicketStatus.Waiting);
        Hear(state, new News(12, T, NewsKinds.Word) { Ticket = 1, Body = "And the window?", OnlyComment = true });
        Assert.Equal(TicketStatus.Doing, door.Status);
        Assert.Equal("And the window?", door.Entries.Last().Text);
    }

    [Fact]
    public void AClosedPullRequest_DropsTheTicket_AndSinksItsMakers()
    {
        var state = Tracker();
        var door = InReview(state);

        var told = Hear(state, new News(10, T, NewsKinds.Closed) { Ticket = 1, Number = 131 });

        Assert.Equal(TicketStatus.Dropped, door.Status);
        Assert.Equal(new[] { Denise }, told!.Sunk);
    }

    [Fact]
    public void News_IsHeardOnce()
    {
        var state = Tracker();
        var down = new News(3, T, NewsKinds.Trouble) { Body = "the subscription has ended" };

        Assert.Single(NewsRules.Apply(state, new[] { down }, T));
        Assert.Empty(NewsRules.Apply(state, new[] { down, down with { N = 4 } }, T));
        Assert.Equal(("the subscription has ended", 4L), (state.Trouble, state.News));
        Assert.Contains("work again", Assert.Single(NewsRules.Apply(state, new[] { new News(5, T, NewsKinds.Back) }, T)).Channel);
        Assert.Null(state.Trouble);
    }

    [Fact]
    public void AnIssueOfTheOne_IsReadyToTake_AndGoesWhenItCloses()
    {
        var state = Tracker();

        Hear(state, new News(1, T, NewsKinds.Issue) { Number = 42, Title = "Fix the ferry times", Body = "They're wrong." });
        Hear(state, new News(2, T, NewsKinds.Issue) { Number = 42, Title = "Fix the ferry times", Body = "They're an hour off." });

        var ferry = Assert.Single(state.Tickets);
        Assert.Equal((TicketStatus.Ready, 42, "They're an hour off.", TicketKinds.Bug), (ferry.Status, ferry.Issue, ferry.Body, ferry.Kind));
        Assert.Equal(ferry, TicketRules.Takeable(state).First());
        Hear(state, new News(3, T, NewsKinds.IssueClosed) { Number = 42 });
        Assert.Equal(TicketStatus.Dropped, ferry.Status);
    }

    [Fact]
    public void WhatEnds_IsOnTheTicket_AndIsTheirDeed()
    {
        var state = Tracker();
        var door = File(state, "The café door stays open at night");
        var stint = Sit(Denise, StintKinds.Build, 1);
        TicketRules.Sit(state, stint, T);

        var told = Hear(state, new News(1, T + 600_000, NewsKinds.Ended)
        {
            Ticket = 1, Stint = stint with { Minutes = 0, EndedAt = T + 600_000, Outcome = StintOutcomes.OutOfTime, Commits = 2, Files = 3, Insertions = 40, Deletions = 5, Usd = 0.02, Said = "The latch is in, the test isn't." },
        });

        Assert.Equal((Denise, null), (told!.Who, told.Channel));
        Assert.Contains("worked on #1, \"The café door stays open at night\" for 10 min at the bench and left it unfinished", told.Deed);
        Assert.Equal((0.02, 1, TicketStatus.Doing), (door.Usd, door.Stints, door.Status));
        Assert.Contains("Left off with: The latch is in, the test isn't.", door.Entries.Last().Text);
        Assert.Null(TicketRules.AtBench(state, Denise, T + 600_001));
    }

    [Fact]
    public void WhatComesBackToSomeoneWhoLeft_IsFreeToTake()
    {
        var state = Tracker();
        var pieter = Guid.NewGuid();
        var door = InReview(state);
        state.Staff = new List<Guid> { Justin, pieter };
        TicketRules.Staffed(state, T);
        var sat = Sit(Justin, StintKinds.Review, door.Number);
        TicketRules.Sit(state, sat, T);

        NewsRules.Apply(state, new[] { new News(state.News + 1, T, NewsKinds.Reviewed) { Ticket = door.Number, StintId = sat.Id, Body = "The time is off by one." } }, T);

        Assert.Equal((TicketStatus.Ready, (Guid?)null), (door.Status, door.AssigneeId));
        Assert.Null(TicketRules.Sit(state, Sit(pieter, StintKinds.Build, door.Number), T).Refusal);
    }

    [Theory]
    [InlineData("failing", false, "its checks fail")]
    [InlineData("passing", true, "it no longer fits")]
    public void AnApproval_DoesntSendTheOneWhatCantBeMerged_AndNamesWhoGaveIt(string checks, bool conflicts, string why)
    {
        var state = Tracker();
        var door = InReview(state);
        var sat = Sit(Justin, StintKinds.Review, door.Number);
        TicketRules.Sit(state, sat, T);

        var told = NewsRules.Apply(state, new[]
        {
            new News(state.News + 1, T, NewsKinds.Pr) { Ticket = door.Number, Pr = new PullRequest(7, "u", checks, conflicts) },
            new News(state.News + 2, T, NewsKinds.Reviewed) { Ticket = door.Number, StintId = sat.Id, Approves = true, Body = "Reads well." },
        }, T);

        Assert.Equal((TicketStatus.Doing, (Guid?)Denise), (door.Status, door.AssigneeId));
        Assert.Contains($"Justin approved {door.Name}. But {why}", told[^1].Channel);
        Assert.Contains(door.Entries, e => e.Kind == EntryKinds.Review && e.ById == Justin);
        Assert.DoesNotContain("with the One", told[^1].Channel);
    }

    [Fact]
    public void AReviewThatNeverBegan_StopsHoldingItUp()
    {
        var state = Tracker(Denise, Justin, Guid.NewGuid());
        var door = InReview(state);
        TicketRules.Sit(state, Sit(Justin, StintKinds.Review, door.Number), T);
        var later = T + (long)TimeSpan.FromHours(1).TotalMilliseconds;

        Assert.Single(TicketRules.ToReview(state, state.Staff[2], later));
        Assert.Null(TicketRules.Sit(state, Sit(state.Staff[2], StintKinds.Review, door.Number, later), later).Refusal);
        Assert.Equal(state.Staff[2], door.ReviewerId);
    }

    [Fact]
    public void ATicketOnlyKeepsItsLatestTalk_ButEveryVerdict()
    {
        var state = Tracker();
        var door = InReview(state);
        TicketRules.Note(door, T, Justin, "Justin", EntryKinds.Review, "Wants changes. Early.");
        for (var i = 0; i < 500; i++) TicketRules.Comment(state, door.Number, null, "A stranger", $"line {i}", staff: false, T);

        Assert.Equal(TicketRules.KeptEntries, door.Entries.Count);
        Assert.Equal("line 499", door.Entries[^1].Text);
        Assert.Contains(door.Entries, e => e.Text == "Wants changes. Early.");
    }

    [Fact]
    public void AFullInbox_TakesNothingNew_ButTheTeamStillFiles()
    {
        var state = Tracker();
        for (var i = 0; i < TicketRules.MaxInbox; i++) Assert.Null(TicketRules.File(state, new TicketDraft($"thing{i} breaks{i}", "b", null, "bug", null, "Lena"), T).Refusal);

        Assert.Contains("full", TicketRules.File(state, new TicketDraft("something else entirely", "b", null, "bug", null, "Lena"), T).Refusal);
        Assert.Null(TicketRules.File(state, new TicketDraft("something else entirely", "b", null, "bug", Denise, "Denise", Ready: true), T).Refusal);
    }

    [Fact]
    public void WhatMovesAlong_JoinsWhatTheNewWorldHeardAlready_Once()
    {
        var (old, next) = (Tracker(), Tracker());
        File(old, "The café door stays open at night");
        var asked = new[] { new News(1, T, NewsKinds.Issue) { Number = 9, Title = "The library never closes", Body = "Look into it." } };
        NewsRules.Apply(old, asked, T);
        NewsRules.Apply(next, asked, T);
        var carried = TicketRules.Carried(old, new HashSet<Guid> { Denise });

        TicketRules.Adopt(next, carried);
        TicketRules.Adopt(next, carried);

        Assert.Equal(new[] { "The library never closes", "The café door stays open at night" }, next.Tickets.Select(t => t.Title));
        Assert.Equal(new[] { 1, 2 }, next.Tickets.Select(t => t.Number));
    }

    [Fact]
    public void AReviewWithoutAVerdict_FreesTheReview()
    {
        var state = Tracker();
        var door = InReview(state);
        var stint = Sit(Justin, StintKinds.Review, 1);
        TicketRules.Sit(state, stint, T);

        var told = Hear(state, new News(10, T, NewsKinds.Ended) { Ticket = 1, Stint = stint with { EndedAt = T, Outcome = StintOutcomes.Failed, Error = "the machine ran out of room" } });

        Assert.Equal((TicketStatus.Review, (Guid?)null), (door.Status, door.ReviewerId));
        Assert.Contains("the machine ran out of room", told!.Channel);
    }

    private static Told? Hear(TrackerState state, News news) => NewsRules.Apply(state, new[] { news }, news.At).SingleOrDefault();

    private static Ticket InReview(TrackerState state, string title = "The café door stays open at night")
    {
        var ticket = File(state, title);
        TicketRules.Take(state, ticket.Number, Denise, "Denise", T);
        NewsRules.Apply(state, new[] { new News(state.News + 1, T, NewsKinds.HandedIn) { Ticket = ticket.Number, Pr = new PullRequest(131, "u", "pending", false), Title = "Shut it" } }, T);
        Assert.Equal(TicketStatus.Review, ticket.Status);
        return ticket;
    }
}
