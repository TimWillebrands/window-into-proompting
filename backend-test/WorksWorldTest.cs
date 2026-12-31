using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using BackendTest.Infrastructure;
using Microsoft.Extensions.Configuration;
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
using PartyTown.World.Mind;
using PartyTown.World.Places;
using PartyTown.World.Reflex;
using PartyTown.World.Self;
using PartyTown.World.Work;
using PartyTown.World.Work.Cdu;
using PartyTown.World.Work.Companies;
using PartyTown.World.Work.Markets;

namespace BackendTest;

public partial class WorksWorldTest : IClassFixture<WorksWorldTest.Fixture>
{
    private readonly Fixture _fx;

    public WorksWorldTest(Fixture fx) => _fx = fx;

    private WorksSite Site => _fx.Service<WorksSite>();
    private FakeCdu Cdu => (FakeCdu)_fx.Service<ICdu>();
    private ITrackerGrain Tracker(Guid partyId) => _fx.GrainFactory.GetGrain<ITrackerGrain>(partyId);
    private IWorldClockGrain Clock(Guid partyId) => _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
    private IOccupationGrain Occupation(Guid partyId, Guid who) => _fx.GrainFactory.GetGrain<IOccupationGrain>(WorldKeys.Life(partyId, who));
    private IPersonaSelfGrain Self(Guid partyId, Guid who) => _fx.GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, who));

    private static DateTimeOffset At(int hour) => new(2026, 11, 2, hour, 0, 0, TimeSpan.Zero);

    private Task<Company?> FoundAsync(Guid partyId) => Site.FoundAsync(partyId, $"Vormwerk {Guid.NewGuid():N}", "keeps the Forms");

    private async Task<Company> HireAsync(Guid partyId, params Guid[] staff)
    {
        var company = (await FoundAsync(partyId))!;
        var bodies = (await _fx.GrainFactory.GetGrain<IPlacesGrain>(partyId).GetSnapshotAsync()).Bodies;
        foreach (var who in staff)
        {
            await Occupation(partyId, who).SetAsync(new Occupation
            {
                Title = "Cytheurgist", Workplace = company.Workplace, PlaceId = bodies.Single(b => b.ParticipantId == who).PlaceId,
                Days = Shifts.EveryDay, Start = 0, End = (23 * 60) + 59, CompanyId = company.Id,
            });
            await Occupation(partyId, who).StepAsync(At(12), asleep: false);
        }
        return company;
    }

    private async Task<(Guid Party, Guid Denise, Guid Pieter, Company Company)> WorksAsync()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var company = await HireAsync(partyId, denise, pieter);
        await WatchAsync(partyId);
        return (partyId, denise, pieter, company);
    }

    private async Task<Ticket> FileAsync(Guid partyId, string title = "The café door stays open at night")
        => (await Tracker(partyId).FileAsync(new TicketDraft(title, "It let the cold in on Mara.", "It shuts at closing time.", TicketKinds.Bug, null, "Mara", Ready: true))).Ticket!;

    private Task<WorldActivity> LiveAsync(Guid partyId, Guid who, string choose)
    {
        Scripted.Choose = choose;
        return _fx.GrainFactory.GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, who)).LiveAsync(null);
    }

    private Task WatchAsync(Guid partyId) => Site.WatchAsync(partyId, CancellationToken.None);

    private async Task<Stint> SitAsync(Guid partyId, Guid who, int ticket)
    {
        Assert.Equal("sit", (await LiveAsync(partyId, who, $"#{ticket},")).Action);
        return (await Tracker(partyId).SittingAsync()).Single(s => s.Who == who);
    }

    private async Task<List<ChatMessage>> ChannelAsync(Guid partyId)
        => (await _fx.GrainFactory.GetGrain<IChatGroupGrain>((await Tracker(partyId).GetAsync()).ChannelId!.Value).GetMessagesAsync()).ToList();

    private async Task<LifeContext> ContextAsync(Guid partyId, Guid who)
    {
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var cast = await party.GetCastAsync();
        return new LifeContext(partyId, cast.First(c => c.Id == who), cast, await party.GetChatGroups(), new List<WorldActivity>(), new Noon().GetUtcNow(),
            new Dictionary<Guid, AttentionLook>(), OnShift: (await Occupation(partyId, who).GetAsync()).OnShift);
    }

    private async Task<AppPerception?> PerceiveAsync<TApp>(Guid partyId, Guid who) where TApp : IWorldApp
        => await _fx.Service<IEnumerable<IWorldApp>>().OfType<TApp>().Single().PerceiveAsync(await ContextAsync(partyId, who), CancellationToken.None);

    [Fact]
    public async Task Founding_MakesACompanyWithNoMarket()
    {
        var (partyId, _, _) = await _fx.CreateWorldAsync();

        var company = (await Site.FoundAsync(partyId, "Vormwerk", "keeps the Forms"))!;

        Assert.Equal((CompanyKinds.Cdu, string.Empty), (company.Kind, company.Market));
        Assert.Null(await Site.FoundAsync(partyId, "vormwerk", "x"));
    }

    [Fact]
    public async Task TakingATicket_SitsThemDown_AsThemselves()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        var ticket = await FileAsync(partyId);

        var activity = await LiveAsync(partyId, denise, "Take #1");

        Assert.Equal(("works", "sit"), (activity.App, activity.Action));
        Assert.Contains("work on #1, \"The café door stays open at night\"", activity.Summary);
        var order = Assert.Single(Cdu.Orders, o => o.World == partyId.ToString());
        Assert.Equal(("build", "Denise", denise.ToString(), 1), (order.Kind, order.Engineer.Name, order.Engineer.Id, order.Ticket!.Number));
        Assert.StartsWith("You are Denise.", order.Identity);
        Assert.Equal(new[] { "Pieter" }, order.Colleagues);
        Assert.Contains("It let the cold in on Mara.", order.Brief);
        Assert.Contains("Assignee: you", order.Brief);
        Assert.Contains("What you had in mind when you sat down: get on with it", order.Brief);
        var state = await Tracker(partyId).GetAsync();
        Assert.Equal((TicketStatus.Doing, denise), (state.Tickets.Single().Status, state.Tickets.Single().AssigneeId));
        Assert.Equal(order.Id, Assert.Single(state.Stints).Id.ToString());
        Assert.Equal(ticket.Number, state.Stints[0].Ticket);
    }

    [Fact]
    public async Task ABenchThatRefuses_GivesTheTicketBack_AndTheyKnowWhy()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await FileAsync(partyId);
        Cdu.Refuses = "The other bench is busy.";
        try
        {
            var activity = await LiveAsync(partyId, denise, "Take #1");
            Assert.Equal("hold", activity.Action);
            Assert.Contains("The other bench is busy.", activity.Summary);
        }
        finally { Cdu.Refuses = null; }

        var state = await Tracker(partyId).GetAsync();
        Assert.Equal((TicketStatus.Ready, 0), (state.Tickets.Single().Status, state.Stints.Count));
    }

    [Fact]
    public async Task ABenchThatGivesNoAnswer_IsNotTakenForANo()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await FileAsync(partyId);
        Cdu.Silent = true;
        try { Assert.Contains("hasn't answered yet", (await LiveAsync(partyId, denise, "Take #1")).Summary); }
        finally { Cdu.Silent = false; }

        var state = await Tracker(partyId).GetAsync();
        Assert.Equal((TicketStatus.Doing, 1), (state.Tickets.Single().Status, state.Stints.Count));
        Assert.Equal(1, Cdu.Orders.Count(o => o.World == partyId.ToString()));
    }

    [Fact]
    public async Task AtTheBench_LifeLeavesThemBe_AndTheChannelReachesThemThere()
    {
        var (partyId, denise, pieter, _) = await WorksAsync();
        await FileAsync(partyId);
        var stint = await SitAsync(partyId, denise, 1);
        await WatchAsync(partyId);
        var channel = (await Tracker(partyId).GetAsync()).ChannelId!.Value;
        var room = _fx.GrainFactory.GetGrain<IChatGroupGrain>(channel);

        await room.SendNewMessageAsync(pieter, "the back door sticks too", null, null);
        await room.SendNewMessageAsync(denise, "noted", null, null);
        await WatchAsync(partyId);
        await WatchAsync(partyId);

        Assert.Equal((stint.Id, "Pieter", "the back door sticks too"), Assert.Single(Cdu.Words, w => w.Stint == stint.Id));
        await Clock(partyId).UpdateAsync(true, 30, 12);
        var reflex = _fx.GrainFactory.GetGrain<IPersonaReflexGrain>(WorldKeys.Life(partyId, denise));
        var verdict = await reflex.PerceiveAsync(new Percept(PerceptKind.Line, pieter, "Pieter", "denise?", channel, Named: true));
        Assert.Contains("at the bench", verdict.Note);
        await Clock(partyId).UpdateAsync(false, null, null);
    }

    [Fact]
    public async Task TheTeamChannel_HoldsWhoWorksThere_AndIsntACommonGroupChat()
    {
        var (partyId, denise, pieter, company) = await WorksAsync();
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var channel = (await party.GetChatGroups()).Single(g => g.CompanyId == company.Id);

        Assert.Equal(new[] { denise, pieter }.Order(), channel.MemberIds!.Order());
        await Assert.ThrowsAsync<ConversationRefused>(() => Conversations.LeaveAsync(_fx.GrainFactory, partyId, denise, channel.Id));
        await Assert.ThrowsAsync<ConversationRefused>(() => Conversations.InviteAsync(_fx.GrainFactory, partyId, denise, channel.Id, pieter));
        Assert.DoesNotContain((await PerceiveAsync<MessengerApp>(partyId, denise))!.Affordances, a => a.TargetId == channel.Id);
        Assert.Contains((await PerceiveAsync<WorksApp>(partyId, denise))!.Affordances, a => a.Verb == WorksScreen.VerbSay && a.TargetId == channel.Id);
    }

    [Fact]
    public async Task Newcomers_AreToldTheSecretOnce()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await WatchAsync(partyId);

        Mock.Get(_fx.Service<IMemoryRepository>()).Verify(m => m.AppendStanceAsync(partyId, denise,
            It.Is<StanceTargetSpec>(t => t.ConceptDisplay == "Cytheurgy"), It.IsAny<double>(), It.IsAny<string>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhatTheySayFromTheBench_IsInTheChannelWordForWord_AndInTheirMind()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await FileAsync(partyId);
        var stint = await SitAsync(partyId, denise, 1);

        var said = Cdu.Call(partyId, stint.Id, "team_say", new { text = "Denise: za en zo gives mon-fri, not every day." });
        await WatchAsync(partyId);
        await Until(() => Cdu.Answers.ContainsKey(said));

        Assert.False(Cdu.Answers[said].Refused);
        Assert.Contains(await ChannelAsync(partyId), m => m.SenderId == denise && m.Content == "za en zo gives mon-fri, not every day.");
        var mind = await _fx.GrainFactory.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, denise)).GetAsync();
        Assert.Contains(mind.Entries, e => e.Kind == MindKinds.Said && e.Text.Contains("mon-fri"));
    }

    [Fact]
    public async Task ACallFromTheBench_IsDoneAsThem_AndAnswered()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await FileAsync(partyId);
        var stint = await SitAsync(partyId, denise, 1);

        var comment = Cdu.Call(partyId, stint.Id, "ticket_comment", new { text = "The latch is missing." });
        var filed = Cdu.Call(partyId, stint.Id, "ticket_file", new { title = "The library never closes", body = "Its clock stands still.", done_when = "It closes.", kind = "bug" });
        var sorting = Cdu.Call(partyId, stint.Id, "ticket_sort", new { number = 1, decision = "drop", reason = "no" });
        var stranger = Cdu.Call(partyId, Guid.NewGuid(), "ticket_comment", new { number = 1, text = "hi" });
        var late = Cdu.Call(partyId, stint.Id, "ticket_comment", new { text = "Too late." }, expiresAt: 1);
        await WatchAsync(partyId);
        await Until(() => Cdu.Answers.ContainsKey(comment) && Cdu.Answers.ContainsKey(filed) && Cdu.Answers.ContainsKey(sorting) && Cdu.Answers.ContainsKey(stranger));

        var state = await Tracker(partyId).GetAsync();
        var said = Assert.Single(state.Tickets[0].Entries, e => e.Kind == EntryKinds.Comment);
        Assert.Equal((denise, "The latch is missing."), (said.ById, said.Text));
        Assert.Equal((TicketStatus.Ready, "Denise"), (state.Tickets[1].Status, state.Tickets[1].Reporter));
        Assert.Contains("#2", Cdu.Answers[filed].Text);
        Assert.True(Cdu.Answers[sorting].Refused);
        Assert.True(Cdu.Answers[stranger].Refused);
        Assert.False(Cdu.Answers.ContainsKey(late));
        await WatchAsync(partyId);
        Assert.Single((await Tracker(partyId).GetAsync()).Tickets[0].Entries, e => e.Kind == EntryKinds.Comment);
    }

    [Fact]
    public async Task ACommentByThePlayer_ReachesWhoeverIsOnIt()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await FileAsync(partyId);
        var stint = await SitAsync(partyId, denise, 1);

        await Site.CommentAsync(partyId, 1, null, TicketRules.TheOne, "Leave the lock alone.", CancellationToken.None);

        Assert.Equal((stint.Id, "the One", "(a comment on ticket #1) Leave the lock alone."), Assert.Single(Cdu.Words, w => w.Stint == stint.Id));
    }

    [Fact]
    public async Task WhatEnds_IsTheirDeed_InTheFeedAndInTheirMind()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await Clock(partyId).UpdateAsync(null, null, null, mind: true);
        await FileAsync(partyId);
        var stint = await SitAsync(partyId, denise, 1);

        Cdu.Tell(partyId, NewsKinds.HandedIn, new { stint = stint.Id, ticket = 1, pr = Pr(131), title = "Shut the café door", body = "It shuts." });
        Cdu.Tell(partyId, NewsKinds.Ended, new { stint = Ended(stint, StintOutcomes.HandedIn) });
        await WatchAsync(partyId);

        var did = Assert.Single(await Clock(partyId).GetActivitiesAsync(50, denise), a => a.Action == NewsKinds.Ended);
        Assert.Contains("handed in #1", did.Summary);
        Assert.Empty(await Tracker(partyId).SittingAsync());
        Assert.Contains((await _fx.GrainFactory.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, denise)).GetAsync()).Entries, e => e.Kind == MindKinds.Deed && e.Text.Contains("handed in #1"));
        Assert.Contains(await ChannelAsync(partyId), m => m.Content!.StartsWith("Tracker: Denise handed in #1", StringComparison.Ordinal));
        Assert.Contains((await PerceiveAsync<WorksApp>(partyId, (await Tracker(partyId).GetAsync()).Staff.Single(id => id != denise)))!.Affordances, a => a.Verb == "review:1");
    }

    [Fact]
    public async Task AMerge_LiftsWhoeverMadeIt_AndStaysWithThem()
    {
        var (partyId, denise, pieter, company) = await WorksAsync();
        await FileAsync(partyId);
        var stint = await SitAsync(partyId, denise, 1);
        var (hers, his) = ((await Self(partyId, denise).GetStateAsync()).Valence, (await Self(partyId, pieter).GetStateAsync()).Valence);

        Cdu.Tell(partyId, NewsKinds.HandedIn, new { stint = stint.Id, ticket = 1, pr = Pr(131), title = "Shut it", body = "It shuts." });
        Cdu.Tell(partyId, NewsKinds.Merged, new { ticket = 1, pr = 131, sha = "s" });
        await WatchAsync(partyId);

        Assert.True((await Self(partyId, denise).GetStateAsync()).Valence > hers);
        Assert.Equal(his, (await Self(partyId, pieter).GetStateAsync()).Valence);
        Mock.Get(_fx.Service<IMemoryRepository>()).Verify(m => m.CaptureAsync(
            It.Is<Moment>(x => x.PartyId == partyId && x.ThreadId == company.Id && x.Present.Single().Id == denise && x.Lines.Single().Text.Contains("The One merged #1")),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BenchesThatAreDown_AreSaidSo_WithTheReason_AndNobodySitsDown()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        await FileAsync(partyId);
        Assert.Contains((await PerceiveAsync<WorksApp>(partyId, denise))!.Affordances, a => a.Verb == "build:1");

        Cdu.Tell(partyId, NewsKinds.Trouble, new { status = 403, text = "The subscription has ended" });
        await WatchAsync(partyId);

        var work = (await PerceiveAsync<WorksApp>(partyId, denise))!;
        Assert.Contains("The reason they give: \"The subscription has ended\"", work.Block);
        Assert.DoesNotContain(work.Affordances, a => a.Verb!.StartsWith("build", StringComparison.Ordinal) || a.Verb == WorksScreen.VerbSort);
        Assert.Contains(work.Affordances, a => a.Verb == WorksScreen.VerbFile);
        Assert.Contains(await ChannelAsync(partyId), m => m.Content!.Contains("The subscription has ended"));

        Cdu.Tell(partyId, NewsKinds.Back, new { });
        await WatchAsync(partyId);
        Assert.Contains((await PerceiveAsync<WorksApp>(partyId, denise))!.Affordances, a => a.Verb == "build:1");
    }

    [Fact]
    public async Task NewsThatCantBeRead_IsSkipped_AndTheRestIsHeard()
    {
        var (partyId, _, _, _) = await WorksAsync();
        Cdu.Tell(partyId, NewsKinds.Ended, new { stint = new { id = 5, engineer = "nobody" } });
        Cdu.Tell(partyId, NewsKinds.Trouble, new { status = 402, text = "no credit" });

        await WatchAsync(partyId);

        Assert.Equal("no credit", (await Tracker(partyId).GetAsync()).Trouble);
    }

    [Fact]
    public async Task WhatTwoReadersGet_IsHeardByTheFirst_AndNeverTakenBack()
    {
        var (partyId, _, _, _) = await WorksAsync();
        var news = new List<News> { new(1, 1, NewsKinds.Trouble) { Body = "no credit" } };

        var first = await Tracker(partyId).HeardAsync(news, 3);
        var second = await Tracker(partyId).HeardAsync(news, 2);

        Assert.Equal((1, 0L), (first.Told.Count, first.After));
        Assert.Equal((0, 3L), (second.Told.Count, second.After));
        Assert.Equal(3, (await Tracker(partyId).GetAsync()).News);
    }

    [Fact]
    public async Task ABenchServiceThatStartsOver_IsReadFromItsStart()
    {
        var (partyId, _, _, _) = await WorksAsync();
        Cdu.Tell(partyId, NewsKinds.Trouble, new { status = 403, text = "x" });
        Cdu.Tell(partyId, NewsKinds.Back, new { });
        await WatchAsync(partyId);
        Cdu.Forget(partyId);
        Cdu.Tell(partyId, NewsKinds.Trouble, new { status = 402, text = "no credit" });

        await WatchAsync(partyId);
        await WatchAsync(partyId);

        Assert.Equal("no credit", (await Tracker(partyId).GetAsync()).Trouble);
    }

    [Fact]
    public async Task Filing_IsWrittenByThem_AndSitsInTheInbox()
    {
        var (partyId, denise, _, _) = await WorksAsync();
        Scripted.Json = new JsonObject { ["title"] = "Nobody can sell a painting", ["body"] = "Mara tried at the market.", ["done_when"] = "A painting changes hands.", ["kind"] = "feature" };

        var activity = await LiveAsync(partyId, denise, "File a ticket");

        Assert.Equal("file", activity.Action);
        var ticket = Assert.Single((await Tracker(partyId).GetAsync()).Tickets);
        Assert.Equal((TicketStatus.Inbox, denise, "A painting changes hands."), (ticket.Status, ticket.ReporterId, ticket.DoneWhen));
    }

    [Fact]
    public async Task InTheTeamChannel_TheySeeWhereTheWorkStands_AndNowhereElse()
    {
        var (partyId, denise, pieter, _) = await WorksAsync();
        await FileAsync(partyId);
        var dm = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetOrCreateDirectChatAsync(denise, pieter);
        var channel = (await Tracker(partyId).GetAsync()).ChannelId!.Value;

        var facts = await Site.ChannelFactsAsync(partyId, channel, denise, "Denise", At(12), CancellationToken.None);

        Assert.Contains("#1, \"The café door stays open at night\"", facts);
        Assert.Empty(await Site.ChannelFactsAsync(partyId, dm.Id, denise, "Denise", At(12), CancellationToken.None));
    }

    [Fact]
    public async Task TheWork_IsASecret_NobodyElseSeesIt()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);

        Assert.Contains("you build the world you live in", (await PerceiveAsync<WorksApp>(partyId, denise))!.Block);
        Assert.Null(await PerceiveAsync<WorksApp>(partyId, pieter));
        Assert.Null(await PerceiveAsync<DeskApp>(partyId, denise));
        var work = (await PerceiveAsync<WorkApp>(partyId, denise))!;
        Assert.DoesNotContain(work.Affordances, a => a.Verb == "work");
        Assert.Contains(work.Affordances, a => a.Verb == "leave");
    }

    [Fact]
    public async Task OffShift_IsAGlanceWithNothingToDo()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        var company = (await FoundAsync(partyId))!;
        await _fx.Service<Desks>().HireAsync(partyId, company.Id, denise, "Cytheurgist", Shifts.EveryDay, 13 * 60, 14 * 60);

        var glance = (await PerceiveAsync<WorksApp>(partyId, denise))!;

        Assert.Empty(glance.Affordances);
        Assert.DoesNotContain("you build the world", glance.Block);
    }

    [Fact]
    public async Task AShift_IsRememberedAsWorkOnTheWorld_InTheirOwnWords()
    {
        var (partyId, denise, _, company) = await WorksAsync();
        await FileAsync(partyId, "Beds give no rest 9e2");
        var stint = await SitAsync(partyId, denise, 1);
        Cdu.Tell(partyId, NewsKinds.Ended, new { stint = Ended(stint, StintOutcomes.OutOfTime) });
        await WatchAsync(partyId);
        var job = (await Occupation(partyId, denise).GetAsync()).Job!;
        var days = ActivatorUtilities.CreateInstance<WorkDays>(_fx.Cluster.GetSiloServiceProvider());
        const string mine = "Nobody here sleeps well because no bed gives rest. I mean to change that.";
        Scripted.Memory = mine;

        var kept = await days.RememberAsync(partyId, denise, job, "2026-11-02", stint.StartedAt - 1000, stint.StartedAt + 3_600_000);

        Assert.Equal(mine, kept);
        var asked = Assert.Single(Scripted.Shifts, s => s.User.Contains("9e2"));
        Assert.Contains("stay at the bench", asked.System);
        Assert.Contains("on \"Beds give no rest 9e2\" (Mara brought it up)", asked.User);
        Mock.Get(_fx.Service<IMemoryRepository>()).Verify(m => m.CaptureAsync(
            It.Is<Moment>(x => x.PartyId == partyId && x.Source == MomentSources.Work && x.ThreadId == company.Id && x.Lines.Single().Text.EndsWith(mine)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ADay_IsHandedWhereTheWorkStands_AndOnlyTheirs()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        await FileAsync(partyId);
        await Tracker(partyId).SitAsync(new Stint { Id = Guid.NewGuid(), Who = denise, Name = "Denise", Kind = StintKinds.Build, Ticket = 1, StartedAt = At(9).ToUnixTimeMilliseconds(), Minutes = 5 });
        var company = await HireAsync(partyId, denise);

        await Self(partyId, denise).GetPresenceAsync(withDay: true);
        await Self(partyId, pieter).GetPresenceAsync(withDay: true);

        var hers = Assert.Single(Scripted.Days, d => d.User.Contains($"At work ({company.Name}: keeps the Forms)"));
        Assert.Contains("You are Denise.", hers.System);
        Assert.Contains("In hand: #1, \"The café door stays open at night\"", hers.User);
    }

    private static object Pr(int number) => new { number, url = "u", title = "t", state = "OPEN", draft = true, checks = "pending", conflicts = false };

    private static object Ended(Stint s, string outcome) => new
    {
        id = s.Id, world = "w", kind = s.Kind, engineer = new { id = s.Who, name = s.Name }, ticket = s.Ticket, startedAt = s.StartedAt, endedAt = s.StartedAt + 600_000,
        outcome, usd = 0.01, commits = new[] { new { sha = "a", subject = "b" } }, stat = new { files = 1, insertions = 2, deletions = 3 },
    };

    private static async Task Until(Func<bool> met)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!met() && DateTime.UtcNow < deadline) await Task.Delay(20);
        Assert.True(met());
    }

    public sealed class FakeCdu : ICdu
    {
        private readonly ConcurrentDictionary<Guid, List<CduEntry>> _news = new();
        private int _calls;

        public readonly ConcurrentQueue<CduOrder> Orders = new();
        public readonly ConcurrentQueue<(Guid Stint, string From, string Text)> Words = new();
        public readonly ConcurrentDictionary<string, (string Text, bool Refused)> Answers = new();
        public volatile string? Refuses;
        public volatile bool Silent;

        public bool Enabled => true;

        public void Tell(Guid world, string kind, object data)
        {
            var news = _news.GetOrAdd(world, _ => new List<CduEntry>());
            lock (news) news.Add(new CduEntry(news.Count + 1, 1, kind, kind, world.ToString(), JsonSerializer.SerializeToElement(data)));
        }

        public string Call(Guid world, Guid stint, string tool, object args, long expiresAt = long.MaxValue)
        {
            var id = $"c{Interlocked.Increment(ref _calls)}";
            Tell(world, NewsKinds.Call, new { id, tool, stint, args, expiresAt });
            return id;
        }

        public void Forget(Guid world) => _news.TryRemove(world, out _);

        public Task<CduStatus> StatusAsync(CancellationToken ct) => Task.FromResult(new CduStatus("careful", new List<CduBench>(), new CduAllowance(0.1, 1), null));

        public Task<CduFeed> FeedAsync(Guid world, long news, long lines, TimeSpan wait, string? running, CancellationToken ct)
        {
            var all = _news.GetOrAdd(world, _ => new List<CduEntry>());
            lock (all) return Task.FromResult(new CduFeed(all.Where(n => n.N > news).ToList(), new List<CduEntry>(), new CduCursor(all.Count, 0)));
        }

        public Task<CduStint> SitAsync(CduOrder order, CancellationToken ct)
        {
            if (Refuses is { } why) throw new CduException(why, 409, "busy");
            Orders.Enqueue(order);
            if (Silent) throw new CduException("timed out");
            return Task.FromResult(new CduStint(order.Id, order.World, order.Kind, order.Engineer, order.Ticket?.Number, null, null, 1, null, null, 0, null, null, null, null));
        }

        public Task SayAsync(Guid stint, string from, string text, CancellationToken ct)
        {
            Words.Enqueue((stint, from, text));
            return Task.CompletedTask;
        }

        public Task StopAsync(Guid stint, CancellationToken ct) => Task.CompletedTask;

        public Task<List<CduEntry>> LinesAsync(Guid stint, long after, CancellationToken ct) => Task.FromResult(new List<CduEntry>());

        public Task AnswerAsync(string call, string text, bool refused, CancellationToken ct)
        {
            Answers[call] = (text, refused);
            return Task.CompletedTask;
        }
    }

    public sealed class Scripted : IWorldLlm
    {
        public static volatile string? Choose;
        public static readonly ConcurrentQueue<(string System, string User)> Days = new();
        public static volatile string Memory = "none";
        public static readonly ConcurrentQueue<(string System, string User)> Shifts = new();
        public static volatile JsonObject? Json;

        public Task<string?> CompleteAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
            => Task.FromResult<string?>(null);

        public Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null, IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        {
            if (system.Contains("ordinary day today")) Days.Enqueue((system, user));
            if (system.Contains("just ended"))
            {
                Shifts.Enqueue((system, user));
                return Task.FromResult<JsonObject?>(new JsonObject { ["memory"] = Memory });
            }
            if (system.Contains("You're filing a ticket")) return Task.FromResult(Json);
            if (user.Contains("# What you've decided"))
                return Task.FromResult<JsonObject?>(new JsonObject { [LifeChoice.Aside] = "scripted", ["intent"] = "get on with it" });
            return Task.FromResult<JsonObject?>(null);
        }

        public IWorldLlm For(Guid personaId) => this;
    }

    private sealed class Noon : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    public sealed class Fixture : IAsyncLifetime
    {
        public TestCluster Cluster { get; private set; } = null!;

        public IGrainFactory GrainFactory => Cluster.GrainFactory;

        public T Service<T>() where T : notnull => Cluster.GetSiloServiceProvider().GetRequiredService<T>();

        public Task InitializeAsync()
        {
            var builder = new TestClusterBuilder(1);
            builder.AddSiloBuilderConfigurator<SiloConfigurator>();
            Cluster = builder.Build();
            return Cluster.DeployAsync();
        }

        public Task DisposeAsync() => Cluster.DisposeAsync().AsTask();

        public async Task<(Guid PartyId, Guid Denise, Guid Pieter)> CreateWorldAsync()
        {
            var (partyId, denise, pieter) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var personas = GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty);
            await personas.AddPersona(new Persona(denise, "Denise", "You are Denise.", "A hacker."));
            await personas.AddPersona(new Persona(pieter, "Pieter", "You are Pieter.", "An architect."));
            var participants = new List<PartyParticipant>
            {
                new() { Id = denise, Name = "Denise", Driver = DriverKind.LLM },
                new() { Id = pieter, Name = "Pieter", Driver = DriverKind.LLM },
            };
            await GrainFactory.GetGrain<IPartyRootGrain>(Guid.Empty).AddParty(new PartyInfo { Id = partyId, Name = "world", Participants = participants });
            await GrainFactory.GetGrain<IPartyGrain>(partyId).SetParticipants(participants);
            return (partyId, denise, pieter);
        }

        private sealed class SiloConfigurator : ISiloConfigurator
        {
            public void Configure(ISiloBuilder siloBuilder)
            {
                siloBuilder.ConfigureDefaults();
                siloBuilder.ConfigureServices(services =>
                {
                    services.AddSingleton<TimeProvider, Noon>();
                    services.AddSingleton<IWorldLlm, Scripted>();
                    services.AddSingleton(Mock.Of<IStanceConsolidator>());
                    services.AddSingleton<ConsolidationService>();
                    services.AddSingleton<WorldMemory>();
                    services.AddSingleton<ISystemOneJudge>(new MenuJudge(() => Scripted.Choose));
                    services.AddSingleton<Workplaces>();
                    services.AddSingleton<Responsibilities>();
                    services.AddSingleton<MarketFeeds>();
                    services.AddSingleton<Desks>();
                    services.AddSingleton<ICdu, FakeCdu>();
                    services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
                    services.AddSingleton<WorksSite>();
                    services.AddSingleton<PlayerAuto>();
                    services.AddSingleton<WorldMove>();
                    services.AddSingleton<IWorldApp, WorksApp>();
                    services.AddSingleton<IWorldApp, MessengerApp>();
                    services.AddSingleton<IWorldApp, DeskApp>();
                    services.AddSingleton<IWorldApp, WorkApp>();
                });
            }
        }
    }
}
