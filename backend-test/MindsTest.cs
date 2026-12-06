using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.World;
using PartyTown.World.Mind;

namespace BackendTest;

public class MindsTest(WorldLifeTest.Fixture fx) : IClassFixture<WorldLifeTest.Fixture>
{
    private sealed class Folder(Func<string?> answer) : IWorldLlm
    {
        public readonly ConcurrentQueue<(JobComplexity Tier, string System, string User)> Asked = new();

        public Task<string?> CompleteAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
        {
            Asked.Enqueue((preferred, system, user));
            return Task.FromResult(answer());
        }

        public Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null,
            IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
            => Task.FromResult<JsonObject?>(null);
    }

    private Minds MindsWith(IWorldLlm llm) => new(fx.GrainFactory, llm, NullLogger<Minds>.Instance);

    private static readonly CastMember Denise = new() { Id = Guid.NewGuid(), Name = "Denise", SystemPrompt = "A hacker.", DefaultDriver = DriverKind.LLM };

    private IPersonaMindGrain MindOf(Guid partyId, Guid personaId) => fx.GrainFactory.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, personaId));

    private static MindEntry[] Stretch(int count, Func<int, string?>? privy = null)
    {
        var now = DateTimeOffset.UtcNow;
        return Enumerable.Range(0, count)
            .Select(i => MindEntries.Thought($"thought {i}", null, privy?.Invoke(i), false, now.AddMinutes(-(count - i)).ToUnixTimeMilliseconds()))
            .ToArray();
    }

    [Fact]
    public async Task Off_NotesNothing_AndReadsNull()
    {
        var partyId = Guid.NewGuid();
        await fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).UpdateAsync(null, null, null, mind: false);
        var minds = MindsWith(new Folder(() => "gist"));

        await minds.NoteAsync(partyId, Denise.Id, MindEntries.Mull("hm", 1));
        await minds.MulledAsync(partyId, Denise.Id, 5, true, new[] { "a" });

        Assert.False(await minds.OnAsync(partyId));
        Assert.Null(await minds.ReadAsync(partyId, Denise.Id));
        var raw = await MindOf(partyId, Denise.Id).GetAsync();
        Assert.Empty(raw.Entries);
        Assert.Equal(0, raw.MulledAt);
    }

    [Fact]
    public async Task On_ByDefault_NotesAndReads()
    {
        var partyId = Guid.NewGuid();
        var minds = MindsWith(new Folder(() => "gist"));

        await minds.NoteAsync(partyId, Denise.Id, MindEntries.Mull("hm", 1));

        Assert.True((await fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).GetStatusAsync()).Mind);
        Assert.Equal("hm", (await minds.ReadAsync(partyId, Denise.Id))!.Entries.Single().Text);
    }

    [Fact]
    public async Task Tidy_AtRestWithFifty_FoldsThroughTheModel_AndKeepsPrivateEntriesFromIt()
    {
        var partyId = Guid.NewGuid();
        var llm = new Folder(() => "A slow morning; Mirjam still owes me a book.");
        var minds = MindsWith(llm);
        await MindOf(partyId, Denise.Id).NoteAsync(Stretch(50, i => i % 10 == 3 ? "dmroom" : null).ToList());

        await minds.TidyAsync(partyId, Denise, atRest: true);

        var mind = await MindOf(partyId, Denise.Id).GetAsync();
        Assert.Equal(MindRules.Kept, mind.Entries.Count);
        Assert.Equal("thought 30", mind.Entries[0].Text);
        Assert.Equal("A slow morning; Mirjam still owes me a book.", mind.Gist);
        var (tier, system, user) = Assert.Single(llm.Asked);
        Assert.Equal(JobComplexity.CharacterThoughts, tier);
        Assert.StartsWith("You are Denise.", system);
        Assert.Contains("thought 0", user);
        Assert.Contains("thought 29", user);
        Assert.DoesNotContain("thought 3\n", user + "\n");
        Assert.DoesNotContain("thought 13", user);
        Assert.DoesNotContain("thought 30", user);
    }

    [Fact]
    public async Task Tidy_PassesTheOldGistOn()
    {
        var partyId = Guid.NewGuid();
        var llm = new Folder(() => "new gist");
        var minds = MindsWith(llm);
        var grain = MindOf(partyId, Denise.Id);
        await grain.FoldAsync(0, "old gist", 0);
        await grain.NoteAsync(Stretch(50).ToList());

        await minds.TidyAsync(partyId, Denise, atRest: true);

        Assert.StartsWith("Earlier, as it had stayed with you: old gist", Assert.Single(llm.Asked).User);
        Assert.Equal("new gist", (await grain.GetAsync()).Gist);
    }

    [Fact]
    public async Task Tidy_NotDue_DoesNotAsk()
    {
        var partyId = Guid.NewGuid();
        var llm = new Folder(() => "gist");
        await MindOf(partyId, Denise.Id).NoteAsync(Stretch(50).ToList());

        await MindsWith(llm).TidyAsync(partyId, Denise, atRest: false);

        Assert.Empty(llm.Asked);
        Assert.Equal(50, (await MindOf(partyId, Denise.Id).GetAsync()).Entries.Count);
    }

    [Fact]
    public async Task Tidy_CallFailsUnderNinety_RemovesNothing()
    {
        var partyId = Guid.NewGuid();
        await MindOf(partyId, Denise.Id).NoteAsync(Stretch(60).ToList());

        await MindsWith(new Folder(() => throw new HttpRequestException("down"))).TidyAsync(partyId, Denise, atRest: true);
        await MindsWith(new Folder(() => null)).TidyAsync(partyId, Denise, atRest: true);

        var mind = await MindOf(partyId, Denise.Id).GetAsync();
        Assert.Equal(60, mind.Entries.Count);
        Assert.Null(mind.Gist);
    }

    [Fact]
    public async Task Tidy_CallFailsAtNinety_DropsTheOldestWithoutAGist()
    {
        var partyId = Guid.NewGuid();
        var grain = MindOf(partyId, Denise.Id);
        await grain.FoldAsync(0, "kept gist", 0);
        await grain.NoteAsync(Stretch(95).ToList());

        await MindsWith(new Folder(() => throw new HttpRequestException("down"))).TidyAsync(partyId, Denise, atRest: false);

        var mind = await grain.GetAsync();
        Assert.Equal(MindRules.Kept, mind.Entries.Count);
        Assert.Equal("kept gist", mind.Gist);
    }

    [Fact]
    public async Task Tidy_OnlyPrivateToFold_DropsThemWithoutAsking()
    {
        var partyId = Guid.NewGuid();
        var llm = new Folder(() => "gist");
        await MindOf(partyId, Denise.Id).NoteAsync(Stretch(50, i => i < 30 ? "dmroom" : null).ToList());

        await MindsWith(llm).TidyAsync(partyId, Denise, atRest: true);

        Assert.Empty(llm.Asked);
        var mind = await MindOf(partyId, Denise.Id).GetAsync();
        Assert.Equal(MindRules.Kept, mind.Entries.Count);
        Assert.Null(mind.Gist);
    }

    [Fact]
    public async Task Privy_DmWithAHumanIsPrivate_BetweenPersonasIsNot_UnknownIsPrivate()
    {
        var partyId = Guid.NewGuid();
        var (ann, bo, tim) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var participants = new List<PartyParticipant>
        {
            new() { Id = ann, Name = "Ann", Driver = DriverKind.LLM },
            new() { Id = bo, Name = "Bo", Driver = DriverKind.LLM },
            new() { Id = tim, Name = "Tim", Driver = DriverKind.User },
        };
        await fx.GrainFactory.GetGrain<IPartyRootGrain>(Guid.Empty).AddParty(new PartyInfo { Id = partyId, Name = "world", Participants = participants });
        var party = fx.GrainFactory.GetGrain<IPartyGrain>(partyId);
        await party.SetParticipants(participants);
        var human = await party.GetOrCreateDirectChatAsync(ann, tim);
        var personas = await party.GetOrCreateDirectChatAsync(ann, bo);
        var minds = MindsWith(new Folder(() => null));
        var unknown = Guid.NewGuid();

        Assert.Equal(human.Id.ToString("N"), await minds.PrivyAsync(partyId, human.Id));
        Assert.Null(await minds.PrivyAsync(partyId, personas.Id));
        Assert.Equal(unknown.ToString("N"), await minds.PrivyAsync(partyId, unknown));
    }


    [Fact]
    public async Task Privy_APublicRoomIsAskedEveryTime_SoAHumanJoiningCountsAtOnce_AndPrivateIsRemembered()
    {
        var partyId = Guid.NewGuid();
        var room = Guid.NewGuid();
        var (ann, bo, tim) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var members = new List<Guid> { ann, bo };
        var party = new Mock<IPartyGrain>();
        party.Setup(p => p.GetChatGroups()).ReturnsAsync(() => new List<ChatGroupInfo> { new() { Id = room, Name = "the three of us", Kind = ChatGroupKinds.Group } });
        party.Setup(p => p.GetParty()).ReturnsAsync(new PartyInfo
        {
            Id = partyId,
            Participants = new List<PartyParticipant>
            {
                new() { Id = ann, Name = "Ann", Driver = DriverKind.LLM },
                new() { Id = bo, Name = "Bo", Driver = DriverKind.LLM },
                new() { Id = tim, Name = "Tim", Driver = DriverKind.User },
            },
        });
        var clock = new Mock<IWorldClockGrain>();
        clock.Setup(c => c.GetClaimedAsync()).ReturnsAsync(new List<Guid>());
        var chat = new Mock<IChatGroupGrain>();
        chat.Setup(c => c.GetParticipantIdsAsync()).Returns(() => Task.FromResult<IReadOnlySet<Guid>>(members.ToHashSet()));
        var grains = new Mock<IGrainFactory>();
        grains.Setup(f => f.GetGrain<IPartyGrain>(partyId, null)).Returns(party.Object);
        grains.Setup(f => f.GetGrain<IWorldClockGrain>(partyId, null)).Returns(clock.Object);
        grains.Setup(f => f.GetGrain<IChatGroupGrain>(room, null)).Returns(chat.Object);
        var minds = new Minds(grains.Object, new Folder(() => null), NullLogger<Minds>.Instance);

        var amongPersonas = await minds.PrivyAsync(partyId, room);
        members.Add(tim);
        var joined = await minds.PrivyAsync(partyId, room);
        members.Remove(tim);
        var left = await minds.PrivyAsync(partyId, room);

        Assert.Null(amongPersonas);
        Assert.Equal(MindRules.PrivyOf(room), joined);
        Assert.Equal(MindRules.PrivyOf(room), left);
    }
}
