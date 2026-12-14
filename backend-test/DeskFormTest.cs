using PartyTown.World.Desk;

namespace BackendTest;

public class DeskFormTest
{
    [Fact]
    public void Ensure_CreatesTheFormOnceAndKeepsItsStatuses()
    {
        var state = new DeskState();
        var first = DeskRules.Ensure(state, "denise's kamidana water", new List<string> { "not-done", "done" }, 100);
        var again = DeskRules.Ensure(state, "  denise's kamidana water ", new List<string> { "open" }, 200);
        Assert.Single(state.Forms);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(new List<string> { "not-done", "done" }, first.Statuses);
        Assert.Equal(100, first.At);
    }

    [Fact]
    public void Ensure_RefusesAnEmptyForm()
    {
        Assert.Throws<ArgumentException>(() => DeskRules.Ensure(new DeskState(), "  ", new List<string>(), 1));
        Assert.Throws<ArgumentException>(() => DeskRules.Ensure(new DeskState(), "mixer", new List<string> { " " }, 1));
        Assert.Empty(new DeskState().Forms);
    }

    [Fact]
    public void Add_PutsTheEntryOnInTheFormsFirstStatusAndStampsItAdded()
    {
        var form = DeskRules.Ensure(new DeskState(), "mixer cable checklist", new List<string> { "done", "blocked" }, 1);
        var item = DeskRules.Add(form, "unplug the main cable", null, null, 10);
        Assert.Equal("done", item.Status);
        var change = Assert.Single(item.History);
        Assert.Equal(DeskRules.Added, change.What);
        Assert.Equal(10, change.At);
        Assert.Equal("done", change.To);
        Assert.Null(change.From);
    }

    [Fact]
    public void Add_TakesTheStatusItWasGiven()
    {
        var form = DeskRules.Ensure(new DeskState(), "kamidana", new List<string> { "not-done", "done" }, 1);
        Assert.Equal("done", DeskRules.Add(form, "change the water and salt", "done", 13_45, 5).Status);
        Assert.Throws<ArgumentException>(() => DeskRules.Add(form, "bow", "maybe", 13_45, 5));
    }

    [Fact]
    public void Set_KeepsWhatItWasAndStampsTheNewStateOnTop()
    {
        var form = DeskRules.Ensure(new DeskState(), "mixer cable checklist", new List<string> { "done", "blocked" }, 1);
        var item = DeskRules.Add(form, "unplug the main cable", "done", null, 10);

        DeskRules.Set(form, item.Id, "blocked", 20);
        DeskRules.Set(form, item.Id, "done", 30);

        Assert.Equal("done", item.Status);
        Assert.Equal(3, item.History.Count);
        Assert.Equal((10, DeskRules.Added, null, "done"), (item.History[0].At, item.History[0].What, item.History[0].From, item.History[0].To));
        Assert.Equal((20, DeskRules.StatusChanged, "done", "blocked"), (item.History[1].At, item.History[1].What, item.History[1].From, item.History[1].To));
        Assert.Equal((30, DeskRules.StatusChanged, "blocked", "done"), (item.History[2].At, item.History[2].What, item.History[2].From, item.History[2].To));
    }

    [Fact]
    public void Set_ToWhatItAlreadyIs_StampsNothingNew()
    {
        var form = DeskRules.Ensure(new DeskState(), "mixer", new List<string> { "done", "blocked" }, 1);
        var item = DeskRules.Add(form, "unplug the main cable", "done", null, 10);
        DeskRules.Set(form, item.Id, "done", 99);
        Assert.Single(item.History);
    }

    [Fact]
    public void SetText_KeepsTheOldWordingInHistory()
    {
        var form = DeskRules.Ensure(new DeskState(), "mixer", new List<string> { "done" }, 1);
        var item = DeskRules.Add(form, "unplug the cable", null, null, 10);
        DeskRules.SetText(form, item.Id, "unplug the main cable", 20);
        Assert.Equal("unplug the main cable", item.Text);
        Assert.Equal(2, item.History.Count);
        Assert.Equal(DeskRules.TextChanged, item.History[1].What);
        Assert.Equal("unplug the cable", item.History[1].From);
        Assert.Equal(20, item.History[1].At);
    }

    [Fact]
    public void FindByName_MatchesWhatIsStoredWithoutCaseFuss()
    {
        var state = new DeskState();
        var form = DeskRules.Ensure(state, "Denise's Kamidana Water", new List<string> { "not-done" }, 1);
        Assert.Equal(form.Id, DeskRules.FindByName(state, "denise's kamidana water")?.Id);
        Assert.Null(DeskRules.FindByName(state, "mixer cable checklist"));
    }

    [Fact]
    public void Status_TakesTheFormsOwnSpelling_AndNamesWhatItHolds()
    {
        var form = DeskRules.Ensure(new DeskState(), "kamidana", new List<string> { "not-done", "done" }, 1);
        var item = DeskRules.Add(form, "water", " Done ", null, 2, "Denise");
        Assert.Equal("done", item.Status);
        var refused = Assert.Throws<ArgumentException>(() => DeskRules.Set(form, item.Id, "maybe", 3));
        Assert.Equal("\"kamidana\" holds not-done / done; it has no maybe.", refused.Message);
    }

