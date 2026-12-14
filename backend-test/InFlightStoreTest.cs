using PartyTown.Services.ResponsePipeline;

namespace BackendTest;

public class InFlightStoreTest
{
    [Fact]
    public void Register_MultipleChatGroups_OnlyReturnsRequested()
    {
        var store = new InFlightStore();
        var groupA = Guid.NewGuid();
        var groupB = Guid.NewGuid();
        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();
        using var cts3 = new CancellationTokenSource();

        store.Register(groupA, 1, cts1);
        var genB = store.Register(groupB, 2, cts2);
        store.Register(groupA, 3, cts3);

        var snapshotA = store.SnapshotForChatGroup(groupA);
        Assert.Equal(2, snapshotA.Count);
        Assert.Contains(snapshotA, s => s.messageId == 1);
        Assert.Contains(snapshotA, s => s.messageId == 3);

        var snapshotB = store.SnapshotForChatGroup(groupB);
        var entryB = Assert.Single(snapshotB);
        Assert.Equal(2, entryB.messageId);
        Assert.Same(genB, entryB.gen);
    }

    [Fact]
    public void Remove_ClearsEntryAndDisposesCts()
    {
        var store = new InFlightStore();
        var chatGroupId = Guid.NewGuid();
        var messageId = 42;
        var cts = new CancellationTokenSource();

        store.Register(chatGroupId, messageId, cts);
        store.Remove(chatGroupId, messageId + 1);
        Assert.Equal(messageId, Assert.Single(store.SnapshotForChatGroup(chatGroupId)).messageId);

        store.Remove(chatGroupId, messageId);

        Assert.Empty(store.SnapshotForChatGroup(chatGroupId));
        Assert.Throws<ObjectDisposedException>(() => cts.Token.Register(() => { }));
    }

    [Fact]
    public void CancelAllAsync_CancelsAllCts()
    {
        var store = new InFlightStore();
        using var cts1 = new CancellationTokenSource();
        using var cts2 = new CancellationTokenSource();

        var disposed = new CancellationTokenSource();
        store.Register(Guid.NewGuid(), 3, disposed);
        disposed.Dispose();
        store.Register(Guid.NewGuid(), 1, cts1);
        store.Register(Guid.NewGuid(), 2, cts2);

        store.CancelAllAsync();

        Assert.True(cts1.IsCancellationRequested);
        Assert.True(cts2.IsCancellationRequested);
    }

    [Fact]
    public void RepairHint_ThatIsTooOld_IsDropped()
    {
        var time = new PlacesTest.ManualTime();
        var store = new InFlightStore(time);
        var room = Guid.NewGuid();
        store.SetRepairHint(room, new RepairHint(7, "Mira", "wait"));
        time.Advance(InFlightStore.RepairHintLasts + TimeSpan.FromSeconds(1));

        Assert.Null(store.ConsumeRepairHint(room));
    }

    [Fact]
    public void RepairHint_WithinItsTime_IsUsedOnce()
    {
        var time = new PlacesTest.ManualTime();
        var store = new InFlightStore(time);
        var room = Guid.NewGuid();
        var hint = new RepairHint(7, "Mira", "wait");
        store.SetRepairHint(room, hint);
        Assert.Null(store.ConsumeRepairHint(Guid.NewGuid()));
        time.Advance(InFlightStore.RepairHintLasts - TimeSpan.FromSeconds(1));

        Assert.Equal(hint, store.ConsumeRepairHint(room));
        Assert.Null(store.ConsumeRepairHint(room));
    }
}
