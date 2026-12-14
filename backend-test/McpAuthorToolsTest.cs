using Microsoft.Extensions.Options;
using ModelContextProtocol;
using PartyTown.Grains;
using PartyTown.Mcp;
using PartyTown.Model;
using PartyTown.Services.Auth;
using PartyTown.World.Places;
using PartyTown.World.Relations;

namespace BackendTest;

public partial class WorldLifeTest
{
    private AuthorTools AuthorToolsFor(Guid partyId) => new(_fx.GrainFactory, Options.Create(new McpOptions { World = partyId }));

    [Fact]
    public async Task AnAdminsAgent_RewritesASheet_KeepingWhatItLeavesOut()
    {
        var (partyId, _, denise, _) = await PlayerWorldAsync();
        var tools = AuthorToolsFor(partyId);

        await Assert.ThrowsAsync<McpException>(() => tools.EditPersonaAsync(Agent(), denise, "You are someone else."));
        var edited = await tools.EditPersonaAsync(Agent(admin: true), denise, "  You are Denise, and you live alone.  ");

        Assert.Equal(("You are Denise, and you live alone.", "A hacker."), (edited.SystemPrompt, edited.Bio));
        Assert.Equal(edited.SystemPrompt, (await tools.GetPersonaAsync(denise)).SystemPrompt);
        await Assert.ThrowsAsync<McpException>(() => tools.EditPersonaAsync(Agent(admin: true), denise, " "));
        await Assert.ThrowsAsync<McpException>(() => tools.GetPersonaAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task TheDeskTools_WorkOnThisWorldsDesk_AndOnlyForAdmins()
    {
        var (partyId, _, _, _) = await PlayerWorldAsync();
        var tools = AuthorToolsFor(partyId);
        await _fx.GrainFactory.GetGrain<PartyTown.World.Desk.IDeskGrain>(partyId)
            .EnsureAsync("kamidana water", new List<string> { "not-done", "done" }, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        await Assert.ThrowsAsync<McpException>(() => tools.ReadDeskAsync(Agent()));
        await Assert.ThrowsAsync<McpException>(() => tools.AddDeskItemAsync(Agent(), "kamidana water", "water and salt"));
        var added = await tools.AddDeskItemAsync(Agent(admin: true), "kamidana water", "water and salt");

        Assert.Contains("[not-done] water and salt", added);
        Assert.Contains("water and salt", await tools.ReadDeskAsync(Agent(admin: true)));
        Assert.Empty((await _fx.GrainFactory.GetGrain<PartyTown.World.Desk.IDeskGrain>(Guid.Empty).GetAsync()).Forms);
    }

    [Fact]
    public async Task AnAdminsAgent_RenamesSomeone_HereAndInTheLibrary()
    {
        var (partyId, _, denise, _) = await PlayerWorldAsync();
        var tools = AuthorToolsFor(partyId);

        await Assert.ThrowsAsync<McpException>(() => tools.EditPersonaAsync(Agent(admin: true), denise, name: " "));
        var edited = await tools.EditPersonaAsync(Agent(admin: true), denise, name: " Denise Kuyper ");

        Assert.Equal(("Denise Kuyper", "You are Denise."), (edited.Name, edited.SystemPrompt));
        Assert.Equal("Denise Kuyper", (await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetCastAsync()).Single(c => c.Id == denise).Name);
        Assert.Equal("Denise Kuyper", (await PlacesOf(partyId).GetSnapshotAsync()).Bodies.Single(b => b.ParticipantId == denise).Name);
    }

    [Fact]
    public async Task AnAdminsAgent_MovesANewcomerIn_OnAutoWithAHome()
    {
        var (partyId, _, _, _) = await PlayerWorldAsync();
        var tools = AuthorToolsFor(partyId);

        await Assert.ThrowsAsync<McpException>(() => tools.MoveInAsync(Agent(), "Vlad", "# Vlad", "Vlad is old."));
        await Assert.ThrowsAsync<McpException>(() => tools.MoveInAsync(Agent(admin: true), "Vlad", " ", "Vlad is old."));
        var vlad = await tools.MoveInAsync(Agent(admin: true), " Vlad ", "# Vlad", "Vlad is old.", chattiness: 3);

        Assert.Equal(("Vlad", "Vlad is old.", 1.0), (vlad.Name, vlad.Bio, (await _fx.GrainFactory.GetGrain<IPersonaGrain>(vlad.Id).GetPersona()).Chattiness));
        Assert.Equal(DriverKind.LLM, (await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetParty()).Participants.Single(p => p.Id == vlad.Id).Driver);
        Assert.NotNull((await PlacesOf(partyId).GetSnapshotAsync()).Places.HomeOf(vlad.Id));
    }

    [Fact]
    public async Task AnAdminsAgent_MovesAPairInTogether_AndApart()
    {
        var (partyId, player, denise, _) = await PlayerWorldAsync();
        var tools = AuthorToolsFor(partyId);
        var relation = (await _fx.GrainFactory.GetGrain<IRelationsGrain>(partyId).DeclareAsync(denise, player, RelationKind.Married, "you married in Boxtel", false))!;

        await Assert.ThrowsAsync<McpException>(() => tools.ListRelationsAsync(Agent()));
        Assert.Equal("They live together.", await tools.LiveTogetherAsync(Agent(admin: true), relation.Id, denise));

        var row = Assert.Single(await tools.ListRelationsAsync(Agent(admin: true)));
        Assert.Equal(("Denise", "Sparky", "you married in Boxtel", true), (row.A, row.B, row.Story, row.LiveTogether));
        Assert.Contains(player, (await PlacesOf(partyId).GetSnapshotAsync()).Places.HomeOf(denise)!.Living());

        Assert.Equal("They live apart.", await tools.LiveTogetherAsync(Agent(admin: true), relation.Id));
        Assert.False(Assert.Single(await tools.ListRelationsAsync(Agent(admin: true))).LiveTogether);
    }

    [Fact]
    public async Task AnAdminsAgent_EndsARelation_WhichStaysAsTheirPast()
    {
        var (partyId, player, denise, _) = await PlayerWorldAsync();
        var tools = AuthorToolsFor(partyId);
        var relation = (await _fx.GrainFactory.GetGrain<IRelationsGrain>(partyId).DeclareAsync(denise, player, RelationKind.Married, null, false))!;

        await Assert.ThrowsAsync<McpException>(() => tools.EndRelationAsync(Agent(), relation.Id));
        await tools.EndRelationAsync(Agent(admin: true), relation.Id);

        var row = Assert.Single(await tools.ListRelationsAsync(Agent(admin: true)));
        Assert.Equal((RelationKind.Married, false), (row.Kind, row.Current));
        await Assert.ThrowsAsync<McpException>(() => tools.EndRelationAsync(Agent(admin: true), relation.Id));
    }

    [Fact]
    public async Task AnAdminsAgent_ForgetsARelation_AsIfItNeverWas()
    {
        var (partyId, player, denise, _) = await PlayerWorldAsync();
        var tools = AuthorToolsFor(partyId);
        var relation = (await _fx.GrainFactory.GetGrain<IRelationsGrain>(partyId).DeclareAsync(denise, player, RelationKind.Married, null, false))!;
        await tools.LiveTogetherAsync(Agent(admin: true), relation.Id, denise);

        await Assert.ThrowsAsync<McpException>(() => tools.ForgetRelationAsync(Agent(), relation.Id));
        await tools.ForgetRelationAsync(Agent(admin: true), relation.Id);

        Assert.Empty(await tools.ListRelationsAsync(Agent(admin: true)));
        Assert.DoesNotContain(player, (await PlacesOf(partyId).GetSnapshotAsync()).Places.HomeOf(denise)!.Living());
        await Assert.ThrowsAsync<McpException>(() => tools.ForgetRelationAsync(Agent(admin: true), relation.Id));
    }
}