    [Fact]
    public void EveryChange_KeepsWhoMadeIt()
    {
        var state = new DeskState();
        var form = DeskRules.Ensure(state, "kamidana", new List<string> { "not-done", "done" }, 1, " Denise ");
        var item = DeskRules.Add(form, "water", null, null, 2, "Denise");
        DeskRules.Set(form, item.Id, "done", 3, "Justin Ruysch");
        DeskRules.SetText(form, item.Id, "water and salt", 4);
        Assert.Equal("Denise", form.By);
        Assert.Equal(new string?[] { "Denise", "Justin Ruysch", null }, item.History.Select(c => c.By));
        Assert.Equal(4, DeskRules.Touched(form));
        Assert.Equal((form.Id, item.Id), DeskRules.FindItem(state, item.Id) is var (f, i) ? (f.Id, i.Id) : default);
    }

    [Fact]
    public void DueAt_ReadsAClockTimeAsToday_PassedOrNot()
    {
        var now = new DateTimeOffset(2026, 12, 14, 14, 0, 0, TimeSpan.Zero);
        var local = now.ToLocalTime();
        var expected = new DateTimeOffset(local.Date.AddHours(13).AddMinutes(45), local.Offset).ToUnixTimeMilliseconds();
        Assert.Equal(expected, DeskRules.DueAt("13:45", now));
        Assert.Equal(expected, DeskRules.DueAt("13.45", now));
        Assert.Null(DeskRules.DueAt("", now));
        Assert.Null(DeskRules.DueAt("after lunch", now));
    }

    [Fact]
    public void TheDesk_HasRoomForSoMuch()
    {
        var state = new DeskState();
        for (var i = 0; i < DeskRules.MaxForms; i++) DeskRules.Ensure(state, $"form {i}", new List<string> { "open" }, 1);
        Assert.Throws<ArgumentException>(() => DeskRules.Ensure(state, "one more", new List<string> { "open" }, 1));
        Assert.Equal(state.Forms[0].Id, DeskRules.Ensure(state, "form 0", new List<string> { "open" }, 1).Id);
        for (var i = 0; i < DeskRules.MaxItems; i++) DeskRules.Add(state.Forms[0], $"entry {i}", null, null, 2);
        Assert.Throws<ArgumentException>(() => DeskRules.Add(state.Forms[0], "one more", null, null, 2));
    }

    private static DeskState Kamidana(out DeskItem water)
    {
        var state = new DeskState();
        var form = DeskRules.Ensure(state, "denise's kamidana water", new List<string> { "not-done", "done" }, 10, "Denise");
        water = DeskRules.Add(form, "change the water and salt", null, null, 20, "Denise");
        return state;
    }

    private static readonly Guid Vormwerk = Guid.NewGuid();

    [Fact]
    public void SharedDesk_Empty_SaysSo_ButTheyCanStillWriteOnIt()
    {
        var desk = new SharedDeskView(new DeskState(), "Denise", DateTimeOffset.UtcNow, Vormwerk);
        Assert.Equal("Nothing is on the shared desk: no Form has been opened on it.", SharedDesk.Render(desk));
        var write = Assert.Single(SharedDesk.Affordances(desk));
        Assert.Equal((SharedDesk.VerbWrite, Vormwerk), (write.Verb, write.TargetId!.Value));
    }

    [Fact]
    public void SharedDesk_ShowsWhereEachEntryStands_AndWhoLastTouchedIt()
    {
        var state = Kamidana(out var water);
        DeskRules.Set(state.Forms[0], water.Id, "done", 30, "Justin");

        var text = SharedDesk.Render(new SharedDeskView(state, "Denise", DateTimeOffset.UtcNow, Vormwerk));

        Assert.Contains("\"denise's kamidana water\", opened by you (not-done / done)", text);
        Assert.Contains("- [done] change the water and salt (not-done → done by Justin at ", text);
        Assert.Contains(", 2 changes on record)", text);
    }

    [Fact]
    public void SharedDesk_MarksOffered_AreCapped_PassedDueFirst()
    {
        var state = new DeskState();
        var form = DeskRules.Ensure(state, "mixer cable checklist", new List<string> { "open", "done", "blocked" }, 1);
        for (var i = 0; i < 5; i++) DeskRules.Add(form, $"cable {i}", null, null, 2 + i);
        var late = DeskRules.Add(form, "the late one", null, 5, 9);

        var marks = SharedDesk.Affordances(new SharedDeskView(state, null, DateTimeOffset.FromUnixTimeMilliseconds(1_000), Vormwerk))
            .Where(a => a.Verb!.StartsWith(SharedDesk.VerbMark)).ToList();

        Assert.Equal(3, marks.Count);
        Assert.Equal((late.Id, SharedDesk.VerbMark + "done"), (marks[0].TargetId!.Value, marks[0].Verb));
        Assert.Equal((late.Id, SharedDesk.VerbMark + "blocked"), (marks[1].TargetId!.Value, marks[1].Verb));
    }
}
