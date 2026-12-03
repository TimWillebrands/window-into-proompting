using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Desires;
using PartyTown.World.Reflex;
using PartyTown.World.Self;

namespace BackendTest;

public class PromiseIntentionsTest(ReflexWorldTest.Fixture fx) : IClassFixture<ReflexWorldTest.Fixture>
{
    private IGrainFactory Grains => fx.GrainFactory;

    private async Task<(Guid Party, Guid Denise, Guid Hana)> WorldAsync()
    {
        var (partyId, denise, hana) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await Grains.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(new Persona(denise, "Denise", "You are Denise.", "A designer."));
        await Grains.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(new Persona(hana, "Hana", "You are Hana.", "A nurse."));
        var participants = new List<PartyParticipant>
        {
            new() { Id = denise, Name = "Denise", Driver = DriverKind.LLM },
            new() { Id = hana, Name = "Hana", Driver = DriverKind.LLM },
        };
        await Grains.GetGrain<IPartyRootGrain>(Guid.Empty).AddParty(new PartyInfo { Id = partyId, Name = "world", Participants = participants });
        await Grains.GetGrain<IPartyGrain>(partyId).SetParticipants(participants);
        await Grains.GetGrain<IWorldClockGrain>(partyId).UpdateAsync(false, null, null);
        return (partyId, denise, hana);
    }

    private IPersonaReflexGrain Reflex(Guid party, Guid who) => Grains.GetGrain<IPersonaReflexGrain>(WorldKeys.Life(party, who));

    private IDesiresGrain Desires(Guid party, Guid who) => Grains.GetGrain<IDesiresGrain>(WorldKeys.Life(party, who));

    private static Promised Promise(Guid room, Guid to, bool human = false, Guid? id = null)
        => new(room, to, "Hana", human, "what time does the market close?", id ?? Guid.NewGuid(), Noon.Instance.GetUtcNow().AddMinutes(40).ToUnixTimeMilliseconds());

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
        Assert.False(await Reflex(party, denise).HoldsAsync(room, hana));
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
        Assert.True(await Reflex(party, denise).HoldsAsync(room, hana));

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
    public async Task AnAckLine_WhileReflexHoldsTheMessage_IsNotAlsoAPromise()
    {
        var (party, denise, hana) = await WorldAsync();
        await Grains.GetGrain<IWorldClockGrain>(party).UpdateAsync(true, null, null);
        var (dm, follow) = await ThreadAsync(party, denise, hana, PromiseRules.Answer);
        ReflexWorldTest.ScriptedJudge.Pick(ReflexOptions.Soon);
        await Reflex(party, denise).PerceiveAsync(new Percept(PerceptKind.Direct, hana, "Hana", false, "what time does the market close?", dm));
        await Grains.GetGrain<IWorldClockGrain>(party).UpdateAsync(false, null, null);

        await SayAsync(party, dm, denise, follow, "saw this, in the middle of something, will get back to you");
        await TestWait.UntilAsync(() => Task.FromResult(follow.Judge.Asked > 0), TimeSpan.FromSeconds(10));
        await Task.Delay(500);

        Assert.DoesNotContain((await Desires(party, denise).GetAsync()).Acquired, DesireRules.IsPromise);
        Assert.Null(Assert.Single(await Reflex(party, denise).GetIntentionsAsync()).PromiseId);
    }

    private async Task<(Guid Dm, Follow Follow)> ThreadAsync(Guid party, Guid denise, Guid hana, string kind)
    {
        var dm = (await Grains.GetGrain<IPartyGrain>(party).GetOrCreateDirectChatAsync(denise, hana)).Id;
        await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(hana, "what time does the market close?", null, null);
        var judge = new PromiseJudge(kind);
        return (dm, new Follow(new FollowThrough(judge, Grains, NullLogger<FollowThrough>.Instance), judge));
    }

    private async Task SayAsync(Guid party, Guid dm, Guid speaker, Follow follow, string line)
    {
        await Grains.GetGrain<IChatGroupGrain>(dm).SendNewMessageAsync(speaker, line, null, null);
        var asked = follow.Judge.Asked;
        follow.Through.Consider(party, dm, speaker);
        await TestWait.UntilAsync(() => Task.FromResult(follow.Judge.Asked > asked), TimeSpan.FromSeconds(10));
    }

    private async Task<Desire> PromiseAsync(Guid party, Guid who)
    {
        Desire? promise = null;
        await TestWait.UntilAsync(async () => (promise = (await Desires(party, who).GetAsync()).Acquired.FirstOrDefault(DesireRules.IsPromise)) is not null, TimeSpan.FromSeconds(10));
        await Task.Delay(300);
        return promise!;
    }

    private sealed record Follow(FollowThrough Through, PromiseJudge Judge);

    private sealed class PromiseJudge(string kind) : ISystemOneJudge
    {
        private int _asked;

        public int Asked => _asked;

        public Task<SystemOneAnswers> AskAsync(string state, IReadOnlyDictionary<string, SystemOneQuestion> questions, CancellationToken ct)
        {
            var answers = new SystemOneAnswers();
            answers.Nouls["promise"] = 0.9;
            answers.Choices["kind"] = new Dictionary<string, double> { [kind] = 1 };
            answers.Choices["when"] = new Dictionary<string, double> { [PromiseRules.Soon] = 1 };
            Interlocked.Increment(ref _asked);
            return Task.FromResult(answers);
        }
    }
}
