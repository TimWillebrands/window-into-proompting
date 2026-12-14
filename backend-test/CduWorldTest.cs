using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BackendTest.Infrastructure;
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
using PartyTown.World.Work;
using PartyTown.World.Work.Cdu;
using PartyTown.World.Work.Companies;
using PartyTown.World.Work.Markets;

namespace BackendTest;

public partial class CduWorldTest : IClassFixture<CduWorldTest.Fixture>
{
    private readonly Fixture _fx;

    public CduWorldTest(Fixture fx) => _fx = fx;

    private Cytheurgy Site => _fx.Service<Cytheurgy>();
    private FakeCdu Cdu => (FakeCdu)_fx.Service<ICdu>();
    private ICduGrain Grain(Guid partyId) => _fx.GrainFactory.GetGrain<ICduGrain>(partyId);

    private static DateTimeOffset At(int hour) => new(2026, 11, 2, hour, 0, 0, TimeSpan.Zero);

    private async Task<Company> HireAsync(Guid partyId, Guid who, int start = 0, int end = 23 * 60 + 59)
    {
        var company = (await Site.FoundAsync(partyId, $"Vormwerk {Guid.NewGuid():N}", "keeps the Forms"))!;
        await _fx.Service<Desks>().HireAsync(partyId, company.Id, who, "Cytheurgist", Shifts.EveryDay, start, end);
        await StepAsync(partyId, who, 12);
        return company;
    }

    private Task StepAsync(Guid partyId, Guid who, int hour)
        => _fx.GrainFactory.GetGrain<IOccupationGrain>(WorldKeys.Life(partyId, who)).StepAsync(At(hour), asleep: false);

    private Task<WorldActivity> LiveAsync(Guid partyId, Guid who, string choose)
    {
        Scripted.Choose = choose;
        return _fx.GrainFactory.GetGrain<IPersonaLifeGrain>(WorldKeys.Life(partyId, who)).LiveAsync(null);
    }

    private Task WatchAsync(Guid partyId) => Site.WatchAsync(partyId, CancellationToken.None);

