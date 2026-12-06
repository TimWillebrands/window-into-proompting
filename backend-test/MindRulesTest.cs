using PartyTown.World;
using PartyTown.World.Mind;

namespace BackendTest;

public class MindRulesTest
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 21, 0, 0, TimeSpan.Zero);

    private static long Ago(double minutes) => Now.AddMinutes(-minutes).ToUnixTimeMilliseconds();

    private static MindSnapshot Spaced(int count, double minutesApart = 1)
        => new() { Entries = Enumerable.Range(0, count).Select(i => MindEntries.Body($"b{i}", Ago((count - i) * minutesApart))).ToList() };

    [Theory]
    [InlineData(MindKinds.Thought, 400)]
    [InlineData(MindKinds.Mull, 700)]
    [InlineData(MindKinds.Said, 300)]
    [InlineData(MindKinds.Deed, 240)]
    [InlineData(MindKinds.World, 300)]
    [InlineData(MindKinds.Recalled, 300)]
    public void Clip_CutsTextToItsKindsLength(string kind, int max)
    {
        var clipped = MindRules.Clip(new MindEntry { Kind = kind, Text = new string('a', 2000) });

        Assert.Equal(max + 1, clipped.Text.Length);
        Assert.EndsWith("…", clipped.Text);
    }

    [Fact]
    public void Clip_CutsIntentAndHeard_AndLeavesShortTextAlone()
    {
        var clipped = MindRules.Clip(new MindEntry { Kind = MindKinds.Thought, Text = " fine ", Intent = new string('i', 500), Heard = new string('h', 500) });

        Assert.Equal("fine", clipped.Text);
        Assert.Equal(MindRules.IntentMax + 1, clipped.Intent!.Length);
        Assert.Equal(MindRules.HeardMax + 1, clipped.Heard!.Length);
    }

    [Fact]
    public void Clip_KeepsParagraphsOfAMull_ButFlattensAThought()
    {
        Assert.Equal("one\ntwo", MindRules.Clip(MindEntries.Mull("one\r\ntwo", 1)).Text);
        Assert.Equal("one two", MindRules.Clip(MindEntries.Thought("one\ntwo", null, null, false, 1)).Text);
    }

    [Fact]
    public void ClipGist_CutsAt900_AndBlankIsNone()
    {
        Assert.Equal(MindRules.GistMax + 1, MindRules.ClipGist(new string('g', 2000))!.Length);
        Assert.Null(MindRules.ClipGist("  "));
    }

    [Fact]
    public void FoldUpTo_UnderFifty_NothingAtRest()
        => Assert.Null(MindRules.FoldUpTo(Spaced(49), atRest: true, Now));

    [Fact]
    public void FoldUpTo_FiftyAtRest_FoldsAllButTheNewestTwenty()
    {
        var mind = Spaced(50);

        var upTo = MindRules.FoldUpTo(mind, atRest: true, Now);

        Assert.Equal(mind.Entries[29].Ts, upTo);
        Assert.Equal(MindRules.Kept, mind.Entries.Count(e => e.Ts > upTo));
    }

    [Fact]
    public void FoldUpTo_FiftyNotAtRest_Waits()
        => Assert.Null(MindRules.FoldUpTo(Spaced(50), atRest: false, Now));

    [Fact]
    public void FoldUpTo_NinetyAtAnyTurn_KeepsTheNewestTwenty()
    {
        var mind = Spaced(90);

        var upTo = MindRules.FoldUpTo(mind, atRest: false, Now);

        Assert.Equal(mind.Entries[69].Ts, upTo);
        Assert.Equal(20, mind.Entries.Count(e => e.Ts > upTo));
    }

    [Fact]
    public void FoldUpTo_FourHourGapAtRest_FoldsExactlyWhatCameBeforeIt()
    {
        var before = Enumerable.Range(0, 5).Select(i => MindEntries.Body($"old{i}", Ago(600 - i))).ToList();
        var after = Enumerable.Range(0, 3).Select(i => MindEntries.Body($"new{i}", Ago(30 - i))).ToList();
        var mind = new MindSnapshot { Entries = before.Concat(after).ToList() };

        Assert.Equal(before[^1].Ts, MindRules.FoldUpTo(mind, atRest: true, Now));
        Assert.Null(MindRules.FoldUpTo(mind, atRest: false, Now));
    }

    [Fact]
    public void FoldUpTo_GapShorterThanFourHours_IsTheSameStretch()
    {
        var mind = new MindSnapshot { Entries = new List<MindEntry> { MindEntries.Body("a", Ago(200)), MindEntries.Body("b", Ago(5)) } };

        Assert.Null(MindRules.FoldUpTo(mind, atRest: true, Now));
    }

    [Fact]
    public void FoldUpTo_LastEntryFourHoursAgoAtRest_FoldsTheWholeOldStretch()
    {
        var mind = new MindSnapshot { Entries = new List<MindEntry> { MindEntries.Body("a", Ago(300)), MindEntries.Body("b", Ago(250)) } };

        Assert.Equal(mind.Entries[1].Ts, MindRules.FoldUpTo(mind, atRest: true, Now));
    }

    [Fact]
    public void FoldUpTo_GapAndCount_FoldsTheMore()
    {
        var old = Enumerable.Range(0, 3).Select(i => MindEntries.Body($"old{i}", Ago(900 - i))).ToList();
        var stretch = Enumerable.Range(0, 60).Select(i => MindEntries.Body($"n{i}", Ago(60 - i))).ToList();
        var mind = new MindSnapshot { Entries = old.Concat(stretch).ToList() };

        var upTo = MindRules.FoldUpTo(mind, atRest: true, Now);

        Assert.Equal(20, mind.Entries.Count(e => e.Ts > upTo));
    }

    [Fact]
    public void Shown_KeepsWhatTheAudienceMaySee_WithinTwelveHours_NewestN()
    {
        var mind = new MindSnapshot
        {
            Entries = new List<MindEntry>
            {
                MindEntries.Body("too old", Ago(13 * 60)),
                new() { Kind = MindKinds.Deed, Text = "dm", Privy = "room", Ts = Ago(30) },
                MindEntries.Body("a", Ago(20)),
                MindEntries.Body("b", Ago(10)),
            },
        };

        Assert.Equal(new[] { "a", "b" }, MindRules.Shown(mind, null, 5, Now).Select(e => e.Text));
        Assert.Equal(new[] { "dm", "a", "b" }, MindRules.Shown(mind, "room", 5, Now).Select(e => e.Text));
        Assert.Equal(new[] { "b" }, MindRules.Shown(mind, "room", 1, Now).Select(e => e.Text));
        Assert.Equal(new[] { "a", "b" }, MindRules.Shown(mind, "other", 5, Now).Select(e => e.Text));
    }

    [Fact]
    public void At_IsLocalTimeToday_AndTheDayOtherwise()
    {
        var today = Now.AddMinutes(-5);
        var yesterday = Now.AddDays(-1);

        Assert.Equal(today.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), MindRules.At(today.ToUnixTimeMilliseconds(), Now));
        Assert.Equal(yesterday.ToLocalTime().ToString("ddd HH:mm", System.Globalization.CultureInfo.InvariantCulture), MindRules.At(yesterday.ToUnixTimeMilliseconds(), Now));
    }

    [Fact]
    public void Entries_DeedTakesTheActivity()
    {
        var activity = new WorldActivity { Action = "walk", Summary = "walks over to Mirjam Hoekstra", Ts = 42 };

        var deed = MindEntries.Deed(activity, "room");

        Assert.Equal((MindKinds.Deed, "walks over to Mirjam Hoekstra", "walk", 42L, activity.Id.ToString("N"), "room"),
            (deed.Kind, deed.Text, deed.Action, deed.Ts, deed.Key, deed.Privy));
    }

    [Fact]
    public void Kinds_OwnSide()
    {
        Assert.True(MindKinds.Own(MindKinds.Said));
        Assert.True(MindKinds.Own(MindKinds.Aside));
        Assert.False(MindKinds.Own(MindKinds.Deed));
        Assert.False(MindKinds.Own(MindKinds.Recalled));
    }


    [Fact]
    public void Visible_ASealedEntryIsSeenByNoCall_NotEvenOneThatIsSealedToo()
    {
        var entry = MindEntries.Thought("only for Carol", "message Carol", MindRules.Sealed, false, 1);
        var room = MindRules.PrivyOf(Guid.NewGuid());

        Assert.False(MindRules.Visible(entry, MindRules.Sealed));
        Assert.False(MindRules.Visible(entry, null));
        Assert.False(MindRules.Visible(entry, room));
        Assert.True(MindRules.Visible(entry with { Privy = room }, room));
        Assert.True(MindRules.Visible(entry with { Privy = null }, MindRules.Sealed));
    }
}
