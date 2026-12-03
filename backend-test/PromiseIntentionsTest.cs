using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Desires;
using PartyTown.World.Reflex;
using PartyTown.World.Self;

namespace BackendTest;

public abstract class PromiseScenes(IGrainFactory grains)
{
    protected IGrainFactory Grains => grains;

    protected async Task<(Guid Party, Guid Denise, Guid Hana)> WorldAsync(bool hanaHuman = false)
    {
        var (partyId, denise, hana) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Grains.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(new Persona(denise, "Denise", "You are Denise.", "A designer."));
        await Grains.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(new Persona(hana, "Hana", "You are Hana.", "A nurse."));
        var participants = new List<PartyParticipant>
        {
            new() { Id = denise, Name = "Denise", Driver = DriverKind.LLM },
            new() { Id = hana, Name = "Hana", Driver = hanaHuman ? DriverKind.User : DriverKind.LLM },
        };
        await Grains.GetGrain<IPartyRootGrain>(Guid.Empty).AddParty(new PartyInfo { Id = partyId, Name = "world", Participants = participants });
        await Grains.GetGrain<IPartyGrain>(partyId).SetParticipants(participants);
        await Grains.GetGrain<IWorldClockGrain>(partyId).UpdateAsync(false, null, null);
        return (partyId, denise, hana);
    }

    protected IPersonaReflexGrain Reflex(Guid party, Guid who) => Grains.GetGrain<IPersonaReflexGrain>(WorldKeys.Life(party, who));

    protected IDesiresGrain Desires(Guid party, Guid who) => Grains.GetGrain<IDesiresGrain>(WorldKeys.Life(party, who));

    protected static Promised Promise(Guid room, Guid to, bool human = false, Guid? id = null)
        => new(room, to, "Hana", human, "what time does the market close?", id ?? Guid.NewGuid(), Noon.Instance.GetUtcNow().AddMinutes(40).ToUnixTimeMilliseconds());

    protected async Task QuietAsync(Guid dm, Guid who)
        => await TestWait.UntilAsync(async () => !await Grains.GetGrain<IChatGroupGrain>(dm).IsAnsweringAsync(who), TimeSpan.FromSeconds(10));

    protected static long Overdue => Noon.Instance.GetUtcNow().AddMinutes(-13).ToUnixTimeMilliseconds();

    protected async Task ConsiderAsync(Guid party, Guid dm, Guid speaker, Follow follow, bool initiated = false)
    {
        var asked = follow.Judge.Asked;
        follow.Through.Consider(party, dm, speaker, initiated);
        await TestWait.UntilAsync(() => Task.FromResult(follow.Judge.Asked > asked), TimeSpan.FromSeconds(10));
    }

    protected async Task<(Guid Dm, Follow Follow)> ThreadAsync(Guid party, Guid denise, Guid hana, string kind)
    {
        var dm = (await Grains.GetGrain<IPartyGrain>(party).GetOrCreateDirectChatAsync(denise, hana)).Id;
        await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(hana, "what time does the market close?", null, null);
        var judge = new PromiseJudge(kind);
        return (dm, new Follow(new FollowThrough(judge, Grains, NullLogger<FollowThrough>.Instance), judge));
    }

    protected async Task SayAsync(Guid party, Guid dm, Guid speaker, Follow follow, string line, bool initiated = false)
    {
        await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(speaker, line, null, null);
        await ConsiderAsync(party, dm, speaker, follow, initiated);
    }

    protected async Task<Desire> PromiseAsync(Guid party, Guid who)
    {
        Desire? promise = null;
        await TestWait.UntilAsync(async () => (promise = (await Desires(party, who).GetAsync()).Acquired.FirstOrDefault(DesireRules.IsPromise)) is not null, TimeSpan.FromSeconds(10));
        await Task.Delay(300);
        return promise!;
    }

    protected sealed record Follow(FollowThrough Through, PromiseJudge Judge);

    protected sealed class PromiseJudge(string kind) : ISystemOneJudge
    {
        private int _asked;

        public int Asked => _asked;

        public double Kept { get; set; }

