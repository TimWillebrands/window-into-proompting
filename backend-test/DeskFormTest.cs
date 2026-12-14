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
}
