using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using BackendTest.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Orleans.Hosting;
using Orleans.TestingHost;
using PartyTown.Controllers;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.World;
using PartyTown.World.Self;

namespace BackendTest;

public class BentDistillTest : IClassFixture<BentDistillTest.Fixture>
{
    private readonly Fixture _fx;

    public BentDistillTest(Fixture fx) => _fx = fx;

    private static async Task<T> Eventually<T>(Func<Task<T>> read, Func<T, bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            var value = await read();
            if (done(value) || DateTime.UtcNow > until) return value;
            await Task.Delay(25);
        }
    }

    private static CastMember Cast(Persona p) => new()
    {
        Id = p.Id, Name = p.Name, DefaultDriver = DriverKind.LLM, SystemPrompt = p.SystemPrompt, Bio = p.Bio, Bent = p.Bent, Tack = p.Tack,
    };

    private async Task<Persona> AddAsync(string name, Bent bent = Bent.Unset, Bent tack = Bent.Unset)
    {
        var persona = new Persona(Guid.NewGuid(), name, $"You are {name}.", $"{name} runs a bar.") { Bent = bent, Tack = tack };
        await _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(persona);
        return await _fx.GrainFactory.GetGrain<IPersonaGrain>(persona.Id).GetPersona();
    }

    [Fact]
    public async Task WithNothingAuthored_TheBentIsReadOffTheSheet_AndKept()
    {
        var persona = await AddAsync("Daan Visser");
        var who = Cast(persona);
        var lived = "# Daan\n## Who you are\nYou're 41 and run a second-hand bookshop.";
        Assert.Null(Bents.Of(who));

        await Bents.WarmAsync(_fx.GrainFactory, who, lived);
        var read = await Eventually(() => Task.FromResult(Bents.Of(who)), r => r is { Distilled: true });

        Assert.NotNull(read);
        Assert.Equal(Bent.Schizo, read.Bent);
        Assert.Equal(Bent.Empath, read.Tack);
        Assert.False(read.Authored);
        Assert.StartsWith("Daan follows an idea", read.Standpoint);
        Assert.Equal(BentRules.Axes(Bent.Schizo), Bents.Axes(who.Id));

        var call = Assert.Single(_fx.Llm.Calls, c => c.User.Contains("Name: Daan Visser"));
        Assert.Contains("Most people are normie", call.System);
        Assert.Contains(lived, call.User);

        var kept = await _fx.GrainFactory.GetGrain<ILivedSheetGrain>(who.Id).GetBentAsync();
        Assert.Equal(read with { Distilled = true }, kept);
        var shown = await PersonaBent.OfAsync(_fx.GrainFactory, persona);
        Assert.Equal(new PersonaBent(Bent.Schizo, Bent.Empath, read.Standpoint, Authored: false, Read: true,
            Leanings: LeaningRules.From(Bent.Schizo, Bent.Empath)), shown);

        Bents.Forget(who.Id);
        await Bents.WarmAsync(_fx.GrainFactory, who, lived);
        Assert.Equal(Bent.Schizo, Bents.Of(who)!.Bent);
        Assert.Single(_fx.Llm.Calls, c => c.User.Contains("Name: Daan Visser"));
    }

    [Fact]
    public async Task AnAuthoredBent_CountsBeforeAnyCall_AndTheModelOnlyAddsTheirParticulars()
    {
        var persona = await AddAsync("Noor Jansen", Bent.Narcissist, Bent.Narcissist);
        Assert.Equal(Bent.Unset, persona.Tack);
        var who = Cast(persona);
        var first = Bents.Of(who);
        Assert.NotNull(first);
        Assert.Equal(BentRules.Standpoint("Noor Jansen", Bent.Narcissist, Bent.Unset), first.Standpoint);

        await Bents.WarmAsync(_fx.GrainFactory, who, "# Noor\n## Who you are\nYou're 34 and run the bar.");
        var read = await Eventually(() => Task.FromResult(Bents.Of(who)), r => r is { Distilled: true });

        Assert.NotNull(read);
        Assert.Equal(Bent.Narcissist, read.Bent);
        Assert.True(read.Authored);
        Assert.StartsWith("Noor lights up when the bar is full", read.Standpoint);
        var call = Assert.Single(_fx.Llm.Calls, c => c.User.Contains("Name: Noor Jansen"));
        Assert.Contains("This person's bent is given: narcissist.", call.System);
        Assert.True((await PersonaBent.OfAsync(_fx.GrainFactory, persona)).Read);
    }

    [Fact]
    public async Task ChangingTheBent_CountsAtOnce_AndIsReadAgain()
    {
        var persona = await AddAsync("Noor Bakker", Bent.Narcissist);
        var who = Cast(persona);
        var lived = "# Noor\n## Who you are\nYou're 34 and run the bar.";
        await Bents.WarmAsync(_fx.GrainFactory, who, lived);
        await Eventually(() => Task.FromResult(Bents.Of(who)), r => r is { Distilled: true });

        var changed = who with { Bent = Bent.Autist };
        Assert.Equal(Bent.Autist, Bents.Of(changed)!.Bent);
        await Bents.WarmAsync(_fx.GrainFactory, changed, lived);
        Assert.Equal(Bent.Autist, Bents.Of(changed.Id)!.Bent);
        Assert.True(Bents.Of(changed)!.Distilled);
    }

    [Fact]
    public async Task ClearingAuthorshipAndEditingTheSheetInvalidateBothReadPaths()
    {
        var p = await AddAsync("Iris", Bent.Psycho);
        var grain = _fx.GrainFactory.GetGrain<IPersonaGrain>(p.Id);
        Assert.Equal(Bent.Psycho, (await Bents.EnsureKnownAsync(_fx.GrainFactory, p.Id))!.Bent);
        var cleared = p with { Bent = Bent.Unset };
        Assert.Null(Bents.Of(Cast(cleared)));
        await grain.SetPersona(cleared);
        Assert.Null(Bents.Of(p.Id));
        var fresh = await Bents.EnsureKnownAsync(_fx.GrainFactory, p.Id);
        Assert.Equal(Bent.Empath, fresh!.Bent);
        Assert.False(fresh.Authored);
        await grain.SetSystemPrompt("Iris repairs clocks.");
        Assert.Null(Bents.Of(p.Id));
        await Bents.EnsureKnownAsync(_fx.GrainFactory, p.Id);
        Assert.Contains(_fx.Llm.Calls, c => c.User.Contains("repairs clocks"));
        await grain.DeletePersona();
        Assert.Null(Bents.Of(p.Id));
    }

    [Fact]
    public async Task AuthoredLeanings_DecideTheBentAndTack_AndTheModelIsToldHowFar()
    {
        var leanings = new Leanings { Narcissist = 95, Autist = 40, Schizo = 20, Empath = 400 };
        var root = _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty);
        var id = Guid.NewGuid();
        await root.AddPersona(new Persona(id, "Noor Smit", "You are Noor Smit.", "Noor Smit runs a bar.") { Bent = Bent.Normie, Leanings = leanings });
        var grain = _fx.GrainFactory.GetGrain<IPersonaGrain>(id);
        var persona = await grain.GetPersona();
        Assert.Equal(Bent.Empath, persona.Bent);
        Assert.Equal(Bent.Narcissist, persona.Tack);
        Assert.Equal(leanings with { Empath = 100 }, persona.Leanings);

        var read = await Bents.EnsureKnownAsync(_fx.GrainFactory, persona);
        Assert.NotNull(read);
        Assert.True(read.Distilled);
        Assert.Equal(persona.Leanings, read.Leanings);
        Assert.Equal(BentDegree.FullOn, read.Degree);
        var call = Assert.Single(_fx.Llm.Calls, c => c.User.Contains("Name: Noor Smit"));
        Assert.Contains("This person's bent is given: empath, and far more than most people", call.System);
        Assert.Contains("the way of narcissist", call.System);
        Assert.Contains("Fainter in them, as a colour only: autist, schizo.", call.System);
        var shown = await PersonaBent.OfAsync(_fx.GrainFactory, persona);
        Assert.Equal(persona.Leanings, shown.Leanings);
        Assert.Equal(persona.Leanings, (await _fx.GrainFactory.GetGrain<ILivedSheetGrain>(id).GetBentAsync())!.Leanings);

        await grain.SetPersona(persona with { Leanings = persona.Leanings! with { Empath = 30 } });
        Assert.Null(Bents.Of(id));
        var grown = await grain.GetPersona();
        Assert.Equal((Bent.Narcissist, Bent.Autist), (grown.Bent, grown.Tack));
        var again = await Bents.EnsureKnownAsync(_fx.GrainFactory, grown);
        Assert.Equal(Bent.Narcissist, again!.Bent);
        Assert.Equal(2, _fx.Llm.Calls.Count(c => c.User.Contains("Name: Noor Smit")));

        await grain.SetPersona(grown with { Leanings = new Leanings() });
        var cleared = await grain.GetPersona();
        Assert.Null(cleared.Leanings);
        Assert.Equal(Bent.Narcissist, cleared.Bent);
        await grain.SetPersona(cleared with { Bent = Bent.Unset });
        Assert.Equal(Bent.Unset, (await grain.GetPersona()).Bent);
    }

    [Fact]
    public async Task AHuman_HasNoBent()
    {
        var persona = await AddAsync("Tim", Bent.Empath);
        var human = Cast(persona) with { DefaultDriver = DriverKind.User };
        await Bents.WarmAsync(_fx.GrainFactory, human, "A real person.");
        Assert.Null(Bents.Of(human));
        Assert.DoesNotContain(_fx.Llm.Calls, c => c.User.Contains("Name: Tim"));
    }

    public sealed class BentLlm : IWorldLlm
    {
        public sealed record Call(string System, string User);

        public ConcurrentQueue<Call> Calls { get; } = new();

        public Task<string?> CompleteAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null)
            => Task.FromResult<string?>(null);

        public Task<JsonObject?> CompleteJsonAsync(JobComplexity preferred, string system, string user, CancellationToken ct, double? temperature = null,
            IReadOnlyList<string>? fields = null, IReadOnlyList<string>? flags = null, Func<JsonObject, string?>? refuse = null)
        {
            if (!system.Contains("People lean one of six ways")) return Task.FromResult<JsonObject?>(null);
            Calls.Enqueue(new Call(system, user));
            var json = user.Contains("Daan")
                ? """{"bent": "schizo", "tack": "empath", "standpoint": "Daan follows an idea wherever it goes and barely hears who's cross with him. When a friend is in real trouble he works out what to do and does it, and it costs him."}"""
                : """{"bent": "empath", "tack": "none", "standpoint": "Noor lights up when the bar is full and someone asks for her by name. A quiet shift where nobody looks up wears on her."}""";
            return Task.FromResult((JsonObject?)JsonNode.Parse(json));
        }
    }

    public sealed class Fixture : IAsyncLifetime
    {
        public static readonly BentLlm Shared = new();
        public TestCluster Cluster { get; private set; } = null!;
        public IGrainFactory GrainFactory => Cluster.GrainFactory;
        public BentLlm Llm => Shared;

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
