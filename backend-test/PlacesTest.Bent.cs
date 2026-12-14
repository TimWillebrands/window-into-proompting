using Microsoft.Extensions.Logging.Abstractions;
using PartyTown.Grains;
using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.Services.SystemOne;
using PartyTown.World;
using PartyTown.World.Mind;
using PartyTown.World.Self;

namespace BackendTest;

public partial class PlacesTest
{
    private sealed class StayingJudge(Guid stays, string pick) : ISystemOneJudge
    {
        public List<string> States { get; } = new();
        public List<IReadOnlyDictionary<string, SystemOneQuestion>> Asked { get; } = new();
        public string Tone { get; set; } = "neither";

        public Task<SystemOneAnswers> AskAsync(string state, IReadOnlyDictionary<string, SystemOneQuestion> questions, CancellationToken ct)
        {
            States.Add(state);
            Asked.Add(questions);
            var answers = new SystemOneAnswers();
            foreach (var (key, question) in questions)
            {
                if (question is not ChoiceQuestion choice) continue;
                if (key == Appraisal.ToneKey(stays))
                {
                    answers.Choices[key] = new Dictionary<string, double> { [Tone] = 1 };
                    continue;
                }
                answers.Choices[key] = key.StartsWith("stay-", StringComparison.Ordinal)
                    ? choice.Options.Keys.ToDictionary(o => o, o => o == (key == Residue.Key(stays) ? pick : Residue.Nothing) ? 1.0 : 0.0)
                    : new Dictionary<string, double> { ["better"] = 1, ["same"] = 0, ["worse"] = 0 };
            }
            return Task.FromResult(answers);
        }
    }

    private static Moment BentTalk(Guid partyId, Guid threadId, Guid denise, Guid pieter, long at, params string[] said) => new(partyId, MomentSources.Messenger, threadId,
        said.Select((text, i) => new MomentLine(i % 2 == 0 ? pieter : denise, text, at + i)).ToList(), 0,
        new List<ParticipantView> { new(denise, "Denise", DriverKind.LLM), new(pieter, "Pieter", DriverKind.LLM) });

    private async Task<MindSnapshot> BentMindOf(Guid partyId, Guid who)
        => await _fx.GrainFactory.GetGrain<IPersonaMindGrain>(WorldKeys.Life(partyId, who)).GetAsync();

