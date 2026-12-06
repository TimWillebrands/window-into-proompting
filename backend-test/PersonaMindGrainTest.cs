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

        await mind.FoldAsync(3, "  It was a long morning.  ", 0);
        var folded = await mind.GetAsync();
        await mind.FoldAsync(4, null, 0);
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
        await mind.FoldAsync(0, "gist", 0);

        await mind.ClearAsync();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.World("x", 1, "k") });

        var got = await mind.GetAsync();
        Assert.Null(got.Gist);
        Assert.Single(got.Entries);
    }


    [Fact]
    public async Task Seed_HappensOnce_AndNeverAfterAClear()
    {
        var mind = Fresh();

        Assert.True(await mind.SeedAsync(new List<MindEntry> { MindEntries.Mull("first", 1) }));
        Assert.False(await mind.SeedAsync(new List<MindEntry> { MindEntries.Mull("again", 2) }));
        var seeded = await mind.GetAsync();
        await mind.ClearAsync();
        Assert.False(await mind.SeedAsync(new List<MindEntry> { MindEntries.Mull("after the clear", 3) }));
        var cleared = await mind.GetAsync();

        Assert.Equal(new[] { "first" }, seeded.Entries.Select(e => e.Text));
        Assert.True(seeded.Seeded);
        Assert.Empty(cleared.Entries);
        Assert.True(cleared.Seeded);
    }

    [Fact]
    public async Task Fold_ReadBeforeAClear_ChangesNothingAfterIt()
    {
        var mind = Fresh();
        await mind.NoteAsync(Enumerable.Range(1, 5).Select(i => MindEntries.Mull($"m{i}", i)).ToList());
        var before = await mind.GetAsync();
        await mind.ClearAsync();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Mull("new", 2) });

        await mind.FoldAsync(3, "what the removed player said", before.Epoch);

        var after = await mind.GetAsync();
        Assert.Null(after.Gist);
        Assert.Equal(new[] { "new" }, after.Entries.Select(e => e.Text));
        Assert.NotEqual(before.Epoch, after.Epoch);
    }

    [Fact]
    public async Task Note_AKeyedEntryStillThere_IsNotNotedTwice_EvenWhenManyKeysCameSince()
    {
        var mind = Fresh();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Lived("your boiler broke", 5, "lived:5") });
        await mind.NoteAsync(Enumerable.Range(0, MindRules.SeenKept + 10).Select(i => MindEntries.World($"w{i}", 10 + i, $"k{i}")).ToList());

        await mind.NoteAsync(new List<MindEntry> { MindEntries.Lived("your boiler broke", 5, "lived:5") });

        Assert.Single((await mind.GetAsync()).Entries, e => e.Text == "your boiler broke");
    }

    [Fact]
    public async Task Note_AKeyedEntryFromBeforeTheFold_DoesNotComeBack()
    {
        var mind = Fresh();
        await mind.NoteAsync(new List<MindEntry> { MindEntries.Lived("your boiler broke", 5, "lived:5") });
        await mind.NoteAsync(Enumerable.Range(0, MindRules.SeenKept + 10).Select(i => MindEntries.World($"w{i}", 10 + i, $"k{i}")).ToList());
        await mind.FoldAsync(40, "the boiler broke", 0);

        await mind.NoteAsync(new List<MindEntry> { MindEntries.Lived("your boiler broke", 5, "lived:5"), MindEntries.Mull("still cold", 6) });

        var got = await mind.GetAsync();
        Assert.DoesNotContain(got.Entries, e => e.Text == "your boiler broke");
        Assert.Contains(got.Entries, e => e.Text == "still cold");
    }
}
