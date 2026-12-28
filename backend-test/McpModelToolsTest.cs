using System.Security.Claims;
using ModelContextProtocol;
using Moq;
using Orleans.TestKit;
using PartyTown.Grains.Generation;
using PartyTown.Mcp;
using PartyTown.Services.Auth;

namespace BackendTest;

public class McpModelToolsTest : TestKitBase
{
    private static readonly LlmProviderEntry Jev = new()
    {
        Id = Guid.NewGuid(),
        Type = "openrouter",
        BaseUrl = "https://openrouter.ai/api/v1",
        ApiKey = "the-key",
        ModelName = "~typesafe/jev-latest",
        SupportedComplexities = JobComplexity.Decisions,
        Priority = 1,
    };

    private static ClaimsPrincipal Agent(bool admin)
    {
        var claims = new List<Claim> { new(ClerkAuth.UserIdClaim, "user_a") };
        if (admin) claims.Add(new Claim(ClaimTypes.Role, ClerkAuth.AdminRole));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private (ModelTools Tools, Mock<ILlmProviderConfigGrain> Config) Tools()
    {
        var config = Silo.AddProbe<ILlmProviderConfigGrain>(0);
        config.Setup(c => c.GetProvidersAsync()).ReturnsAsync(() => new List<LlmProviderEntry> { Jev });
        config.Setup(c => c.AddProviderAsync(It.IsAny<LlmProviderEntry>())).ReturnsAsync((LlmProviderEntry e) => e with { Id = Guid.NewGuid() });
        config.Setup(c => c.UpdateProviderAsync(It.IsAny<LlmProviderEntry>())).ReturnsAsync((LlmProviderEntry e) => e);
        var router = Silo.AddProbe<ILlmRouterGrain>(0);
        router.Setup(r => r.GetAvailabilityAsync()).ReturnsAsync(new List<ProviderAvailability> { new(Jev.Id, ProviderState.Benched, "402", null) });
        return (new ModelTools(Silo.GrainFactory), config);
    }

    [Fact]
    public async Task OnlyAnAdmin_ListsTheModels_WithoutKeys_AndWhyOneIsBenched()
    {
        var (tools, _) = Tools();

        await Assert.ThrowsAsync<McpException>(() => tools.ListModelsAsync(Agent(admin: false)));
        var row = Assert.Single(await tools.ListModelsAsync(Agent(admin: true)));

        Assert.Equal(("~typesafe/jev-latest", "Decisions", 1, "benched: 402"), (row.Model, row.Tiers, row.Priority, row.State));
        Assert.DoesNotContain("the-key", row.ToString());
        Assert.False(row.Reserved);
    }

    [Fact]
    public async Task AReservedModel_SaysSo_AndStaysReservedWhenItsTiersChange()
    {
        var (tools, config) = Tools();
        config.Setup(c => c.GetProvidersAsync()).ReturnsAsync(() => new List<LlmProviderEntry> { Jev with { Reserved = true } });

        Assert.True(Assert.Single(await tools.ListModelsAsync(Agent(admin: true))).Reserved);
        Assert.True((await tools.ChangeModelAsync(Agent(admin: true), Jev.Id, tiers: "CharacterDepth")).Reserved);
    }

    [Fact]
    public async Task AnAddedModel_ReusesTheServiceAndKeyOfTheOneItIsLike()
    {
        var (tools, config) = Tools();

        await Assert.ThrowsAsync<McpException>(() => tools.AddModelAsync(Agent(admin: false), Jev.Id, "perplexity/pplx-decider-v1.3:free", "Decisions", 0));
        await Assert.ThrowsAsync<McpException>(() => tools.AddModelAsync(Agent(admin: true), Jev.Id, "m", "Decisions, Dreams", 0));
        await Assert.ThrowsAsync<McpException>(() => tools.AddModelAsync(Agent(admin: true), Guid.NewGuid(), "m", "Decisions", 0));
        var added = await tools.AddModelAsync(Agent(admin: true), Jev.Id, " perplexity/pplx-decider-v1.3:free ", "decisions", 0);

        Assert.Equal(("perplexity/pplx-decider-v1.3:free", "Decisions", 0), (added.Model, added.Tiers, added.Priority));
        config.Verify(c => c.AddProviderAsync(It.Is<LlmProviderEntry>(e =>
            e.Type == Jev.Type && e.BaseUrl == Jev.BaseUrl && e.ApiKey == Jev.ApiKey && e.SupportedComplexities == JobComplexity.Decisions)), Times.Once);
    }

    [Fact]
    public async Task AChange_KeepsWhatItLeavesOut()
    {
        var (tools, config) = Tools();

        var changed = await tools.ChangeModelAsync(Agent(admin: true), Jev.Id, priority: 2);

        Assert.Equal(("~typesafe/jev-latest", 2, true), (changed.Model, changed.Priority, changed.Enabled));
        config.Verify(c => c.UpdateProviderAsync(It.Is<LlmProviderEntry>(e => e.ApiKey == Jev.ApiKey && e.Priority == 2 && e.SupportedComplexities == JobComplexity.Decisions)), Times.Once);
    }

    [Fact]
    public async Task OnlyAnAdmin_RemovesAModel()
    {
        var (tools, config) = Tools();

        await Assert.ThrowsAsync<McpException>(() => tools.RemoveModelAsync(Agent(admin: false), Jev.Id));
        Assert.Equal("Removed ~typesafe/jev-latest.", await tools.RemoveModelAsync(Agent(admin: true), Jev.Id));

        config.Verify(c => c.RemoveProviderAsync(Jev.Id), Times.Once);
    }
}
