using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using BackendTest.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Hosting;
using Orleans.TestingHost;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.World;
using PartyTown.World.Self;

namespace BackendTest;

public class KnotDistillTest : IClassFixture<KnotDistillTest.Fixture>
{
    private readonly Fixture _fx;

    public KnotDistillTest(Fixture fx) => _fx = fx;

    private const string Sore = "You left Mara without a real goodbye and let three years of silence do the ending.";
    private const string Cover = "You go professional and make it about the other person.";
    private const string Want = "You'd want someone to see you not knowing what to do.";
    private const string Lens = "You read a room by the boundary someone is quietly holding.";

    private async Task<Persona> AddAsync(string name, string bio, Knot? knot = null, string? lens = null)
    {
        var persona = new Persona(Guid.NewGuid(), name, $"You are {name}. You keep your voice level.", bio) { Knot = knot, Lens = lens };
        await _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(persona);
        return await _fx.GrainFactory.GetGrain<IPersonaGrain>(persona.Id).GetPersona();
    }

    private int CallsFor(string name) => _fx.Llm.Calls.Count(c => c.User.Contains($"Name: {name}"));

    [Fact]
    public async Task WithNothingAuthored_TheKnotIsReadOffTheAuthoredSheet_AndKept()
    {
        var persona = await AddAsync("Lena Brandt", "Lena is a therapist who stopped answering Mara three years ago.");

        var read = await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);

        Assert.NotNull(read);
        Assert.True(read!.Distilled);
        Assert.False(read.KnotAuthored);
        Assert.False(read.LensAuthored);
        Assert.Equal(new Knot { Sore = Sore, Cover = Cover, Want = Want }, read.Knot);
        Assert.Equal(Lens, read.Lens);
        var call = Assert.Single(_fx.Llm.Calls, c => c.User.Contains("Name: Lena Brandt"));
        Assert.Contains("stopped answering Mara", call.User);
        Assert.Contains("You keep your voice level.", call.User);

