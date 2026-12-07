using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using ModelContextProtocol;
using Moq;
using PartyTown.Controllers;
using PartyTown.Grains;
using PartyTown.World;
using PartyTown.World.Mind;

namespace BackendTest;

public partial class WorldLifeTest
{
    private async Task<IPersonaMindGrain> MindWithAPastAsync(Guid partyId, Guid who, Guid room)
    {
        var mind = _fx.GrainFactory.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, who));
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await mind.NoteAsync(new List<MindEntry>
        {
            MindEntries.Said(room, "DM with Sparky", "Of course I'll keep it to myself.", "Sparky: don't tell anyone", MindRules.PrivyOf(room), now - 3_000),
            MindEntries.Thought("Pieter looked tired.", "ask him how he is", null, true, now - 2_000),
            MindEntries.Mull("The kettle again.\nWho takes a kettle?", now - 1_000),
        });
        await mind.MulledAsync(now - 1_000, true, new List<string> { "kettle" });
        return mind;
    }

    [Fact]
    public async Task GetMind_ByAnAdmin_ReadsTheEntriesOldestFirst_PrivyAsAFlag()
    {
        var (partyId, _, denise, _) = await PlayerWorldAsync();
        await MindWithAPastAsync(partyId, denise, Guid.NewGuid());

        var result = await new MindController(_fx.GrainFactory).GetMind(partyId, denise);

        var mind = Assert.IsType<MindRead>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal(("Denise", true, 1, (string?)null), (mind.Name, mind.On, mind.MullFruitless, mind.Gist));
        Assert.NotNull(mind.MulledAt);
        Assert.Equal(new[] { MindKinds.Said, MindKinds.Thought, MindKinds.Mull }, mind.Entries.Select(e => e.Kind));
        Assert.Equal(new[] { true, false, false }, mind.Entries.Select(e => e.Privy));
        Assert.All(mind.Entries, e => Assert.Equal(MindEntryRead.Own, e.Side));
        Assert.Equal(("ask him how he is", true), (mind.Entries[1].Intent, mind.Entries[1].Declined));
        Assert.Equal("Sparky: don't tell anyone", mind.Entries[0].Heard);
    }

    [Fact]
    public async Task GetMind_SomeoneNotInThatWorld_IsNotFound()
    {
        var (partyId, _, _, _) = await PlayerWorldAsync();

        var result = await new MindController(_fx.GrainFactory).GetMind(partyId, Guid.NewGuid());

        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task GetMind_SwitchedOff_StillReads_AndSaysSo()
    {
        var (partyId, _, denise, _) = await PlayerWorldAsync();
        await MindWithAPastAsync(partyId, denise, Guid.NewGuid());
        await _fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId).UpdateAsync(null, null, null, null, false);

        var result = await new MindController(_fx.GrainFactory).GetMind(partyId, denise);

        var mind = Assert.IsType<MindRead>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal((false, 3), (mind.On, mind.Entries.Count));
    }

    [Fact]
    public async Task AnAdminsAgent_ReadsAMind_OneLineAnEntry_NewestLast()
    {
        var (partyId, _, denise, _) = await PlayerWorldAsync();
        await MindWithAPastAsync(partyId, denise, Guid.NewGuid());
        var tools = AuthorToolsFor(partyId);

        await Assert.ThrowsAsync<McpException>(() => tools.GetMindAsync(Agent(), denise));
        await Assert.ThrowsAsync<McpException>(() => tools.GetMindAsync(Agent(admin: true), Guid.NewGuid()));
        var text = (await tools.GetMindAsync(Agent(admin: true), denise)).Split('\n');

        Assert.Equal(4, text.Length);
        Assert.StartsWith("Denise's Mind is on · last mull ", text[0]);
        Assert.EndsWith(" · 1 fruitless in a row", text[0]);
        Assert.EndsWith(" said [privy]: Of course I'll keep it to myself. ↩ Sparky: don't tell anyone", text[1]);
        Assert.EndsWith(" thought [declined]: Pieter looked tired. → ask him how he is", text[2]);
        Assert.EndsWith(" mull: The kettle again. Who takes a kettle?", text[3]);
    }

    [Fact]
    public void MindText_AFreshMind_SaysItNeverMulledAndIsEmpty()
    {
        var mind = MindRead.Of(Guid.NewGuid(), "Denise", false, new MindSnapshot { Gist = "I keep losing kettles." });

        Assert.Equal("Denise's Mind is off · never mulled · 0 fruitless in a row\nGist: I keep losing kettles.\nNothing in it yet.",
            PartyTown.Mcp.AuthorTools.MindText(mind, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task RemovedPlayer_EmptiesTheMindsThatCouldHoldThem()
    {
        var (partyId, player, denise, _) = await PlayerWorldAsync();
        var dm = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetOrCreateDirectChatAsync(player, denise);
        var hers = await MindWithAPastAsync(partyId, denise, dm.Id);
        var theirs = await MindWithAPastAsync(partyId, player, dm.Id);

        Assert.True(await new PlayerRemoval(_fx.GrainFactory).RemoveAsync(partyId, player));

        Assert.Empty((await hers.GetAsync()).Entries);
        Assert.Equal(0, (await hers.GetAsync()).MullFruitless);
        Assert.Empty((await theirs.GetAsync()).Entries);
    }

    [Fact]
    public async Task RemovedPlayer_AMindOutOfReach_StillRemovesThem()
    {
        var (partyId, player, _, _) = await PlayerWorldAsync();
        var unreachable = Mock.Of<IPersonaMindGrain>(m => m.ClearAsync() == Task.FromException(new TimeoutException("silo down")));

        Assert.True(await new PlayerRemoval(MindsOutOfReach.Over(_fx.GrainFactory, unreachable)).RemoveAsync(partyId, player));

        Assert.DoesNotContain((await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetParty()).Participants, p => p.Id == player);
    }

    public class MindsOutOfReach : DispatchProxy
    {
        private IGrainFactory _inner = null!;
        private IPersonaMindGrain _mind = null!;

        public static IGrainFactory Over(IGrainFactory inner, IPersonaMindGrain mind)
        {
            var proxy = Create<IGrainFactory, MindsOutOfReach>();
            var self = (MindsOutOfReach)(object)proxy;
            (self._inner, self._mind) = (inner, mind);
            return proxy;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method is { IsGenericMethod: true } && method.GetGenericArguments()[0] == typeof(IPersonaMindGrain)) return _mind;
            try { return method!.Invoke(_inner, args); }
            catch (TargetInvocationException ex) { throw ex.InnerException!; }
        }
    }
}
