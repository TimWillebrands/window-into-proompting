using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PartyTown.Grains;
using PartyTown.Grains.Generation;
using PartyTown.Model;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Desires;
using PartyTown.World.Self;

namespace BackendTest;

public class MimesisTest : IClassFixture<WorldLifeTest.Fixture>
{
    private readonly WorldLifeTest.Fixture _fx;

    public MimesisTest(WorldLifeTest.Fixture fx) => _fx = fx;

    [Fact]
    public void Rules_CapWhoAndHowOften()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.False(MimesisRules.Knows(9.5));
        Assert.True(MimesisRules.Knows(10));
        Assert.True(MimesisRules.MayCatch(null, now));
        Assert.False(MimesisRules.MayCatch(now.AddDays(-1).ToUnixTimeMilliseconds(), now));
        Assert.True(MimesisRules.MayCatch(now.AddDays(-4).ToUnixTimeMilliseconds(), now));
        Assert.True(MimesisRules.Names("probably Hana tbh", "Hana Sato"));
        Assert.False(MimesisRules.Names("nobody", "Hana"));
    }

    [Fact]
    public void TheSamePull_CatchesSomeReadily_AndOthersOnlyWhenStrong()
    {
        var usual = MimesisRules.Threshold(Bent.Unset);
        Assert.True(MimesisRules.Threshold(Bent.Narcissist) < usual);
        Assert.True(MimesisRules.Threshold(Bent.Normie) < usual);
        Assert.True(MimesisRules.Threshold(Bent.Schizo) > usual);
        Assert.True(MimesisRules.Threshold(Bent.Autist) > usual);
        Assert.True(MimesisRules.Threshold(Bent.Psycho, DesireKind.Having) < MimesisRules.Threshold(Bent.Psycho, DesireKind.Being));
    }

    [Theory]
    [InlineData(Bent.Narcissist, Bent.Empath)]
    [InlineData(Bent.Psycho, Bent.Schizo)]
    public void Rivalry_CoolsTheCompetitiveSideMore(Bent competitive, Bent lessCompetitive)
    {
        var usual = Ties.ShiftWarmth(0, MimesisRules.Friction(Bent.Unset));
        var colder = Ties.ShiftWarmth(0, MimesisRules.Friction(competitive));
        var milder = Ties.ShiftWarmth(0, MimesisRules.Friction(lessCompetitive));
        Assert.True(colder < usual && usual < milder && milder < 0);
    }

    private Mimesis With(string kind, string want, string about)
    {
        var llm = new Mock<IWorldLlm>();
        llm.Setup(l => l.For(It.IsAny<Guid>())).Returns(() => llm.Object);
        llm.Setup(l => l.CompleteJsonAsync(It.IsAny<JobComplexity>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>(), It.IsAny<double?>(), It.IsAny<IReadOnlyList<string>?>(), It.IsAny<IReadOnlyList<string>?>(), It.IsAny<Func<System.Text.Json.Nodes.JsonObject, string?>?>()))
            .ReturnsAsync(new JsonObject { ["kind"] = kind, ["want"] = want, ["about"] = about });
        return new Mimesis(_fx.GrainFactory, llm.Object, NullLogger<Mimesis>.Instance);
    }

    private async Task<(Guid Party, ParticipantView Denise, ParticipantView Pieter, ParticipantView Hana)> WorldAsync()
    {
        var (partyId, denise) = await _fx.CreateWorldAsync(withRoom: true);
        var hana = Guid.NewGuid();
        await _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty).AddPersona(new Persona(hana, "Hana", "You are Hana.", "A baker."));
        await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).AddParticipantsAsync(new List<PartyParticipant> { new() { Id = hana, Name = "Hana", Driver = DriverKind.LLM } });
        var cast = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetCastAsync();
        ParticipantView V(string name) => cast.Single(c => c.Name == name) is var c ? new ParticipantView(c.Id, c.Name, DriverKind.LLM) : default;
        return (partyId, V("Denise"), V("Pieter"), V("Hana"));
    }

    private async Task KnowAsync(Guid partyId, Guid who, Guid other)
    {
        for (var i = 0; i < 12; i++) await _fx.GrainFactory.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(partyId, who)).NoteExchangeAsync(new List<Guid> { other }, direct: true);
    }

    private static SystemOneAnswers Yes(ParticipantView who, ParticipantView from)
    {
        var answers = new SystemOneAnswers();
        answers.Nouls[Mimesis.Key(who, from)] = 0.9;
        return answers;
    }

    [Fact]
    public async Task OnlyPeopleYouKnow_AreImitated_AndOnlyOnceInAWhile()
    {
        var (party, denise, pieter, hana) = await WorldAsync();
        var mimesis = With("being", "learn to make proper croissants", "nobody");
        Assert.Empty(await mimesis.EligibleAsync(party, new[] { (denise, pieter) }, DateTimeOffset.UtcNow));

        await KnowAsync(party, denise.Id, pieter.Id);
        var eligible = await mimesis.EligibleAsync(party, new[] { (denise, pieter) }, DateTimeOffset.UtcNow);
        Assert.Single(eligible);
        await mimesis.CatchAsync(party, "transcript", eligible, Yes(denise, pieter), new[] { denise, pieter, hana });

        var caught = (await _fx.GrainFactory.GetGrain<IDesiresGrain>(WorldKeys.Life(party, denise.Id)).GetAsync()).Acquired.Single();
        Assert.Equal(DesireSource.Mimesis, caught.Source);
        Assert.Equal(pieter.Id, caught.FromId);
        Assert.Equal("learn to make proper croissants", caught.Text);
        Assert.Empty(await mimesis.EligibleAsync(party, new[] { (denise, pieter) }, DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task PassingUpAChangeOfLife_LeavesRoomToCatchAPracticalWant()
    {
        var (party, denise, pieter, hana) = await WorldAsync();
        await _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty)
            .AddPersona(new Persona(denise.Id, denise.Name, "You are Denise.", "A hacker.") { Bent = Bent.Psycho, Tack = Bent.Empath });
        await KnowAsync(party, denise.Id, pieter.Id);
        var present = new[] { denise, pieter, hana };
        var answers = new SystemOneAnswers();
        answers.Nouls[Mimesis.Key(denise, pieter)] = 0.75;
        var being = With("being", "learn to ride a tandem", "nobody");
        var eligible = await being.EligibleAsync(party, new[] { (denise, pieter) }, DateTimeOffset.UtcNow);
        await being.CatchAsync(party, "transcript", eligible, answers, present);

        var having = With("having", "a faster bike", "nobody");
        var stillEligible = await having.EligibleAsync(party, new[] { (denise, pieter) }, DateTimeOffset.UtcNow);
        await having.CatchAsync(party, "transcript", stillEligible, answers, present);
        var desires = await _fx.GrainFactory.GetGrain<IDesiresGrain>(WorldKeys.Life(party, denise.Id)).GetAsync();
        Assert.Equal("a faster bike", Assert.Single(desires.Acquired).Text);
    }

    [Fact]
    public async Task WantingTheSamePersonsAttention_StartsOneRivalry()
    {
        var (party, denise, pieter, hana) = await WorldAsync();
        await KnowAsync(party, denise.Id, pieter.Id);
        await _fx.GrainFactory.GetGrain<IDesiresGrain>(WorldKeys.Life(party, pieter.Id))
            .AddAsync(new Desire { Kind = DesireKind.Having, Text = "Hana's attention", TargetId = hana.Id, Since = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        var mimesis = With("having", "more of Hana's time", "Hana");
        var eligible = await mimesis.EligibleAsync(party, new[] { (denise, pieter) }, DateTimeOffset.UtcNow);
        await mimesis.CatchAsync(party, "transcript", eligible, Yes(denise, pieter), new[] { denise, pieter, hana });

        Assert.Equal(new[] { denise.Id, pieter.Id }, await _fx.GrainFactory.GetGrain<IMimesisGrain>(party).GetRivalsAsync());
        Assert.True((await _fx.GrainFactory.GetGrain<IPersonaTiesGrain>(WorldKeys.Life(party, pieter.Id)).GetTieAsync(denise.Id)).Warmth < 0);
        Assert.False(await _fx.GrainFactory.GetGrain<IMimesisGrain>(party).TryRivalryAsync(hana.Id, pieter.Id));
    }
}
