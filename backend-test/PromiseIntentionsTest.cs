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

    protected static long Overdue => Noon.Instance.GetUtcNow().AddMinutes(-13).ToUnixTimeMilliseconds();

    protected async Task ConsiderAsync(Guid party, Guid dm, Guid speaker, Follow follow, bool initiated = false)
    {
        var asked = follow.Judge.Asked;
        follow.Through.Consider(party, dm, speaker, initiated);
        await TestWait.UntilAsync(() => Task.FromResult(follow.Judge.Asked > asked), TimeSpan.FromSeconds(10));
    }

    protected async Task<(Guid Dm, Follow Follow)> ThreadAsync(Guid party, Guid denise, Guid hana, string kind, IGrainFactory? through = null)
    {
        var dm = (await Grains.GetGrain<IPartyGrain>(party).GetOrCreateDirectChatAsync(denise, hana)).Id;
        await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(hana, "what time does the market close?", null, null);
        var judge = new PromiseJudge(kind);
        return (dm, new Follow(new FollowThrough(judge, through ?? Grains, NullLogger<FollowThrough>.Instance), judge));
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

        public string Kind { get; set; } = kind;

        public int Asked => _asked;

        public double Kept { get; set; }

        public Task<SystemOneAnswers> AskAsync(string state, IReadOnlyDictionary<string, SystemOneQuestion> questions, CancellationToken ct)
        {
            var answers = new SystemOneAnswers();
            answers.Nouls["promise"] = 0.9;
            answers.Choices["kind"] = new Dictionary<string, double> { [Kind] = 1 };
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
        Assert.Equal(0, promises.Single(d => d.Id != first.Id).Again);
        Assert.Empty(await Reflex(party, denise).GetIntentionsAsync());
    }

    [Fact]
    public async Task KeepingADeed_DoesntSwallowAnAnswerPromisedInTheSameLine()
    {
        var (party, denise, hana) = await WorldAsync();
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Do);
        await SayAsync(party, dm, denise, follow, "I'll swing by the market and check the board");
        var deed = await PromiseAsync(party, denise);

        follow.Judge.Kept = 0.9;
        follow.Judge.Kind = PromiseRules.Answer;
        await SayAsync(party, dm, denise, follow, "checked the board! the hours weren't up though, I'll find out and get back to you");
        await TestWait.UntilAsync(async () => (await Desires(party, denise).GetAsync()).Acquired.Count(DesireRules.IsPromise) == 2, TimeSpan.FromSeconds(10));
        await Task.Delay(300);

        var promises = (await Desires(party, denise).GetAsync()).Acquired.Where(DesireRules.IsPromise).ToList();
        Assert.Equal(DesireStatus.Fulfilled, promises.Single(d => d.Id == deed.Id).Status);
        var answer = promises.Single(d => d.Id != deed.Id);
        Assert.Equal((true, 0), (answer.Answer, answer.Again));
        Assert.Equal(answer.Id, Assert.Single(await Reflex(party, denise).GetIntentionsAsync()).PromiseId);
    }

    [Fact]
    public async Task PuttingOffWhoJustGotBackToThem_IsTheTalk_NotOneMoreGetBack()
    {
        var (party, denise, hana) = await WorldAsync();
        var dm = (await Grains.GetGrain<IPartyGrain>(party).GetOrCreateDirectChatAsync(denise, hana)).Id;
        var hanas = await Desires(party, hana).AddAsync(PromiseRules.Make(denise, false, "I'll ask", "is the stall open sunday?", PromiseRules.Soon, DateTimeOffset.Now, answer: true));
        await Reflex(party, hana).PromisedAsync(new Promised(dm, denise, "Denise", true, "is the stall open sunday?", hanas.Id, Overdue));
        await Reflex(party, hana).SurfaceAsync();
        await TestWait.UntilAsync(() => Reflex(party, hana).GotBackAsync(dm), TimeSpan.FromSeconds(10));
        Assert.False(await Reflex(party, hana).GotBackAsync(Guid.NewGuid()));

        var (_, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer);
        await SayAsync(party, dm, denise, follow, "oh thanks! not sure about the market, I'll check and get back to you");
        var promise = await PromiseAsync(party, denise);

        Assert.True(promise.Answer);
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
        var room = (await Grains.GetGrain<IPartyGrain>(party).CreateChatGroup("stall", new List<Guid> { hana })).Id;
        var (owed, said) = await OwedAsync(party, denise, hana, room);
        await Grains.GetGrain<IChatGroupGrain>(room).SendNewMessageAsync(hana, "never mind, found it", null, null);
        ReflexWorldTest.ScriptedJudge.Released = 0.9;
        try
        {
            await Reflex(party, denise).PromisedAsync(Promise(room, hana, human: true, id: owed.Id) with { DueAt = Overdue, SaidId = said });
            await Reflex(party, denise).SurfaceAsync();
            Assert.Empty(await Reflex(party, denise).GetIntentionsAsync());
            await TestWait.UntilAsync(async () => (await Desires(party, denise).GetAsync()).Acquired.Single(d => d.Id == owed.Id).Status == DesireStatus.Abandoned, TimeSpan.FromSeconds(10));
        }
        finally { ReflexWorldTest.ScriptedJudge.Released = 0; }

        await Task.Delay(300);
        Assert.Equal(DesireStatus.Abandoned, (await Desires(party, denise).GetAsync()).Acquired.Single(d => d.Id == owed.Id).Status);
        Assert.Equal(hana, (await Grains.GetGrain<IChatGroupGrain>(room).GetRecentMessagesAsync(1)).Single().SenderId);
    }

    [Fact]
    public async Task AtItsTime_NothingSaidSinceThePromise_AsksNoOne_AndTheyGetBack()
    {
        var (party, denise, hana) = await WorldAsync();
        var room = (await Grains.GetGrain<IPartyGrain>(party).CreateChatGroup("stall", new List<Guid> { hana })).Id;
        var (owed, said) = await OwedAsync(party, denise, hana, room);
        ReflexWorldTest.ScriptedJudge.Released = 0.9;
        try
        {
            await Reflex(party, denise).PromisedAsync(Promise(room, hana, human: true, id: owed.Id) with { DueAt = Overdue, SaidId = said });
            await Reflex(party, denise).SurfaceAsync();
            await TestWait.UntilAsync(() => Reflex(party, denise).GotBackAsync(room), TimeSpan.FromSeconds(10));
        }
        finally { ReflexWorldTest.ScriptedJudge.Released = 0; }

        Assert.Equal(DesireStatus.Active, (await Desires(party, denise).GetAsync()).Acquired.Single(d => d.Id == owed.Id).Status);
    }

    private async Task<(Desire Owed, int Said)> OwedAsync(Guid party, Guid denise, Guid hana, Guid room)
    {
        await Grains.GetGrain<IChatGroupGrain>(room).SendNewMessageAsync(hana, "what time does the market close?", null, null);
        var said = await Grains.GetGrain<IChatGroupGrain>(room).SendNewMessageAsync(denise, "not sure, I'll check and get back to you", null, null);
        var owed = await Desires(party, denise).AddAsync(PromiseRules.Make(hana, false, said.Content ?? string.Empty, "what time?", PromiseRules.Soon, DateTimeOffset.Now, answer: true));
        return (owed, said.MessageId);
    }

    [Fact]
    public async Task TheQuickLine_IsNotAlsoAPromise_ButAReplyWhileItWasOnItsWayIs()
    {
        var (party, denise, hana) = await WorldAsync(hanaHuman: true);
        var acked = new AckedFactory(Grains);
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer, acked);
        var ack = await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(denise, "saw this, in the middle of something, will get back to you", null, null);
        acked.Ack = ack.MessageId;

        await ConsiderAsync(party, dm, denise, follow);
        await Task.Delay(300);
        Assert.DoesNotContain((await Desires(party, denise).GetAsync()).Acquired, DesireRules.IsPromise);

        await SayAsync(party, dm, denise, follow, "and the opening hours, I'll look those up and tell you");
        var promise = await PromiseAsync(party, denise);
        Assert.True(promise.Answer);
        Assert.Equal(promise.Id, Assert.Single(await Reflex(party, denise).GetIntentionsAsync()).PromiseId);
    }

    private sealed class AckedFactory(IGrainFactory grains) : IGrainFactory
    {
        public int Ack { get; set; } = -1;

        public TGrainInterface GetGrain<TGrainInterface>(string primaryKey, string? grainClassNamePrefix = null) where TGrainInterface : IGrainWithStringKey
        {
            var grain = grains.GetGrain<TGrainInterface>(primaryKey, grainClassNamePrefix);
            return grain is IPersonaReflexGrain reflex ? (TGrainInterface)(object)new AckedReflex(reflex, this) : grain;
        }

        public TGrainInterface GetGrain<TGrainInterface>(Guid primaryKey, string? grainClassNamePrefix = null) where TGrainInterface : IGrainWithGuidKey
            => grains.GetGrain<TGrainInterface>(primaryKey, grainClassNamePrefix);

        public TGrainInterface GetGrain<TGrainInterface>(long primaryKey, string? grainClassNamePrefix = null) where TGrainInterface : IGrainWithIntegerKey
            => grains.GetGrain<TGrainInterface>(primaryKey, grainClassNamePrefix);

        public TGrainInterface GetGrain<TGrainInterface>(Guid primaryKey, string keyExtension, string? grainClassNamePrefix = null) where TGrainInterface : IGrainWithGuidCompoundKey
            => grains.GetGrain<TGrainInterface>(primaryKey, keyExtension, grainClassNamePrefix);

        public TGrainInterface GetGrain<TGrainInterface>(long primaryKey, string keyExtension, string? grainClassNamePrefix = null) where TGrainInterface : IGrainWithIntegerCompoundKey
            => grains.GetGrain<TGrainInterface>(primaryKey, keyExtension, grainClassNamePrefix);

        public TGrainObserverInterface CreateObjectReference<TGrainObserverInterface>(IGrainObserver obj) where TGrainObserverInterface : IGrainObserver
            => grains.CreateObjectReference<TGrainObserverInterface>(obj);

        public void DeleteObjectReference<TGrainObserverInterface>(IGrainObserver obj) where TGrainObserverInterface : IGrainObserver
            => grains.DeleteObjectReference<TGrainObserverInterface>(obj);

        public IGrain GetGrain(Type grainInterfaceType, Guid grainPrimaryKey) => grains.GetGrain(grainInterfaceType, grainPrimaryKey);

        public IGrain GetGrain(Type grainInterfaceType, long grainPrimaryKey) => grains.GetGrain(grainInterfaceType, grainPrimaryKey);

        public IGrain GetGrain(Type grainInterfaceType, string grainPrimaryKey) => grains.GetGrain(grainInterfaceType, grainPrimaryKey);

        public IGrain GetGrain(Type grainInterfaceType, Guid grainPrimaryKey, string keyExtension) => grains.GetGrain(grainInterfaceType, grainPrimaryKey, keyExtension);

        public IGrain GetGrain(Type grainInterfaceType, long grainPrimaryKey, string keyExtension) => grains.GetGrain(grainInterfaceType, grainPrimaryKey, keyExtension);

        public TGrainInterface GetGrain<TGrainInterface>(GrainId grainId) where TGrainInterface : IAddressable => grains.GetGrain<TGrainInterface>(grainId);

        public IAddressable GetGrain(GrainId grainId) => grains.GetGrain(grainId);

        public IAddressable GetGrain(GrainId grainId, GrainInterfaceType interfaceType) => grains.GetGrain(grainId, interfaceType);

        public IAddressable GetGrain(Type interfaceType, IdSpan grainKey) => grains.GetGrain(interfaceType, grainKey);

        public IAddressable GetGrain(Type interfaceType, IdSpan grainKey, string grainClassNamePrefix) => grains.GetGrain(interfaceType, grainKey, grainClassNamePrefix);
    }

    private sealed class AckedReflex(IPersonaReflexGrain real, AckedFactory factory) : IPersonaReflexGrain
    {
        public Task<bool> IsAckAsync(Guid roomId, int messageId) => Task.FromResult(messageId == factory.Ack);
        public Task<ReflexVerdict> PerceiveAsync(Percept percept) => real.PerceiveAsync(percept);
        public Task NoteSpokeAsync(Guid roomId, int? messageId = null, bool initiated = false) => real.NoteSpokeAsync(roomId, messageId, initiated);
        public Task<string> GetMindAsync() => real.GetMindAsync();
        public Task<List<Intention>> GetIntentionsAsync() => real.GetIntentionsAsync();
        public Task SurfaceAsync() => real.SurfaceAsync();
        public Task PromisedAsync(Promised promised) => real.PromisedAsync(promised);
        public Task SettledAsync(Guid promiseId) => real.SettledAsync(promiseId);
        public Task<bool> GotBackAsync(Guid roomId) => real.GotBackAsync(roomId);
    }
}
