using PartyTown.Model;
using PartyTown.World.Self;

namespace BackendTest;

public class BentBuildsTest
{
    private static CastBentSummary Cast(params Bent[] bents) => BentBuilds.Summarize(bents.Select((b, i) =>
        (Guid.NewGuid(), $"Neighbour {i}", (BentRead?)new BentRead(b, Bent.Unset, "", true))));

    [Fact]
    public void MissingReadsDoNotFillTheMiddleOrCountAsOrdinary()
    {
        var id = Guid.NewGuid();
        var summary = BentBuilds.Summarize(new (Guid, string, BentRead?)[]
        {
            (id, "Rik", null),
            (Guid.NewGuid(), "Roos", new(Bent.Normie, Bent.Unset, "", false)),
        });
        Assert.Equal(Bent.Unset, summary.Members.Single(m => m.PersonaId == id).Bent);
        Assert.Equal(new AxisCoverage(0, 1, 0), summary.Regard);
        Assert.Equal(summary.Regard, summary.Feeling);
        Assert.Equal(summary.Regard, summary.Focus);
        Assert.Equal(1, summary.Roles.Single(r => r.Bent == Bent.Normie).Count);
        Assert.DoesNotContain(summary.Roles, r => r.Overrepresented);
        Assert.Empty(summary.Dynamics);
    }

    [Fact]
    public void PractisedPrecisionShowsOnTheRailButDoesNotSupplyAnotherSpecialist()
    {
        var summary = BentBuilds.Summarize(new (Guid, string, BentRead?)[]
        {
            (Guid.NewGuid(), "Pim", new(Bent.Schizo, Bent.Autist, "", true)),
            (Guid.NewGuid(), "Mia", new(Bent.Empath, Bent.Psycho, "", false)),
        });
        var pim = summary.Members.Single(m => m.Name == "Pim");
        Assert.True(pim.Authored);
        Assert.Equal(Bent.Autist, pim.Tack);
        Assert.True(pim.Focus > 0);
        Assert.False(summary.Members.Single(m => m.Name == "Mia").Authored);
        Assert.Equal(new AxisCoverage(0, 0, 2), summary.Regard);
        Assert.Equal(new AxisCoverage(1, 0, 1), summary.Feeling);
        Assert.Equal(new AxisCoverage(0, 1, 1), summary.Focus);
        Assert.Equal(0, summary.Roles.Single(r => r.Bent == Bent.Autist).Count);
        Assert.Empty(summary.Dynamics);
    }

    [Fact]
    public void FrictionShowsOncePerPatternEvenWhenSeveralPeopleCompete()
    {
        var rivalry = Cast(Bent.Narcissist, Bent.Narcissist, Bent.Narcissist);
        var care = Cast(Bent.Psycho, Bent.Empath);
        var together = Cast(Bent.Empath, Bent.Narcissist, Bent.Narcissist, Bent.Psycho);
        Assert.Equal(Bent.Narcissist, Assert.Single(together.Roles, r => r.Overrepresented).Bent);
        Assert.Contains(Assert.Single(rivalry.Dynamics), together.Dynamics);
        Assert.Contains(Assert.Single(care.Dynamics), together.Dynamics);
        Assert.Equal(2, together.Dynamics.Count);
    }

    [Fact]
    public void TheRegularMakesAPlanEasierToShareAndBalancedPairsAreNotOverrepresented()
    {
        var pair = Cast(Bent.Schizo, Bent.Autist);
        var trio = Cast(Bent.Autist, Bent.Normie, Bent.Schizo);
        Assert.NotEqual(Assert.Single(pair.Dynamics), Assert.Single(trio.Dynamics));
        Assert.DoesNotContain(Cast(BentRules.All.Concat(BentRules.All).ToArray()).Roles, r => r.Overrepresented);
    }

    [Fact]
    public void ReversingThePairChangesTheAdviceEvenAtTheSameStability()
    {
        var deciding = BentBuilds.Of(Bent.Empath, Bent.Psycho);
        var checking = BentBuilds.Of(Bent.Psycho, Bent.Empath);
        Assert.Equal(deciding.Grade, checking.Grade);
        Assert.NotEqual(deciding.Note, checking.Note);
        Assert.NotEqual(deciding.Note, BentBuilds.Role(Bent.Empath));
        Assert.NotEqual(checking.Note, BentBuilds.Role(Bent.Psycho));
    }
}
