using System;
using System.IO;

internal static class RenovationLedgerTests
{
    public static void Run()
    {
        RenovationLedger ledger = new RenovationLedger();
        Assert(ledger.Reserve("request1", 11UL, "2/water", "contractor", false, "50:1x4"), "first request refused");
        Assert(ledger.Reserve("request1", 11UL, "2/water", "contractor", false, "50:1x4"), "retry refused");
        Assert(!ledger.Reserve("request1", 11UL, "2/water", "contractor", false, "0"), "request quote changed on retry");
        Assert(!ledger.Reserve("request1", 11UL, "2/water", "different", false), "id reused with changed content");
        Assert(!ledger.Reserve("request2", 12UL, "2/water", "contractor", false), "simultaneous reservation accepted");
        Assert(!ledger.Reserve("request3", 12UL, "2/electric", "contractor", false), "concurrent renovation accepted before prior payment resolved");
        Assert(!ledger.Apply("request1"), "unpaid request applied");
        string profileHash = new string('a', 64);
        Assert(ledger.Paid("request1", profileHash), "payment confirmation refused");
        Assert(ledger.Paid("request1", profileHash), "duplicate payment confirmation refused");
        Assert(!ledger.Paid("request1", new string('b', 64)), "different charged profile accepted for a paid request");
        Assert(!ledger.Cancel("request1"), "paid request cancelled");
        Assert(!ledger.Apply("request1"), "paid request marked applied before game execution began");
        Assert(ledger.BeginApply("request1"), "game execution could not be recorded");
        Assert(!ledger.BeginApply("request1"), "ambiguous game execution was allowed to run twice");
        RenovationLedger interrupted = new RenovationLedger();
        Assert(interrupted.TryLoad(ledger.Serialize()) && interrupted.StateOf("request1") == RenovationStage.Executing, "interrupted game execution was not preserved");
        Assert(!interrupted.BeginApply("request1"), "interrupted execution was automatically retried");
        Assert(!interrupted.Retry("missing"), "an unknown request was retried");
        Assert(interrupted.Retry("request1") && interrupted.StateOf("request1") == RenovationStage.Paid, "an execution the loaded world lacks could not be retried");
        Assert(!interrupted.Retry("request1"), "a paid request was retried as if it had executed");
        Assert(interrupted.BeginApply("request1"), "a retried request could not execute again");
        Assert(interrupted.Apply("request1") && !interrupted.Retry("request1"), "an applied request was sent back to paid");
        Assert(ledger.Apply("request1") && ledger.Apply("request1"), "apply or duplicate acknowledgement failed");
        string saved = ledger.Serialize();
        RenovationLedger reloaded = new RenovationLedger();
        Assert(reloaded.TryLoad(saved), "ledger did not reload");
        Assert(reloaded.StateOf("request1") == RenovationStage.Applied, "applied request was forgotten");
        Assert(reloaded.Paid("request1", profileHash) && reloaded.Apply("request1"), "restart retries did not remain idempotent");
        RenovationRecord record;
        Assert(reloaded.TryGet("request1", out record), "reloaded request metadata missing");
        Assert(record.Guest == 11UL && record.Target == "2/water" && record.Contractor == "contractor" && !record.Final && record.Quote == "50:1x4" && record.ProfileHash == profileHash, "reloaded request metadata changed");
        Assert(!reloaded.TryLoad(saved + ":broken"), "malformed ledger accepted");
        Assert(reloaded.StateOf("request1") == RenovationStage.Applied, "bad load destroyed existing ledger");
        Assert(reloaded.Reserve("request2", 12UL, "2/water", "contractor", false), "completed reservation still locks target");
        Assert(reloaded.Pending().Count == 1 && reloaded.Pending()[0].Id == "request2", "pending recovery list incorrect");
        Assert(reloaded.Cancel("request2"), "unpaid reservation could not cancel");
        Assert(reloaded.Pending().Count == 0, "cancelled reservation remained pending");
        string dir = Path.Combine(Path.GetTempPath(), "coop-renovation-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "ledger.txt");
            Assert(RenovationLedgerStore.Save(file, reloaded), "journal was not written");
            RenovationLedger disk = new RenovationLedger();
            Assert(RenovationLedgerStore.Load(file, disk), "journal was not loaded");
            Assert(disk.StateOf("request1") == RenovationStage.Applied, "journal lost the applied transaction");
            Assert(disk.Reserve("request4", 13UL, "3/heating", "contractor", false), "new reservation failed");
            Assert(RenovationLedgerStore.Save(file, disk), "journal replacement failed");
            RenovationLedger replacement = new RenovationLedger();
            Assert(RenovationLedgerStore.Load(file, replacement) && replacement.StateOf("request4") == RenovationStage.Reserved, "replacement lost new reservation");
            File.WriteAllText(file, "damaged");
            Assert(!RenovationLedgerStore.Load(file, disk), "damaged journal accepted");
            Assert(disk.StateOf("request1") == RenovationStage.Applied, "damaged journal erased live transactions");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    private static void Assert(bool condition, string why)
    {
        if (!condition) throw new Exception(why);
    }
}
