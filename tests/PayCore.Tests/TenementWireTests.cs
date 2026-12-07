using System;

internal static class TenementWireTests
{
    public static void Run()
    {
        string text = TenementWire.Snapshot(4, "world/1", "guid", "{\"v\":1}");
        int rev;
        string world, guid, json;
        Assert(TenementWire.TrySnapshot(text, out rev, out world, out guid, out json), "valid snapshot rejected");
        Assert(rev == 4 && world == "world/1" && guid == "guid" && json == "{\"v\":1}", "snapshot values changed");
        Assert(!TenementWire.TrySnapshot("TS1|-1|YQ==|Yg==|Yw==", out rev, out world, out guid, out json), "negative revision accepted");
        Assert(!TenementWire.TrySnapshot("TS1|1|%%%|Yg==|Yw==", out rev, out world, out guid, out json), "malformed encoding accepted");
        Assert(!TenementWire.TrySnapshot("TS1|1|YQ==||Yw==", out rev, out world, out guid, out json), "empty guid accepted");
        Assert(!TenementWire.TrySnapshot(null, out rev, out world, out guid, out json), "null accepted");
        string timerKey;
        int seconds;
        string timer = TenementWire.Timer("world1", 7, "upgrade/2/walls|tier", 120);
        Assert(TenementWire.TryReadTimer(timer, "world1", 7, out timerKey, out seconds) && timerKey == "upgrade/2/walls|tier" && seconds == 120, "the active upgrade lost its host time");
        Assert(!TenementWire.TryReadTimer(timer, "world2", 7, out timerKey, out seconds), "a timer from a different world was accepted");
        Assert(!TenementWire.TryReadTimer(timer, "world1", 8, out timerKey, out seconds), "a timer from a previous upgrade revision was accepted");
        Assert(!TenementWire.TryReadTimer("TIME|world1|7|YQ==|0", "world1", 7, out timerKey, out seconds), "host timer correction could complete a guest upgrade");
        Assert(TenementWire.Snapshot(0, "world1", "guid", "json") == null, "an undeliverable zero revision was emitted");
        TenementDelivery delivery = new TenementDelivery();
        Assert(delivery.Update("first"), "first state not registered");
        Assert(delivery.Revision == 1 && delivery.Owes(5), "new guest was not owed state");
        delivery.Acknowledge(5, 0);
        Assert(delivery.Owes(5), "stale acknowledgement accepted");
        delivery.Acknowledge(5, 1);
        Assert(!delivery.Owes(5), "current acknowledgement ignored");
        Assert(!delivery.Update("first") && !delivery.Owes(5), "unchanged state needlessly resent");
        Assert(delivery.Update("second") && delivery.Owes(5) && delivery.Owes(6), "changed state not owed to all peers");
        delivery.Reset();
        Assert(delivery.Revision == 0 && !delivery.Owes(5), "reset retained an old world revision");
        bool request, success;
        string controlWorld;
        int controlRevision;
        Assert(TenementWire.TryControl("REQ|world1", out request, out controlWorld, out controlRevision, out success) && request && controlWorld == "world1", "valid request rejected");
        Assert(TenementWire.TryControl("ACK|world1|3|0", out request, out controlWorld, out controlRevision, out success) && !request && controlRevision == 3 && !success, "valid failed acknowledgement rejected");
        Assert(!TenementWire.TryControl("ACK|world1|-1|1", out request, out controlWorld, out controlRevision, out success), "negative acknowledgement revision accepted");
        Assert(!TenementWire.TryControl("REQ|world/1", out request, out controlWorld, out controlRevision, out success), "invalid world identifier accepted");
        Assert(TenementWire.Remaining(10, 3) == 7 && TenementWire.Remaining(3, 10) == 1, "guest countdown did not clamp before completion");
        Assert(TenementWire.Remaining(int.MinValue, int.MaxValue) == 1 && TenementWire.Remaining(10, 0) == 10, "countdown overflow or zero tick was mishandled");
        TenementInbox inbox = new TenementInbox();
        Assert(inbox.Receive(1, "guid", "state-a") == TenementInboxResult.Pending, "initial snapshot was not queued");
        Assert(inbox.Applied() == 1, "initial snapshot not applied");
        Assert(inbox.Receive(1, "different-guid", "state-a") == TenementInboxResult.Conflict, "same revision accepted a different controller id");
        inbox.ClearPending();
        Assert(inbox.Receive(2, "guid", "state-b") == TenementInboxResult.Pending, "new snapshot not queued");
        Assert(inbox.Receive(3, "guid", "state-a") == TenementInboxResult.Acknowledge, "return to current state was not acknowledged");
        Assert(inbox.Received == 3 && inbox.PendingRevision == -1 && inbox.PendingJson == null, "older pending snapshot survived newer state");
        Assert(inbox.Receive(4, "different-guid", "state-a") == TenementInboxResult.Pending, "different controller id bypassed validation");
        Assert(inbox.Receive(2, "guid", "state-b") == TenementInboxResult.Ignore, "stale snapshot accepted");
    }

    private static void Assert(bool value, string reason)
    {
        if (!value) throw new Exception(reason);
    }
}
