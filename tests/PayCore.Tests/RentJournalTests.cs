using System;

internal static class RentJournalTests
{
    public static void Run()
    {
        RentJournal journal = new RentJournal();
        RentMessage share = new RentMessage { Id = new string('a', 32), Peer = 42UL, Oc = 5, RmTenths = 0 };
        Assert(journal.Stage(1000UL, new[] { share }), "a share was not staged");
        Assert(journal.Applied(new[] { share.Id }), "a staged share was not applied");
        Assert(journal.Deliverable().Count == 0, "a share was delivered before the host saved");
        Assert(journal.ConfirmSaved(1000UL) && journal.Deliverable().Count == 1, "a saved share was not deliverable");
        Assert(journal.Watermark == 1000UL, "the watermark did not move to the saved payment");

        RentJournal older = RentJournal.Parse(journal.Serialize());
        Assert(older != null && older.Reconcile(500UL), "loading a save older than a shared payment stopped rent sharing");
        Assert(older.Watermark == 1000UL && older.Deliverable().Count == 1, "loading an older save forgot a share that was already owed");
        Assert(!older.Stage(1000UL, new[] { new RentMessage { Id = new string('b', 32), Peer = 42UL, Oc = 5 } }), "a payment time that was already shared was shared again");

        RentJournal pending = new RentJournal();
        RentMessage unsaved = new RentMessage { Id = new string('c', 32), Peer = 42UL, Oc = 3 };
        Assert(pending.Stage(2000UL, new[] { unsaved }) && pending.Applied(new[] { unsaved.Id }), "an unsaved share was not recorded");
        RentJournal reloaded = RentJournal.Parse(pending.Serialize());
        Assert(reloaded != null && reloaded.Reconcile(1500UL) && reloaded.Count == 0, "a share the loaded save never had was kept");

        RentJournal uncertain = new RentJournal();
        uncertain.MarkUncertain();
        Assert(!uncertain.Reconcile(0UL), "an uncertain journal was accepted");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