        await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);
        Knots.Forget(persona.Id);
        var kept = await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);

        Assert.Equal(read.Knot, kept!.Knot);
        Assert.Equal(Lens, kept.Lens);
        Assert.Equal(1, CallsFor("Lena Brandt"));
    }

    [Fact]
    public async Task AnAuthoredKnotIsKept_AndOnlyTheLensIsReadOff()
    {
        var authored = new Knot { Sore = "You told your brother the shop was fine the week it closed.", Cover = "You talk about the weather.", Want = "You'd want him to ask again." };
        var persona = await AddAsync("Daan Visser", "Daan ran a bookshop until last spring.", authored);

        var read = await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);

        Assert.Equal(authored, read!.Knot);
        Assert.True(read.KnotAuthored);
        Assert.False(read.LensAuthored);
        Assert.Equal(Lens, read.Lens);
    }

    [Fact]
    public async Task WithBothAuthored_NothingIsAsked()
    {
        var authored = new Knot { Sore = "You told your brother the shop was fine the week it closed." };
        var persona = await AddAsync("Noor Smit", "Noor runs a bar.", authored, "You see who is being served last.");

        var read = await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);

        Assert.Equal(authored.Sore, read!.Knot!.Sore);
        Assert.Equal("You see who is being served last.", read.Lens);
        Assert.True(read.KnotAuthored && read.LensAuthored);
        Assert.Equal(0, CallsFor("Noor Smit"));
    }

    [Fact]
    public async Task APlainSheet_HasNoKnot_AndStillALens()
    {
        var persona = await AddAsync("Plain Piet", "Piet works the counter at a cafe and likes cycling.");

        var read = await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);

        Assert.NotNull(read);
        Assert.True(read!.Distilled);
        Assert.Null(read.Knot);
        Assert.Equal(Lens, read.Lens);
    }

    [Fact]
    public async Task ARead_WhoseSentenceIsNotInTheSheet_HasNoKnot_AndStillALens()
    {
        var persona = await AddAsync("Made Up Ilse", "Ilse teaches swimming to adults at the Zuiderbad.");

        var read = await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);

        Assert.True(read!.Distilled);
        Assert.Null(read.Knot);
        Assert.Equal(Lens, read.Lens);
        Assert.Equal(1, CallsFor("Made Up Ilse"));
    }

    [Fact]
    public async Task ARead_ThatNamesSomeoneTheSheetDoesNot_HasNoKnot()
    {
        var persona = await AddAsync("Kees de Wit", "Kees fixes bikes on the Overtoom and closes early on Fridays.");

        var read = await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);

        Assert.True(read!.Distilled);
        Assert.Null(read.Knot);
        Assert.Equal(Lens, read.Lens);
    }

    [Fact]
    public async Task AChangedSheet_IsReadAgain()
    {
        var persona = await AddAsync("Ruben Bakker", "Ruben does sound for small venues.");
        await Knots.EnsureKnownAsync(_fx.GrainFactory, persona);
        Assert.Equal(1, CallsFor("Ruben Bakker"));

        var grain = _fx.GrainFactory.GetGrain<IPersonaGrain>(persona.Id);
        await grain.SetPersona(persona with { Bio = "Ruben does sound for small venues and hasn't called home since March." });
        await Knots.EnsureKnownAsync(_fx.GrainFactory, await grain.GetPersona());

        Assert.Equal(2, CallsFor("Ruben Bakker"));
    }

    [Fact]
    public async Task AHuman_HasNoKnot()
    {
        var persona = await AddAsync("Tim", "A real person.");
        var human = CastMember.Create(new PartyParticipant { Id = persona.Id, Name = persona.Name, Driver = DriverKind.User }, persona) with { DefaultDriver = DriverKind.User };

        Assert.Null(await Knots.EnsureKnownAsync(_fx.GrainFactory, human));
        Assert.Equal(0, CallsFor("Tim"));
    }

    public sealed class KnotLlm : IWorldLlm
    {
        public sealed record Call(string System, string User);

        public ConcurrentQueue<Call> Calls { get; } = new();

        public Task<string?> CompleteAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
            => Task.FromResult<string?>(null);

        public Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null,
            IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        {
            if (!system.Contains("say what they carry")) return Task.FromResult<JsonObject?>(null);
            Calls.Enqueue(new Call(system, user));
            var bio = user.Split("Who they are:\n")[^1].Split('\n')[0];
            var json = new JsonObject
            {
                ["from"] = user.Contains("Plain Piet") ? "none" : user.Contains("Made Up Ilse") ? "Your younger brother stopped speaking to you after the wedding." : bio,
                ["sore"] = user.Contains("Plain Piet") ? "none" : user.Contains("Made Up Ilse") ? "Your younger brother stopped speaking to you after the wedding you missed." : Sore,
                ["cover"] = Cover,
                ["want"] = Want,
                ["lens"] = Lens,
            };
            return Task.FromResult<JsonObject?>(json);
        }
    }

    public sealed class Fixture : IAsyncLifetime
    {
        public static readonly KnotLlm Shared = new();
        public TestCluster Cluster { get; private set; } = null!;
        public IGrainFactory GrainFactory => Cluster.GrainFactory;
        public KnotLlm Llm => Shared;

        public Task InitializeAsync()
        {
            var builder = new TestClusterBuilder(1);
            builder.AddSiloBuilderConfigurator<SiloConfigurator>();
            Cluster = builder.Build();
            return Cluster.DeployAsync();
        }

        public Task DisposeAsync() => Cluster.DisposeAsync().AsTask();

        private sealed class SiloConfigurator : ISiloConfigurator
        {
            public void Configure(ISiloBuilder siloBuilder)
            {
                siloBuilder.ConfigureDefaults();
                siloBuilder.ConfigureServices(services => services.AddSingleton<IWorldLlm>(Shared));
            }
        }
    }
}