    private async Task<List<WorldActivity>> ToldAsync(Guid partyId)
        => (await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).GetActivitiesAsync(50, null)).Where(a => a.App == CduScreen.AppId).ToList();

    [Fact]
    public async Task Founding_MakesACduCompanyWithNoMarket()
    {
        var (partyId, _, _) = await _fx.CreateWorldAsync();

        var company = (await Site.FoundAsync(partyId, "Vormwerk", "keeps the Forms"))!;

        Assert.Equal((CompanyKinds.Cdu, string.Empty), (company.Kind, company.Market));
        Assert.Null(await Site.FoundAsync(partyId, "vormwerk", "x"));
    }

    [Fact]
    public async Task Life_TalkingOnShift_ReachesTheCduAsThem()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);

        var activity = await LiveAsync(partyId, denise, "Hand the CDU");

        Assert.Equal(("cdu", "talk"), (activity.App, activity.Action));
        var talk = Assert.Single(Cdu.Talks, t => t.From.Id == denise.ToString());
        Assert.Equal(("Denise", "Keep the doors shut", "talk", "big-one"), (talk.From.Name, talk.Text, talk.Kind, talk.Model));
        var said = Assert.Single((await Grain(partyId).GetAsync()).Exchanges);
        Assert.Equal((CduRules.Queued, denise, "big-one"), (said.Status, said.SpeakerId, said.Model));
    }

    [Fact]
    public async Task Life_WritingOnTheSharedDesk_OpensAForm_ThenMarksIt_EachChangeWithTheirNameAndTime()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);
        var desk = _fx.GrainFactory.GetGrain<PartyTown.World.Desk.IDeskGrain>(partyId);
        Scripted.Form = """{"form": "denise's kamidana water", "statuses": ["not-done", "done"], "entry": "change the water and salt", "status": "", "due": "13:45"}""";

        var wrote = await LiveAsync(partyId, denise, "Write on the shared desk");

        Assert.Equal(("shared-desk", "desk"), (wrote.App, wrote.Action));
        Assert.Contains("opened \"denise's kamidana water\" (not-done / done)", wrote.Summary);
        var form = Assert.Single((await desk.GetAsync()).Forms);
        var item = Assert.Single(form.Items);
        Assert.Equal(("Denise", "change the water and salt", "not-done", "Denise"), (form.By, item.Text, item.Status, item.History.Single().By));
        Assert.Equal("13:45", DateTimeOffset.FromUnixTimeMilliseconds(item.Due!.Value).ToLocalTime().ToString("HH:mm"));

        var seen = (await PerceiveAsync<PartyTown.World.Desk.SharedDeskApp>(partyId, denise))!;
        Assert.Contains("\"denise's kamidana water\", opened by you (not-done / done)", seen.Block);
        Assert.Contains("- [not-done] change the water and salt, for ", seen.Block);
        var mark = Assert.Single(seen.Affordances, a => a.TargetId == item.Id);
        Assert.Equal("Mark \"change the water and salt\" on \"denise's kamidana water\" done (it stands at not-done)", mark.Label);

        var marked = await LiveAsync(partyId, denise, "Mark \"change the water");

        Assert.Equal(("shared-desk", "desk"), (marked.App, marked.Action));
        var history = (await desk.GetAsync()).Forms.Single().Items.Single().History;
        Assert.Equal(2, history.Count);
        Assert.Equal((PartyTown.World.Desk.DeskRules.StatusChanged, "not-done", "done", "Denise"), (history[1].What, history[1].From, history[1].To, history[1].By));
    }

    [Fact]
    public async Task Life_WritingOnTheSharedDesk_AnEntryAlreadyThere_IsMovedNotWrittenTwice()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);
        var desk = _fx.GrainFactory.GetGrain<PartyTown.World.Desk.IDeskGrain>(partyId);
        var form = await desk.EnsureAsync("mixer cable checklist", new List<string> { "open", "done", "blocked" }, 1, "Justin Ruysch");
        await desk.AddAsync(form.Id, "unplug the main cable", null, null, 2, "Justin Ruysch");
        Scripted.Form = """{"form": "Mixer cable checklist", "statuses": [], "entry": "Unplug the main cable", "status": "Blocked", "due": ""}""";

        var wrote = await LiveAsync(partyId, denise, "Write on the shared desk");

        Assert.Contains("marked \"unplug the main cable\" on \"mixer cable checklist\" blocked", wrote.Summary);
        var item = (await desk.GetAsync()).Forms.Single().Items.Single();
        Assert.Equal(("blocked", 2, "Denise"), (item.Status, item.History.Count, item.History[1].By));
        Assert.Contains("open / done / blocked", Scripted.Writes.Last().User);
    }

    [Fact]
    public async Task Life_Asking_ReachesTheCduAsAQuestion()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);

        var activity = await LiveAsync(partyId, denise, "Ask the CDU");

        Assert.Equal(("cdu", "ask"), (activity.App, activity.Action));
        Assert.Equal("ask", Cdu.Talks.Last(t => t.From.Id == denise.ToString()).Kind);
    }

    [Fact]
    public async Task Life_WritingToASpentCdu_ParksIt_UnsentAndOnTheirDesk()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var company = await HireAsync(partyId, denise);
        await _fx.Service<Desks>().HireAsync(partyId, company.Id, pieter, "Cytheurgist", Shifts.EveryDay, 0, 23 * 60 + 59);
        var heard = Cdu.Talks.Count;
        Cdu.Spent = 5f;
        try
        {
            var activity = await LiveAsync(partyId, denise, "Hand the CDU");

            Assert.Equal("park", activity.Action);
            Assert.Equal(heard, Cdu.Talks.Count);
            var parked = Assert.Single((await Grain(partyId).GetAsync()).Exchanges);
            Assert.Equal((CduRules.Parked, "Keep the doors shut"), (parked.Status, parked.Text));
            var desk = (await PerceiveAsync(partyId, denise))!;
            Assert.Contains("Parked on your desk, unsent", desk.Block);
            Assert.Contains("You share this CDU with", desk.Block);
            Assert.DoesNotContain(desk.Affordances, a => a.Verb is CduScreen.VerbTalk or CduScreen.VerbAsk);
        }
        finally { Cdu.Spent = 0.5f; }
    }

    [Fact]
    public async Task News_AReply_ReachesOnlyTheSpeaker_AndTheirWordsAreAnswered()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var company = await HireAsync(partyId, denise);
        await _fx.Service<Desks>().HireAsync(partyId, company.Id, pieter, "Cytheurgist", Shifts.EveryDay, 0, 23 * 60 + 59);
        await LiveAsync(partyId, denise, "Hand the CDU");
        var turn = Cdu.Talks.Last(t => t.From.Id == denise.ToString());

        Cdu.Tell("replied", "I moved two Forms.\n\nWhich room first?", new { turn = turn.Id, asked = true, commits = 2 });
        await WatchAsync(partyId);
        await WatchAsync(partyId);

        var said = Assert.Single((await Grain(partyId).GetAsync()).Exchanges);
        Assert.Equal((CduRules.Done, true, 2), (said.Status, said.Asked, said.Commits));
        var told = Assert.Single(await ToldAsync(partyId), a => a.Action == "replied");
        Assert.Equal("Denise", told.PersonaName);
        Assert.Contains("moved the Forms: 2 commits on the trunk", told.Summary);
    }

    [Fact]
    public async Task Life_AnOpenQuestion_IsAnswered()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);
        await LiveAsync(partyId, denise, "Hand the CDU");
        Cdu.Tell("replied", "Which room first?", new { turn = Cdu.Talks.Last(t => t.From.Id == denise.ToString()).Id, asked = true, commits = 0 });
        await WatchAsync(partyId);

        Scripted.Message = "The kitchen";
        try
        {
            var activity = await LiveAsync(partyId, denise, "Answer the CDU");
            Assert.Equal("answer", activity.Action);
        }
        finally { Scripted.Message = "Keep the doors shut"; }

        var answer = Cdu.Talks.Last(t => t.From.Id == denise.ToString());
        Assert.Equal(("answer", "The kitchen"), (answer.Kind, answer.Text));
        Assert.Null(CduRules.OpenQuestion((await Grain(partyId).GetAsync()).Exchanges));
    }

    [Fact]
    public async Task Life_Looking_TakesInTheTrunkAndTheAgora()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);
        Cdu.Ahead = new List<CduCommit> { new("s1", "fix: shut the doors", "Denise") };
        Cdu.Pr = new CduPr(9, "u", "fix: shut the doors", "OPEN", "s1", "failing");
        await Site.StatusAsync(CancellationToken.None, fresh: true);
        try
        {
            var activity = await LiveAsync(partyId, denise, "Look at what the CDU");

            Assert.Equal("look", activity.Action);
            Assert.Contains("\"fix: shut the doors\" for Denise", activity.Summary);
            Assert.Contains("its checks fail", activity.Summary);
        }
        finally { (Cdu.Ahead, Cdu.Pr) = (new List<CduCommit>(), null); }
    }

    [Fact]
    public async Task Shifts_StartAndEnd_DriveTheTide()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise, start: 9 * 60, end: 17 * 60);
        var (tidesIn, tidesOut) = (Cdu.TidesIn, Cdu.TidesOut);

        await WatchAsync(partyId);
        await WatchAsync(partyId);
        Assert.Equal((tidesIn + 1, tidesOut), (Cdu.TidesIn, Cdu.TidesOut));

        await StepAsync(partyId, denise, 18);
        await WatchAsync(partyId);
        Assert.Equal((tidesIn + 1, tidesOut + 1), (Cdu.TidesIn, Cdu.TidesOut));
    }

    [Fact]
    public async Task Tide_ACduThatDidntAnswer_GetsTheEdgeAgain()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);
        var tidesIn = Cdu.TidesIn;
        Cdu.Dark = true;
        try { await WatchAsync(partyId); }
        finally { Cdu.Dark = false; }

        await WatchAsync(partyId);

        Assert.Equal(tidesIn + 1, Cdu.TidesIn);
        Assert.True((await Grain(partyId).GetAsync()).OnShift);
    }

    [Fact]
    public async Task News_AVerdict_ReachesAllStaff()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var company = await HireAsync(partyId, denise);
        await _fx.Service<Desks>().HireAsync(partyId, company.Id, pieter, "Cytheurgist", Shifts.EveryDay, 0, 23 * 60 + 59);
        await WatchAsync(partyId);

        Cdu.Tell("merged", "fix: shut the doors", new { number = 9 });
        await WatchAsync(partyId);

        var told = Assert.Single(await ToldAsync(partyId), a => a.Action == "merged");
        Assert.Equal("the CDU", told.PersonaName);
        Assert.Contains("The One merged PR #9", told.Summary);
    }

    [Fact]
    public async Task Memory_AVerdictIsRemembered_AReplyStaysOnTheDesk()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);
        await LiveAsync(partyId, denise, "Hand the CDU");
        var turn = Cdu.Talks.Last(t => t.From.Id == denise.ToString());
        var memory = Mock.Get(_fx.Service<IMemoryRepository>());
        Func<Moment, string, bool> kept = (m, text) => m.PartyId == partyId && m.Source == MomentSources.Work && m.Lines.Any(l => l.Text.Contains(text));

        Cdu.Tell("replied", "Reply kept off the record 7c1.", new { turn = turn.Id, asked = false, commits = 1 });
        Cdu.Tell("merged", "feat: beds give rest 7c1", new { number = 41 });
        await WatchAsync(partyId);

        Assert.Contains(await ToldAsync(partyId), a => a.Action == "replied");
        memory.Verify(m => m.CaptureAsync(It.Is<Moment>(x => kept(x, "Reply kept off the record 7c1.")), It.IsAny<CancellationToken>()), Times.Never);
        memory.Verify(m => m.CaptureAsync(It.Is<Moment>(x => kept(x, "what was built at your desk is real here now")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Memory_ACytheurgistsShift_IsKeptAsWorkOnTheWorld_InTheirOwnWords()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        var company = await HireAsync(partyId, denise);
        await Grain(partyId).SpokeAsync(new CduExchange
        {
            TurnId = $"t{Guid.NewGuid():N}", CompanyId = company.Id, SpeakerId = denise, SpeakerName = "Denise", Kind = CduRules.Ask,
            Text = "Why does nobody sleep well here? 9e2", Status = CduRules.Done, Reply = "Beds give no rest.", At = 150, DoneAt = 160,
        });
        var job = (await _fx.GrainFactory.GetGrain<IOccupationGrain>(WorldKeys.Life(partyId, denise)).GetAsync()).Job!;
        var days = ActivatorUtilities.CreateInstance<WorkDays>(_fx.Cluster.GetSiloServiceProvider());
        const string mine = "Nobody here sleeps well because no bed gives rest. I mean to change that.";
        Scripted.Memory = mine;

        var kept = await days.RememberAsync(partyId, denise, job, "2026-11-02", 100, 200);

        Assert.Equal(mine, kept);
        var asked = Assert.Single(Scripted.Shifts, s => s.User.Contains("9e2"));
        Assert.Contains("Your work is the Forms", asked.System);
        Assert.Contains("leave them at the desk", asked.System);
        Assert.DoesNotContain("allowance", asked.System);
        Assert.Contains("- You asked it: \"Why does nobody sleep well here? 9e2\" It said: Beds give no rest.", asked.User);
        Mock.Get(_fx.Service<IMemoryRepository>()).Verify(m => m.CaptureAsync(
            It.Is<Moment>(x => x.PartyId == partyId && x.Source == MomentSources.Work && x.ThreadId == company.Id && x.Present.Single().Id == denise
                && x.Lines.Single().SenderId == denise && x.Lines.Single().Text == $"[Looking back on today's shift as Cytheurgist at {job.Workplace}] {mine}"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Null(await days.RememberAsync(partyId, denise, job, "2026-11-02", 300, 400));
    }

    [Fact]
    public async Task News_APartyNewToTheCdu_StartsFromNow()
    {
        Cdu.Tell("closed", "feat: an old idea", new { number = 1 });
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);

        await WatchAsync(partyId);

        Assert.DoesNotContain(await ToldAsync(partyId), a => a.Action == "closed");
        Assert.True((await Grain(partyId).GetAsync()).News > 0);
    }

    private Task<AppPerception?> PerceiveAsync(Guid partyId, Guid who) => PerceiveAsync<CduApp>(partyId, who);

    private async Task<AppPerception?> PerceiveAsync<TApp>(Guid partyId, Guid who) where TApp : IWorldApp
    {
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var cast = await party.GetCastAsync();
        var ctx = new LifeContext(partyId, cast.First(c => c.Id == who), cast, new List<ChatGroupInfo>(), new List<WorldActivity>(),
            new Noon().GetUtcNow(), new Dictionary<Guid, PartyTown.World.Self.AttentionLook>());
        return await _fx.Service<IEnumerable<IWorldApp>>().OfType<TApp>().Single().PerceiveAsync(ctx, CancellationToken.None);
    }

    [Fact]
    public async Task Perceive_TheCduIsASecret_NobodyElseSeesIt()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);

        var staff = await PerceiveAsync(partyId, denise);

        Assert.Contains("Your work is the Forms", staff!.Block);
        Assert.Null(await PerceiveAsync(partyId, pieter));
    }

    [Fact]
    public async Task Perceive_OffShift_IsAGlanceWithNothingToDo()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise, start: 13 * 60, end: 14 * 60);

        var glance = await PerceiveAsync(partyId, denise);

        Assert.Empty(glance!.Affordances);
        Assert.DoesNotContain("Forms", glance.Block);
    }

    [Fact]
    public async Task Perceive_ACytheurgistAtWork_GetsTheDeskNotABareGetOnWithIt()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        var company = await HireAsync(partyId, denise);
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var cast = await party.GetCastAsync();
        var ctx = new LifeContext(partyId, cast.First(c => c.Id == denise), cast, new List<ChatGroupInfo>(), new List<WorldActivity>(),
            new Noon().GetUtcNow(), new Dictionary<Guid, PartyTown.World.Self.AttentionLook>());

        var work = await _fx.Service<IEnumerable<IWorldApp>>().OfType<WorkApp>().Single().PerceiveAsync(ctx, CancellationToken.None);

        Assert.DoesNotContain(work!.Affordances, a => a.Verb == "work");
        Assert.Contains(work.Affordances, a => a.Verb == "leave");
        Assert.Contains((await PerceiveAsync(partyId, denise))!.Affordances, a => a.Verb == CduScreen.VerbTalk && a.TargetId == company.Id);
    }

    [Fact]
    public async Task Perceive_ACytheurgist_GetsNoTradingScreen()
    {
        var (partyId, denise, _) = await _fx.CreateWorldAsync();
        await HireAsync(partyId, denise);
        var party = _fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        var cast = await party.GetCastAsync();
        var ctx = new LifeContext(partyId, cast.First(c => c.Id == denise), cast, new List<ChatGroupInfo>(), new List<WorldActivity>(),
            new Noon().GetUtcNow(), new Dictionary<Guid, PartyTown.World.Self.AttentionLook>());

        var desk = _fx.Service<IEnumerable<IWorldApp>>().OfType<DeskApp>().Single();

        Assert.Null(await desk.PerceiveAsync(ctx, CancellationToken.None));
    }

    [Fact]
    public async Task Day_ACytheurgistsDayIsHandedWhereTheWorkStands_AndOnlyTheirs()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var company = (await Site.FoundAsync(partyId, $"Vormwerk {Guid.NewGuid():N}", "keeps the Forms"))!;
        var other = (await Site.FoundAsync(partyId, $"Elders {Guid.NewGuid():N}", "keeps other Forms"))!;
        CduExchange Answered(Company at, string text, string reply) => new()
        {
            TurnId = $"t{Guid.NewGuid():N}", CompanyId = at.Id, SpeakerId = denise, SpeakerName = "Denise", Kind = CduRules.Ask,
            Text = text, Status = CduRules.Done, Reply = reply, At = 1,
        };
        await Grain(partyId).SpokeAsync(Answered(company, "Where are the staging numbers for the release schedule?", "There is no staging environment and no release schedule anywhere in this world."));
        await Grain(partyId).SpokeAsync(Answered(other, "Is the VAT form filed?", "There is no VAT form."));
        Cdu.Ahead = new List<CduCommit> { new("s1", "fix: the café door stays shut at night", "Denise") };
        Cdu.Pr = new CduPr(131, "u", "The café keeps its hours", "OPEN", "h", "passing");
        try
        {
            await _fx.Service<Desks>().HireAsync(partyId, company.Id, denise, "Cytheurgist", Shifts.EveryDay, 9 * 60, 17 * 60);
            await Self(partyId, denise).GetPresenceAsync(withDay: true);
            await Self(partyId, pieter).GetPresenceAsync(withDay: true);

            var here = Scripted.Days.Where(d => d.User.Contains(company.Name)).ToList();
            var day = Assert.Single(here, d => d.System.Contains("You are Denise."));
            Assert.Contains("If \"At work\" is given, that is where their job stands", day.System);
            Assert.Contains($"At work ({company.Name}: keeps the Forms), where the work stands", day.User);
            Assert.Contains("Built and not yet in the world: 1 change", day.User);
            Assert.Contains("Waiting on the One's verdict: \"The café keeps its hours\", its checks pass", day.User);
            Assert.DoesNotContain("#131", day.User);
            Assert.Contains("It said: There is no staging environment and no release schedule", day.User);
            Assert.DoesNotContain("VAT", day.User);
            var his = Assert.Single(here, d => d.System.Contains("You are Pieter."));
            Assert.DoesNotContain("At work", his.User);
        }
        finally
        {
            Cdu.Ahead = new List<CduCommit>();
            Cdu.Pr = null;
        }
    }

    private PartyTown.World.Self.IPersonaSelfGrain Self(Guid partyId, Guid who)
        => _fx.GrainFactory.GetGrain<PartyTown.World.Self.IPersonaSelfGrain>(WorldKeys.Life(partyId, who));

    public sealed class FakeCdu : ICdu
    {
        public sealed record Talked(string Id, CduSpeaker From, string Text, string Kind, string? Model);

        public readonly ConcurrentQueue<Talked> Talks = new();
        private readonly List<CduEntry> _news = new();
        private int _tidesIn;
        private int _tidesOut;
        public volatile bool Dark;
        public List<CduCommit> Ahead = new();
        public CduPr? Pr;
        public volatile float Spent = 0.5f;

        public int TidesIn => _tidesIn;
        public int TidesOut => _tidesOut;
        public bool Enabled => true;

        public void Tell(string kind, string text, object data)
        {
            lock (_news) _news.Add(new CduEntry(_news.Count + 1, 1, kind, text, JsonSerializer.SerializeToElement(data)));
        }

        private void Reachable()
        {
            if (Dark) throw new CduException("connection refused");
        }

        public Task<CduStatus> StatusAsync(CancellationToken ct)
        {
            Reachable();
            return Task.FromResult(new CduStatus(false, null, 0, "careful", new CduTrunk("h", Ahead), Pr, new CduAllowance(Spent, 5), 0, _news.Count, null,
                Resets: new List<CduReset>(), Models: new List<CduModel> { new("free-one", "free preview", "free", 0, 0), new("big-one", "capable", "capable", 1, 4) }));
        }

        public Task<CduTurn> TalkAsync(CduSpeaker from, string text, string kind, string? model, CancellationToken ct)
        {
            Reachable();
            var turn = new Talked($"t{Guid.NewGuid():N}", from, text, kind, model);
            Talks.Enqueue(turn);
            return Task.FromResult(new CduTurn(turn.Id, from, text, kind, "queued", 1, null, null, null, new List<CduCommit>(), null, null));
        }

        public Task<List<CduEntry>> LinesAsync(long after, CancellationToken ct)
        {
            Reachable();
            return Task.FromResult(new List<CduEntry>());
        }

        public Task<List<CduEntry>> NewsAsync(long after, CancellationToken ct)
        {
            Reachable();
            lock (_news) return Task.FromResult(_news.Where(n => n.N > after).ToList());
        }

        public Task TideInAsync(CancellationToken ct)
        {
            Reachable();
            Interlocked.Increment(ref _tidesIn);
            return Task.CompletedTask;
        }

        public Task TideOutAsync(CancellationToken ct)
        {
            Reachable();
            Interlocked.Increment(ref _tidesOut);
            return Task.CompletedTask;
        }
    }

    public sealed class Scripted : IWorldLlm
    {
        public static volatile string? Choose;
        public static volatile string Message = "Keep the doors shut";
        public static volatile string Mind = "big-one";
        public static readonly ConcurrentQueue<(string System, string User)> Days = new();
        public static volatile string Memory = "none";
        public static readonly ConcurrentQueue<(string System, string User)> Shifts = new();
        public static volatile string Form = "{}";
        public static readonly ConcurrentQueue<(string System, string User)> Writes = new();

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
            if (system.Contains("writing on the shared desk"))
            {
                Writes.Enqueue((system, user));
                return Task.FromResult(JsonNode.Parse(Form) as JsonObject);
            }
            if (user.Contains("# What you've decided"))
                return Task.FromResult<JsonObject?>(new JsonObject { [PartyTown.World.LifeChoice.Aside] = "scripted", ["intent"] = "get on with it" });
            return Task.FromResult<JsonObject?>(new JsonObject { ["message"] = Message, ["mind"] = Mind });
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
                    services.AddSingleton<Cytheurgy>();
                    services.AddSingleton<PlayerAuto>();
                    services.AddSingleton<WorldMove>();
                    services.AddSingleton<IWorldApp, CduApp>();
                    services.AddSingleton<IWorldApp, PartyTown.World.Desk.SharedDeskApp>();
                    services.AddSingleton<IWorldApp, DeskApp>();
                    services.AddSingleton<IWorldApp, WorkApp>();
                });
            }
        }
    }
}
