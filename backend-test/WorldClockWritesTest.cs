using System.Collections.Concurrent;
using BackendTest.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Orleans.Hosting;
using Orleans.Storage;
using Orleans.TestingHost;
using PartyTown.Services.Memory;
using PartyTown.World;

namespace BackendTest;

public class WorldClockWritesTest(WorldClockWritesTest.Fixture fx) : IClassFixture<WorldClockWritesTest.Fixture>
{
    [Fact]
    public async Task AWriteFromADetachedLifeTurn_AndARequestWrite_BothLand_WithoutAVersionConflict()
    {
        var partyId = Guid.NewGuid();
        var ghost = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeMilliseconds();
        var clock = fx.GrainFactory.GetGrain<IWorldClockGrain>(partyId);
        fx.Writes.Hold(state => state is WorldClockState s && s.Activities.Any(a => a.PersonaId == ghost));

        Assert.True(await clock.TickNowAsync(ghost, null));
        await fx.Writes.Held.WaitAsync(TimeSpan.FromSeconds(30));
        var reminding = await Record.ExceptionAsync(() => clock.RemindAsync(ghost, at));
        await fx.Writes.Written.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Null(reminding);
        Assert.Empty(fx.Writes.Failures);
        var stored = new GrainState<WorldClockState>();
        await fx.Writes.Inner.ReadStateAsync("worldclock", clock.GetGrainId(), stored);
        Assert.Equal(at, stored.State.Reminders[ghost]);
        Assert.Contains(stored.State.Activities, a => a.PersonaId == ghost);
    }

    public sealed class HeldWrites(IGrainStorage inner) : IGrainStorage, ILifecycleParticipant<ISiloLifecycle>
    {
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);
        private readonly Lock _lock = new();
        private Func<object?, bool>? _hold;
        private GrainId? _holding;
        private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _another = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _written = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IGrainStorage Inner => inner;
        public ConcurrentQueue<Exception> Failures { get; } = new();
        public Task Held => _held.Task;
        public Task Written => _written.Task;

        public void Hold(Func<object?, bool> which)
        {
            lock (_lock) _hold = which;
        }

        public async Task WriteStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
        {
            bool hold;
            lock (_lock)
            {
                hold = _hold?.Invoke(grainState.State) == true;
                if (hold)
                {
                    _hold = null;
                    _holding = grainId;
                }
                else if (_holding == grainId) _another.TrySetResult();
            }
            if (hold)
            {
                _held.TrySetResult();
                await Task.WhenAny(_another.Task, Task.Delay(Patience));
            }
            var started = new GrainState<T>(grainState.State, grainState.ETag) { RecordExists = grainState.RecordExists };
            try
            {
                await inner.WriteStateAsync(stateName, grainId, started);
                (grainState.ETag, grainState.RecordExists) = (started.ETag, started.RecordExists);
            }
            catch (Exception ex)
            {
                Failures.Enqueue(ex);
                throw;
            }
            finally
            {
                if (hold) _written.TrySetResult();
            }
        }

        public Task ReadStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
            => inner.ReadStateAsync(stateName, grainId, grainState);

        public Task ClearStateAsync<T>(string stateName, GrainId grainId, IGrainState<T> grainState)
            => inner.ClearStateAsync(stateName, grainId, grainState);

        public void Participate(ISiloLifecycle lifecycle)
        {
        }
    }

    public sealed class Fixture : IAsyncLifetime
    {
        private static string _connection = string.Empty;
        private TestCluster _cluster = null!;

        public IGrainFactory GrainFactory => _cluster.GrainFactory;
        public HeldWrites Writes => (HeldWrites)((InProcessSiloHandle)_cluster.Primary).SiloHost.Services.GetRequiredKeyedService<IGrainStorage>("parties");

        public async Task InitializeAsync()
        {
            _connection = Environment.GetEnvironmentVariable("PARTYTOWN_TEST_CONN") ?? await AgeDb.ConnectionStringAsync();
            var builder = new TestClusterBuilder(1);
            builder.AddSiloBuilderConfigurator<SiloConfigurator>();
            _cluster = builder.Build();
            await _cluster.DeployAsync();
        }

        public Task DisposeAsync() => _cluster.DisposeAsync().AsTask();

        private sealed class SiloConfigurator : ISiloConfigurator
        {
            public void Configure(ISiloBuilder siloBuilder)
            {
                siloBuilder.ConfigureDefaults();
                siloBuilder.AddAdoNetGrainStorage("parties-db", options =>
                {
                    options.Invariant = "Npgsql";
                    options.ConnectionString = _connection;
                });
                siloBuilder.ConfigureServices(services =>
                {
                    services.AddKeyedSingleton<IGrainStorage>("parties", (sp, _) => new HeldWrites(sp.GetRequiredKeyedService<IGrainStorage>("parties-db")));
                    services.AddSingleton(Mock.Of<IWorldLlm>());
                    services.AddSingleton(Mock.Of<IStanceConsolidator>());
                    services.AddSingleton<ConsolidationService>();
                    services.AddSingleton<WorldMemory>();
                    services.AddSingleton<PartyTown.World.Work.Workplaces>();
                    services.AddSingleton<PartyTown.World.Work.Responsibilities>();
                });
            }
        }
    }
}
