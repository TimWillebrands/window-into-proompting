using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Orleans.Hosting;
using PartyTown.Services.Memory;
using PartyTown.Services.ResponsePipeline;
using PartyTown.World;
using PartyTown.World.Mind;

namespace BackendTest.Infrastructure;

internal static class TestSiloDefaults
{
    public static ISiloBuilder ConfigureDefaults(this ISiloBuilder siloBuilder)
    {
        siloBuilder
            .AddMemoryGrainStorage("parties")
            .AddMemoryGrainStorage("personas")
            .AddMemoryGrainStorage("urls")
            .AddMemoryGrainStorage("imports")
            .AddMemoryGrainStorage("PubSubStore")
            .AddStateStorageBasedLogConsistencyProvider("PartyStateStorage")
            .AddMemoryStreams("party-streams");

        siloBuilder.ConfigureServices(services =>
        {
            services.AddSingleton<PartyTown.Services.SystemOne.ISystemOneJudge>(new MenuJudge(() => null));
            services.AddSingleton<RaceTrigger>();
            services.AddSingleton(SpeakingBackoff.None);
            services.AddSingleton<ResponsePipeline>();
            services.AddSingleton(sp => new Minds(
                sp.GetRequiredService<IGrainFactory>(),
                sp.GetService<IWorldLlm>() ?? Unanswered.Instance,
                sp.GetRequiredService<ILogger<Minds>>()));
            services.AddSingleton<IMemoryRepository>(_ =>
            {
                var mock = new Mock<IMemoryRepository>();
                mock.Setup(m => m.RecallAsync(
                        It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyList<Guid>>(),
                        It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>(), It.IsAny<Guid?>()))
                    .ReturnsAsync(Array.Empty<RecalledMemory>());
                mock.Setup(m => m.RecallStancesAsync(
                        It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<IReadOnlyList<Guid>>(),
                        It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Array.Empty<StanceLine>());
                mock.Setup(m => m.ListStancesAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Array.Empty<StanceRecord>());
                return mock.Object;
            });
        });

        return siloBuilder;
    }
}

internal sealed class Unanswered : IWorldLlm
{
    public static readonly Unanswered Instance = new();

    public Task<string?> CompleteAsync(PartyTown.Grains.Generation.JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
        => Task.FromResult<string?>(null);

    public Task<System.Text.Json.Nodes.JsonObject?> CompleteJsonAsync(PartyTown.Grains.Generation.JobComplexity preferred, string system, string user, CancellationToken ct,
        double? temperature = null, IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null,
        Func<System.Text.Json.Nodes.JsonObject, string?>? refuse = null)
        => Task.FromResult<System.Text.Json.Nodes.JsonObject?>(null);
}