    [Fact]
    public async Task AppraisalReadsWhereTheyStand_AndWhatStaysEntersTheirMind_Once()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var library = _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty);
        await library.AddPersona(new Persona(denise, "Denise", "You are Denise.", "A hacker.") { Bent = Bent.Narcissist, Tack = Bent.Normie });
        var cast = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetCastAsync();
        Assert.Equal(Bent.Narcissist, cast.Single(c => c.Id == denise).Bent);
        Assert.Equal(Bent.Normie, cast.Single(c => c.Id == denise).Tack);
        Assert.Equal(Bent.Unset, cast.Single(c => c.Id == pieter).Bent);

        var dm = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetOrCreateDirectChatAsync(denise, pieter);
        var judge = new StayingJudge(denise, "1");
        var minds = new Minds(_fx.GrainFactory, BackendTest.Infrastructure.Unanswered.Instance, NullLogger<Minds>.Instance);
        var appraisal = new MomentAppraisal(judge, _fx.GrainFactory, NullLogger<MomentAppraisal>.Instance, null, minds);

        await appraisal.AppraiseAsync(BentTalk(partyId, dm.Id, denise, pieter, 1, "that talk you gave was the best of the night", "ha, thanks"), new HashSet<Guid> { denise, pieter });

        var state = Assert.Single(judge.States);
        Assert.StartsWith("What gets to Denise: Denise needs to be noticed", state);
        Assert.Contains(BentRules.Learned(Bent.Normie), state);
        Assert.DoesNotContain("What gets to Pieter", state);
        Assert.EndsWith("Pieter: that talk you gave was the best of the night\nDenise: ha, thanks", state);
        Assert.DoesNotContain("arcissis", state);

        var asked = Assert.IsType<ChoiceQuestion>(judge.Asked[0][Residue.Key(denise)]);
        Assert.Equal("Pieter: that talk you gave was the best of the night", asked.Options["1"]);
        Assert.Contains(Residue.Key(pieter), judge.Asked[0].Keys);

        var stayed = Assert.Single((await BentMindOf(partyId, denise)).Entries, e => e.Kind == MindKinds.Stayed);
        Assert.Equal("Still with you from your chat with " + dm.Name + ": Pieter saying \"that talk you gave was the best of the night\"", stayed.Text);
        Assert.Null(stayed.Privy);
        Assert.DoesNotContain((await BentMindOf(partyId, pieter)).Entries, e => e.Kind == MindKinds.Stayed);
        Assert.Contains(Mulling.Offers(null, await BentMindOf(partyId, denise), DateTimeOffset.UtcNow), o => o.Key.StartsWith("stayed:"));

        await appraisal.AppraiseAsync(BentTalk(partyId, dm.Id, denise, pieter, 10, "you should do the next one too", "maybe"), new HashSet<Guid> { denise, pieter });

        Assert.DoesNotContain(Residue.Key(denise), judge.Asked[1].Keys);
        Assert.Contains(Residue.Key(pieter), judge.Asked[1].Keys);
        Assert.Single((await BentMindOf(partyId, denise)).Entries, e => e.Kind == MindKinds.Stayed);
    }

    [Fact]
    public async Task AnotherPersonsDistressCostsEnergy_EvenWhenOnlyTheListenerRemembersAndFeelsBetter()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        await _fx.GrainFactory.GetGrain<IPersonaRootGrain>(Guid.Empty)
            .AddPersona(new Persona(denise, "Denise", "You are Denise.", "A hacker.") { Bent = Bent.Empath, Tack = Bent.Psycho });
        var dm = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetOrCreateDirectChatAsync(denise, pieter);
        var judge = new StayingJudge(denise, "1") { Tone = "distress" };
        var appraisal = new MomentAppraisal(judge, _fx.GrainFactory, NullLogger<MomentAppraisal>.Instance);
        var self = _fx.GrainFactory.GetGrain<IPersonaSelfGrain>(WorldKeys.Life(partyId, denise));
        var listener = new HashSet<Guid> { denise };

        await appraisal.AppraiseAsync(BentTalk(partyId, dm.Id, denise, pieter, 1, "I just lost my job", "I'm here"), listener);
        var after = await self.GetStateAsync();
        Assert.True(after.Battery < 1);
        Assert.True(after.Valence > 0);

        judge.Tone = "warmth";
        await appraisal.AppraiseAsync(BentTalk(partyId, dm.Id, denise, pieter, 10, "I'm glad you're here", "me too"), listener);
        Assert.True((await self.GetStateAsync()).Battery > after.Battery);
    }

    [Fact]
    public async Task WithoutAMind_NothingIsAskedToStay_AndWithoutABent_TheTalkIsReadAsBefore()
    {
        var (partyId, denise, pieter) = await _fx.CreateWorldAsync();
        var dm = await _fx.GrainFactory.GetGrain<IPartyGrain>(partyId).GetOrCreateDirectChatAsync(denise, pieter);
        var judge = new StayingJudge(denise, "1");
        var appraisal = new MomentAppraisal(judge, _fx.GrainFactory, NullLogger<MomentAppraisal>.Instance);

        await appraisal.AppraiseAsync(BentTalk(partyId, dm.Id, denise, pieter, 1, "hey, how was your day?", "fine, yours?"), new HashSet<Guid> { denise });

        Assert.Equal("Pieter: hey, how was your day?\nDenise: fine, yours?", Assert.Single(judge.States));
        Assert.DoesNotContain(judge.Asked[0].Keys, k => k.StartsWith("stay-", StringComparison.Ordinal));
        Assert.DoesNotContain((await BentMindOf(partyId, denise)).Entries, e => e.Kind == MindKinds.Stayed);
    }
}
