using PartyTown.World;
using PartyTown.World.Mind;

namespace BackendTest;

public class PersonaMindGrainTest(WorldLifeTest.Fixture fx) : IClassFixture<WorldLifeTest.Fixture>
{
    private IPersonaMindGrain Fresh() => fx.GrainFactory.GetGrain<IPersonaMindGrain>(WorldKeys.Life(Guid.NewGuid(), Guid.NewGuid()));

    [Fact]
    public async Task Note_RoundTrips_InTimeOrder_Clipped()
    {
        var mind = Fresh();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Mull("second", 20), MindEntries.Thought(new string('t', 1000), "go", null, false, 10) });
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body("between", 15) });

        var got = await mind.GetAsync();

        Assert.Equal(new[] { MindKinds.Thought, MindKinds.Body, MindKinds.Mull }, got.Entries.Select(e => e.Kind));
        Assert.Equal(MindRules.ThoughtMax + 1, got.Entries[0].Text.Length);
        Assert.Equal("go", got.Entries[0].Intent);
    }

    [Fact]
    public async Task Note_SkipsAKeyAlreadySeen()
    {
        var mind = Fresh();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.World("it rains", 1, "h1") });
        await mind.NoteAsync(new List<MindEntry> { MindEntries.World("it rains", 1, "h1"), MindEntries.World("it pours", 2, "h2") });

        Assert.Equal(new[] { "it rains", "it pours" }, (await mind.GetAsync()).Entries.Select(e => e.Text));
    }

    [Fact]
    public async Task Note_BodyGoneQuiet_SaysItAgainWhenItComesBack()
    {
        var mind = Fresh();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body("You're hungry.", 1) });
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body(string.Empty, 2) });
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body("You're hungry.", 3) });

        Assert.Equal(new long[] { 1, 3 }, (await mind.GetAsync()).Entries.Select(e => e.Ts));
    }

    [Fact]
    public async Task Note_BodyOnlyWhenItChanges()
    {
        var mind = Fresh();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body("You're hungry.", 1) });
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body("You're hungry.", 2) });
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body("You're full.", 3) });
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Body("You're hungry.", 4) });

        Assert.Equal(new[] { 1L, 3L, 4L }, (await mind.GetAsync()).Entries.Select(e => e.Ts));
    }

    [Fact]
    public async Task Note_KeepsAtMost120_DroppingTheOldest()
    {
        var mind = Fresh();
        await mind.NoteAsync(Enumerable.Range(0, 130).Select(i => MindEntries.Mull($"m{i}", i)).ToList());

        var got = await mind.GetAsync();

        Assert.Equal(MindRules.MaxEntries, got.Entries.Count);
        Assert.Equal("m10", got.Entries[0].Text);
        Assert.Equal("m129", got.Entries[^1].Text);
    }

    [Fact]
    public async Task Fold_RemovesUpToTheMark_AndSetsTheGist()
    {
        var mind = Fresh();
        await mind.NoteAsync(Enumerable.Range(1, 5).Select(i => MindEntries.Mull($"m{i}", i)).ToList());

        await mind.FoldAsync(3, "  It was a long morning.  ");
        var folded = await mind.GetAsync();
        await mind.FoldAsync(4, null);
        var dropped = await mind.GetAsync();

        Assert.Equal(new[] { "m4", "m5" }, folded.Entries.Select(e => e.Text));
        Assert.Equal("It was a long morning.", folded.Gist);
        Assert.True(folded.GistAt > 0);
        Assert.Equal(new[] { "m5" }, dropped.Entries.Select(e => e.Text));
        Assert.Equal("It was a long morning.", dropped.Gist);
        Assert.Equal(folded.GistAt, dropped.GistAt);
    }

    [Fact]
    public async Task Mulled_CountsFruitlessMulls_AndKeepsWhatWasOffered()
    {
        var mind = Fresh();
        await mind.MulledAsync(100, true, new List<string> { "a", "b" });
        await mind.MulledAsync(200, true, new List<string> { "b" });
        var twice = await mind.GetAsync();
        await mind.MulledAsync(300, false, Enumerable.Range(0, 45).Select(i => $"k{i}").ToList());
        var after = await mind.GetAsync();

        Assert.Equal((200L, 2), (twice.MulledAt, twice.MullFruitless));
        Assert.Equal(new[] { ("a", 100L), ("b", 200L) }, twice.Offered.Select(o => (o.Key, o.At)));
        Assert.Equal((300L, 0), (after.MulledAt, after.MullFruitless));
        Assert.Equal(MindRules.OfferedKept, after.Offered.Count);
        Assert.Equal("k44", after.Offered[^1].Key);
    }

    [Fact]
    public async Task Clear_EmptiesTheMind()
    {
        var mind = Fresh();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.World("x", 1, "k") });
        await mind.FoldAsync(0, "gist");

        await mind.ClearAsync();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.World("x", 1, "k") });

        var got = await mind.GetAsync();
        Assert.Null(got.Gist);
        Assert.Single(got.Entries);
    }
}
