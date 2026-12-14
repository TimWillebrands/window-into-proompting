using PartyTown.Model;
using PartyTown.Services.Memory;
using PartyTown.World.Self;

namespace BackendTest;

public class MemoryProjectionTest
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2026-10-01T12:00:00Z");

    private static RecallCandidate Cand(string key, double salience, int minutesAgo, bool relevant)
        => new(key, new RecalledMemory(Guid.NewGuid(), key, 0.5, 0, null, T0.AddMinutes(-minutesAgo), salience), relevant);

    [Fact]
    public void Dedup_KeepsOnePerEdge_RelevanceWins()
    {
        var rows = RecallRanking.Dedup(new[] { Cand("a", 0.5, 1, false), Cand("a", 0.5, 1, true), Cand("b", 0.4, 2, false) });

        Assert.Equal(new[] { ("a", true), ("b", false) }, rows.Select(r => (r.Key, r.Relevant)));
    }

    [Fact]
    public void Fresh_RecallReachesBackOnlyAFewDays()
    {
        var rows = new[] { Cand("today", 0.5, 60, true), Cand("lastweek", 0.9, 7 * 24 * 60, true), Cand("edge", 0.5, 3 * 24 * 60 - 1, false) };

        Assert.Equal(new[] { "today", "edge" }, RecallRanking.Fresh(rows, T0).Select(r => r.Key));
    }

    [Fact]
    public void QuotaUnion_RelevantCappedAtFive_RecencyFills_MergedBySalience()
    {
        var relevant = Enumerable.Range(0, 7).Select(i => Cand($"r{i}", 0.9 - i * 0.01, 500 + i, true));
        var recent = Enumerable.Range(0, 5).Select(i => Cand($"n{i}", 0.5 - i * 0.01, i, false));

        var picked = RecallRanking.QuotaUnion(relevant.Concat(recent).ToList(), limit: 10);

        Assert.Equal(10, picked.Count);
        Assert.Equal(5, picked.Count(m => m.Arm == RecallArm.Relevant));
        Assert.Equal(picked.OrderByDescending(m => m.Salience).Select(m => m.Snippet), picked.Select(m => m.Snippet));
    }

    [Theory]
    [InlineData(10, 5)]
    [InlineData(5, 3)]
    [InlineData(4, 2)]
    [InlineData(3, 2)]
    [InlineData(1, 1)]
    public void RelevantSlots_AtMostHalf_RoundedUp(int limit, int slots) => Assert.Equal(slots, RecallRanking.RelevantSlots(limit));

    [Theory]
    [InlineData(Bent.Autist, 4, 3)]
    [InlineData(Bent.Schizo, 4, 3)]
    [InlineData(Bent.Normie, 4, 1)]
    [InlineData(Bent.Autist, 10, 6)]
    [InlineData(Bent.Schizo, 10, 6)]
    [InlineData(Bent.Normie, 10, 4)]
    [InlineData(Bent.Autist, 2, 1)]
    [InlineData(Bent.Normie, 2, 1)]
    public void QuotaUnion_TiltsOneSeatWithoutCrowdingOutEitherArm(Bent bent, int limit, int relevantCount)
    {
        var read = new BentRead(bent, Bent.Unset, BentRules.Standpoint("Mara", bent, Bent.Unset), Authored: true);
        var relevant = Enumerable.Range(0, 10).Select(i => Cand($"topic{i}", 0.9 - i * 0.01, 500 + i, true));
        var recent = Enumerable.Range(0, 20).Select(i => Cand($"latest{i}", 0.5 - i * 0.01, i, false));

        var picked = RecallRanking.QuotaUnion(relevant.Concat(recent).ToList(), limit, read);

        Assert.Equal(Enumerable.Range(0, relevantCount).Select(i => $"topic{i}")
            .Concat(Enumerable.Range(0, limit - relevantCount).Select(i => $"latest{i}")), picked.Select(m => m.Snippet));
    }

    [Fact]
    public void QuotaUnion_SmallLimit_KeepsTheLatestMoments()
    {
        var strong = Enumerable.Range(0, 8).Select(i => Cand($"strong{i}", 0.9 - i * 0.01, 600 + i * 60, true));
        var latest = Enumerable.Range(0, 6).Select(i => Cand($"latest{i}", 0.55 - i * 0.05, 2 + i * 10, i % 2 == 0));

        var picked = RecallRanking.QuotaUnion(strong.Concat(latest).ToList(), limit: 4);

        Assert.Equal(new[] { "strong0", "strong1", "latest0", "latest1" }, picked.Select(m => m.Snippet));
    }

    [Fact]
    public void QuotaUnion_RecentArm_RanksOnlyTheLastFewMoments()
    {
        var rows = new[]
        {
            Cand("topic", 0.9, 1, true),
            Cand("yesterday-heavy", 0.95, 20 * 60, false),
            Cand("m1", 0.4, 10, false), Cand("m2", 0.3, 20, false), Cand("m3", 0.2, 30, false),
            Cand("m4", 0.2, 40, false), Cand("m5", 0.2, 50, false), Cand("m6", 0.2, 60, false),
        };

        var picked = RecallRanking.QuotaUnion(rows, limit: 3);

        Assert.DoesNotContain("yesterday-heavy", picked.Select(m => m.Snippet));
        Assert.Equal(new[] { "topic", "m1", "m2" }, picked.Select(m => m.Snippet));
    }

    private static readonly Guid Self = Guid.NewGuid();
    private static readonly Guid Vlad = Guid.NewGuid();

    private static StanceEdgeRow Edge(double valence, string reasoning, int minutesAgo,
        Guid? target = null, string? concept = null, StanceOrigin origin = StanceOrigin.Curator)
        => new(Guid.NewGuid(), valence, reasoning, T0.AddMinutes(-minutesAgo), target, concept, concept, origin, null, null);

    private static IReadOnlyList<StanceEdgeRow> NewestFirst(params StanceEdgeRow[] rows)
        => rows.OrderByDescending(r => r.Ts).ToList();

    [Fact]
    public void Project_LatestWins_PresentOnly_ConceptsByWholeWords()
    {
        var rows = NewestFirst(
            Edge(0.8, "vlad is fine now", 1, Vlad),
            Edge(-0.6, "vlad was rude", 10, Vlad),
            Edge(0.5, "common lisp is elegant", 2, concept: "common lisp"),
            Edge(0.4, "sci-fi is home", 3, concept: "sci-fi"),
            Edge(0.9, "go is boring", 4, concept: "go"));

        var lines = StanceProjection.Project(rows, new HashSet<Guid> { Self, Vlad },
            "Anyone into Common Lisp or sci-fi? I'm going out.", limit: 5);

        Assert.Equal(new[] { "vlad is fine now", "common lisp is elegant", "sci-fi is home" }, lines.Select(l => l.Reasoning));
        Assert.Equal("vlad was rude", lines[0].Contrast);
    }

    [Fact]
    public void Project_ConceptCuedByPlural_NotByLongerWord()
    {
        var rows = NewestFirst(
            Edge(0.5, "your secret", 1, concept: "cytheurgist"),
            Edge(0.5, "lisp is elegant", 2, concept: "lisp"));

        var lines = StanceProjection.Project(rows, new HashSet<Guid> { Self }, "I teach cytheurgists. Stop lisping.", limit: 5);

        Assert.Equal(new[] { "your secret" }, lines.Select(l => l.Reasoning));
    }

    [Fact]
    public void Project_RetractMasks_AbsentParticipantsDrop_AmbivalenceCappedAtTwo()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();
        var rows = NewestFirst(
            Edge(0, "retracted", 1, Vlad, origin: StanceOrigin.Retract),
            Edge(0.9, "vlad is great", 5, Vlad),
            Edge(0.9, "a now", 1, a), Edge(-0.9, "a then", 9, a),
            Edge(0.8, "b now", 1, b), Edge(-0.8, "b then", 9, b),
            Edge(0.7, "c now", 1, c), Edge(-0.7, "c then", 9, c));

        var lines = StanceProjection.Project(rows, new HashSet<Guid> { Vlad, a, b, c }, null, limit: 5);

        Assert.DoesNotContain(lines, l => l.Reasoning.StartsWith("vlad") || l.Reasoning == "retracted");
        Assert.Equal(new[] { "a then", "b then", null }, lines.Select(l => l.Contrast));
        Assert.Empty(StanceProjection.Project(rows, new HashSet<Guid>(), null, limit: 5));
    }

    [Fact]
    public void Union_And_WithCurrent_SpanBothScopes()
    {
        var acquired = NewestFirst(Edge(0.2, "acquired older", 10, Vlad));
        var intrinsic = NewestFirst(Edge(0.6, "intrinsic newer", 1, Vlad));

        var flags = StanceProjection.WithCurrent(StanceProjection.Union(acquired, intrinsic))
            .Select(r => (r.Row.Reasoning, r.IsCurrent));

        Assert.Equal(new[] { ("intrinsic newer", true), ("acquired older", false) }, flags);
    }
}