        public Task<SystemOneAnswers> AskAsync(string state, IReadOnlyDictionary<string, SystemOneQuestion> questions, CancellationToken ct)
        {
            var answers = new SystemOneAnswers();
            answers.Nouls["promise"] = 0.9;
            answers.Choices["kind"] = new Dictionary<string, double> { [kind] = 1 };
            answers.Choices["when"] = new Dictionary<string, double> { [PromiseRules.Soon] = 1 };
            foreach (var key in questions.Keys.Where(k => k.StartsWith("kept", StringComparison.Ordinal))) answers.Nouls[key] = Kept;
            Interlocked.Increment(ref _asked);
            return Task.FromResult(answers);
        }
    }
}

[Collection("Reflex")]
public class PromiseIntentionsTest(ReflexWorldTest.Fixture fx) : PromiseScenes(fx.GrainFactory), IClassFixture<ReflexWorldTest.Fixture>
{
    [Fact]
    public async Task APromise_HoldsOneIntention_ThatTalkingOnLeaves_AndSayingItAgainDoesntMove()
    {
        var (party, denise, hana) = await WorldAsync();
        var room = Guid.NewGuid();
        var promise = Promise(room, hana);

        await Reflex(party, denise).PromisedAsync(promise);
        await Reflex(party, denise).PromisedAsync(promise with { DueAt = promise.DueAt + 3_600_000 });
        await Reflex(party, denise).NoteSpokeAsync(room);

        var held = Assert.Single(await Reflex(party, denise).GetIntentionsAsync());
        Assert.Equal((promise.PromiseId, promise.DueAt, "what time does the market close?"), (held.PromiseId, held.DueAt, held.Gist));
        Assert.Null(held.OwedBy);
        Assert.Equal(string.Empty, await Reflex(party, denise).GetMindAsync());
    }

    [Fact]
    public async Task ASettledPromise_LeavesTheirMind()
    {
        var (party, denise, hana) = await WorldAsync();
        var promise = Promise(Guid.NewGuid(), hana);
        await Reflex(party, denise).PromisedAsync(promise);

        await Reflex(party, denise).SettledAsync(promise.PromiseId);

        Assert.Empty(await Reflex(party, denise).GetIntentionsAsync());
    }

    [Fact]
    public async Task AHuman_IsOwedThePromise_ShortlyAfterItsDue()
    {
        var (party, denise, hana) = await WorldAsync();
        var promise = Promise(Guid.NewGuid(), hana, human: true);

        await Reflex(party, denise).PromisedAsync(promise);

        var held = Assert.Single(await Reflex(party, denise).GetIntentionsAsync());
        Assert.Equal(promise.DueAt + (long)ReflexMath.OwedWithin.TotalMilliseconds, held.OwedBy);
    }

    [Fact]
    public async Task AHeldPromise_DoesntSwallowTheirNextLine_AndSpeakingSettlesOnlyReflexsOwnHold()
    {
        var (party, denise, hana) = await WorldAsync();
        await Grains.GetGrain<IWorldClockGrain>(party).UpdateAsync(true, null, null);
        var room = Guid.NewGuid();
        await Reflex(party, denise).PromisedAsync(Promise(room, hana));

        ReflexWorldTest.ScriptedJudge.Pick(ReflexOptions.Now);
        Assert.True((await Reflex(party, denise).PerceiveAsync(new Percept(PerceptKind.Direct, hana, "Hana", false, "thanks!", room))).Proceed);

        ReflexWorldTest.ScriptedJudge.Pick(ReflexOptions.Soon);
        await Reflex(party, denise).PerceiveAsync(new Percept(PerceptKind.Direct, hana, "Hana", false, "also, are you coming tonight?", room));
        Assert.Equal(2, (await Reflex(party, denise).GetIntentionsAsync()).Count);

        await Reflex(party, denise).NoteSpokeAsync(room);

        Assert.NotNull(Assert.Single(await Reflex(party, denise).GetIntentionsAsync()).PromiseId);
    }

    [Fact]
    public async Task AnAnswerPromiseInADm_IsADesire_AndAnIntentionKeyedToIt_HeldOnce()
    {
        var (party, denise, hana) = await WorldAsync();
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer);

        await SayAsync(party, dm, denise, follow, "not sure, I'll check and get back to you");
        var promise = await PromiseAsync(party, denise);
        await SayAsync(party, dm, denise, follow, "still on it, will let you know");
        await TestWait.UntilAsync(async () => (await Desires(party, denise).GetAsync()).Acquired.Any(d => d.Again == 1), TimeSpan.FromSeconds(10));

