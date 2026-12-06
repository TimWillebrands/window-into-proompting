using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PartyTown.Grains.Generation;
using PartyTown.World;

namespace BackendTest;

public class WorldLlmTurnsTest
{
    private static (IWorldLlm Llm, List<LlmGenerationJob> Jobs) Capturing(string raw)
    {
        var jobs = new List<LlmGenerationJob>();
        var endpoint = new Mock<ILlmEndpointGrain>();
        endpoint.Setup(e => e.CompleteOneShotAsync(It.IsAny<LlmGenerationJob>(), It.IsAny<CancellationToken>()))
            .Callback<LlmGenerationJob, CancellationToken>((job, _) => jobs.Add(job))
            .ReturnsAsync(raw);
        var router = new Mock<ILlmRouterGrain>();
        router.Setup(r => r.RouteAsync(It.IsAny<JobComplexity>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(endpoint.Object);
        router.Setup(r => r.AssignedEndpointAsync(It.IsAny<Guid>(), It.IsAny<JobComplexity>(), It.IsAny<CancellationToken>())).ReturnsAsync(endpoint.Object);
        var grains = new Mock<IGrainFactory>();
        grains.Setup(g => g.GetGrain<ILlmRouterGrain>(0, null)).Returns(router.Object);
        return (new WorldLlm(grains.Object, NullLogger<WorldLlm>.Instance), jobs);
    }

    private static LlmChatMessage Msg(string role, string content) => new() { Role = role, Content = content };

    [Fact]
    public async Task Turns_GoBetweenSystemAndUser()
    {
        var (llm, jobs) = Capturing("a mull");
        var turns = new[] { Msg("user", "<did>walks</did>"), Msg("assistant", "I wonder") };

        Assert.Equal("a mull", await llm.CompleteAsync(JobComplexity.CharacterThoughts, "sys", turns, "go on", default));

        Assert.Equal(new[] { ("system", "sys"), ("user", "<did>walks</did>"), ("assistant", "I wonder"), ("user", "go on") },
            jobs.Single().Messages.Select(m => (m.Role, m.Content)));
    }

    [Fact]
    public async Task Turns_TrailingUserTurnTakesTheUserText()
    {
        var (llm, jobs) = Capturing("""{"thought": "t", "intent": "i", "decline": false}""");
        var turns = new[] { Msg("assistant", "{}"), Msg("user", "<did>walks</did>") };

        var json = await llm.For(Guid.NewGuid()).CompleteJsonAsync(JobComplexity.General, "sys", turns, "# What you've decided", default,
            fields: new[] { "thought", "intent" }, flags: new[] { "decline" });

        Assert.Equal("t", json!["thought"]!.GetValue<string>());
        Assert.Equal(new[] { ("system", "sys"), ("assistant", "{}"), ("user", "<did>walks</did>\n\n# What you've decided") },
            jobs.Single().Messages.Select(m => (m.Role, m.Content)));
        Assert.NotNull(jobs.Single().ResponseFormat);
    }

    [Fact]
    public async Task NoTurns_IsTheOldCall()
    {
        var (llm, jobs) = Capturing("ok");

        await llm.CompleteAsync(JobComplexity.General, "sys", Array.Empty<LlmChatMessage>(), "u", default);
        await llm.CompleteAsync(JobComplexity.General, "sys", "u", default);

        Assert.All(jobs, j => Assert.Equal(new[] { ("system", "sys"), ("user", "u") }, j.Messages.Select(m => (m.Role, m.Content))));
    }

    private sealed class Plain : IWorldLlm
    {
        public string? User;

        public Task<string?> CompleteAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
        {
            User = user;
            return Task.FromResult<string?>("said");
        }

        public Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null,
            IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
            => Task.FromResult<JsonObject?>(null);
    }

    [Fact]
    public async Task Turns_OnAFakeWithoutThem_FallBackToTheOldCall()
    {
        var fake = new Plain();
        IWorldLlm llm = fake;

        Assert.Equal("said", await llm.CompleteAsync(JobComplexity.General, "sys", new[] { Msg("user", "x") }, "u", default));
        Assert.Equal("u", fake.User);
    }
}