        Assert.True(promise.Answer);
        Assert.Null(PromiseRules.SettlesAt(promise));
        var held = Assert.Single(await Reflex(party, denise).GetIntentionsAsync());
        Assert.Equal((promise.Id, "what time does the market close?"), (held.PromiseId, held.Gist));
    }

    [Fact]
    public async Task SayingItAgainUnprompted_IsAlreadyGettingBack_SoTheGetBackGoes()
    {
        var (party, denise, hana) = await WorldAsync();
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer);
        await SayAsync(party, dm, denise, follow, "not sure, I'll check and get back to you");
        await PromiseAsync(party, denise);
        Assert.Single(await Reflex(party, denise).GetIntentionsAsync());

        await SayAsync(party, dm, denise, follow, "hey, still checking on that, will let you know", initiated: true);
        await TestWait.UntilAsync(async () => (await Reflex(party, denise).GetIntentionsAsync()).Count == 0, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task ADeedPromise_HoldsNoIntention_AndIsStillLeftToOffStage()
    {
        var (party, denise, hana) = await WorldAsync();
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Do);

        await SayAsync(party, dm, denise, follow, "I'll swing by the market and check the board");
        var promise = await PromiseAsync(party, denise);

        Assert.False(promise.Answer);
        Assert.NotNull(PromiseRules.SettlesAt(promise));
        Assert.Empty(await Reflex(party, denise).GetIntentionsAsync());
    }

    [Fact]
    public async Task KeptAndPromisedAgainInOneLine_IsANewPromise_ThatHoldsNothing()
    {
        var (party, denise, hana) = await WorldAsync();
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer);
        await SayAsync(party, dm, denise, follow, "not sure, I'll check and get back to you");
        var first = await PromiseAsync(party, denise);

        follow.Judge.Kept = 0.9;
        await SayAsync(party, dm, denise, follow, "getting back to you: still nothing, I'll let you know later");
        await TestWait.UntilAsync(async () => (await Desires(party, denise).GetAsync()).Acquired.Count(DesireRules.IsPromise) == 2, TimeSpan.FromSeconds(10));
        await Task.Delay(300);

        var promises = (await Desires(party, denise).GetAsync()).Acquired.Where(DesireRules.IsPromise).ToList();
        Assert.Equal(DesireStatus.Fulfilled, promises.Single(d => d.Id == first.Id).Status);
        Assert.Equal(1, promises.Single(d => d.Id != first.Id).Again);
        Assert.Empty(await Reflex(party, denise).GetIntentionsAsync());
    }

    [Fact]
    public async Task APromiseMadeWhileGettingBack_HoldsNothingNew()
    {
        var (party, denise, hana) = await WorldAsync();
        var room = (await Grains.GetGrain<IPartyGrain>(party).GetOrCreateDirectChatAsync(denise, hana)).Id;
        var owed = await Desires(party, denise).AddAsync(PromiseRules.Make(hana, false, "I'll check", "what time?", PromiseRules.Soon, DateTimeOffset.Now, answer: true));
        await Reflex(party, denise).PromisedAsync(Promise(room, hana, human: true, id: owed.Id) with { DueAt = Overdue });
        await Reflex(party, denise).SurfaceAsync();
        Assert.Empty(await Reflex(party, denise).GetIntentionsAsync());
        await TestWait.UntilAsync(async () => (await Grains.GetGrain<IChatGroupGrain>(room).GetMessagesUntilAsync(int.MaxValue)).Any(m => m.SenderId == denise), TimeSpan.FromSeconds(10));

        var again = Promise(room, hana);
        await Reflex(party, denise).PromisedAsync(again);

        Assert.DoesNotContain(await Reflex(party, denise).GetIntentionsAsync(), i => i.PromiseId == again.PromiseId);
    }

    [Fact]
    public async Task ADuePromise_WaitsOutTheConversationTheyreIn_DeadlineAndAll()
    {
        var (party, denise, hana) = await WorldAsync();
        var room = Guid.NewGuid();
        await Reflex(party, denise).PromisedAsync(Promise(room, hana, human: true) with { DueAt = Overdue });
        await Reflex(party, denise).NoteSpokeAsync(room);

        await Reflex(party, denise).SurfaceAsync();

        var held = Assert.Single(await Reflex(party, denise).GetIntentionsAsync());
        var now = Noon.Instance.GetUtcNow().ToUnixTimeMilliseconds();
        Assert.True(held.DueAt > now);
        Assert.True(held.OwedBy >= held.DueAt);
    }

    [Fact]
    public async Task AtItsTime_APromiseTheyveBeenLetOffIsDropped_AndNotVoiced()
    {
        var (party, denise, hana) = await WorldAsync();
        var dm = (await Grains.GetGrain<IPartyGrain>(party).GetOrCreateDirectChatAsync(denise, hana)).Id;
        var owed = await Desires(party, denise).AddAsync(PromiseRules.Make(hana, false, "I'll check", "what time?", PromiseRules.Soon, DateTimeOffset.Now, answer: true));
        await Reflex(party, denise).PromisedAsync(Promise(dm, hana, human: true, id: owed.Id) with { DueAt = Overdue });
        await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(hana, "never mind, found it", null, null);
        await QuietAsync(dm, denise);
        ReflexWorldTest.ScriptedJudge.Released = 0.9;
        try
        {
            await Reflex(party, denise).SurfaceAsync();
            Assert.Empty(await Reflex(party, denise).GetIntentionsAsync());
            await TestWait.UntilAsync(async () => (await Desires(party, denise).GetAsync()).Acquired.Single(d => d.Id == owed.Id).Status == DesireStatus.Abandoned, TimeSpan.FromSeconds(10));
        }
        finally { ReflexWorldTest.ScriptedJudge.Released = 0; }

        await Task.Delay(300);
        Assert.Equal(DesireStatus.Abandoned, (await Desires(party, denise).GetAsync()).Acquired.Single(d => d.Id == owed.Id).Status);
        Assert.Equal(hana, (await Grains.GetGrain<IChatGroupGrain>(dm).GetRecentMessagesAsync(1)).Single().SenderId);
    }
    [Fact]
    public async Task TheQuickLine_IsNotAlsoAPromise_ButAReplyWhileItWasOnItsWayIs()
    {
        var (party, denise, hana) = await WorldAsync(hanaHuman: true);
        await Grains.GetGrain<IWorldClockGrain>(party).UpdateAsync(true, null, null);
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer);
        ReflexWorldTest.ScriptedJudge.Pick(ReflexOptions.Brief);
        await Reflex(party, denise).PerceiveAsync(new Percept(PerceptKind.Direct, hana, "Hana", true, "what time does the market close?", dm));

        await Reflex(party, denise).NoteSpokeAsync(dm, 990, initiated: false);
        await Reflex(party, denise).NoteSpokeAsync(dm, 991, initiated: true);
        await Grains.GetGrain<IWorldClockGrain>(party).UpdateAsync(false, null, null);

        var held = Assert.Single(await Reflex(party, denise).GetIntentionsAsync());
        Assert.Equal((991, false), (held.AckedId, held.Acking));
        Assert.True(await Reflex(party, denise).IsAckAsync(dm, 991));
        Assert.False(await Reflex(party, denise).IsAckAsync(dm, 990));
    }
    [Fact]
    public async Task ALineReflexKnowsAsTheQuickLine_IsNotAlsoAPromise()
    {
        var (party, denise, hana) = await WorldAsync(hanaHuman: true);
        await Grains.GetGrain<IWorldClockGrain>(party).UpdateAsync(true, null, null);
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer);
        ReflexWorldTest.ScriptedJudge.Pick(ReflexOptions.Brief);
        await Reflex(party, denise).PerceiveAsync(new Percept(PerceptKind.Direct, hana, "Hana", true, "what time does the market close?", dm));
        var ack = await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(denise, "saw this, in the middle of something, will get back to you", null, null);
        await Reflex(party, denise).NoteSpokeAsync(dm, ack.MessageId, initiated: true);
        await Grains.GetGrain<IWorldClockGrain>(party).UpdateAsync(false, null, null);

        await ConsiderAsync(party, dm, denise, follow);
        await Task.Delay(500);
        Assert.DoesNotContain((await Desires(party, denise).GetAsync()).Acquired, DesireRules.IsPromise);

        await SayAsync(party, dm, denise, follow, "and the opening hours, I'll look those up and tell you");
        var promise = await PromiseAsync(party, denise);
        Assert.Contains(await Reflex(party, denise).GetIntentionsAsync(), i => i.PromiseId == promise.Id);
    }
}
