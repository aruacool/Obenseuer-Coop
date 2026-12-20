using System;
using System.Collections.Generic;

internal static class PredictionBookTests
{
    public static void Run()
    {
        PredictionBook b = new PredictionBook();
        Assert(b.Open("k", "s0", "s1", 0f), "first open refused");
        Assert(!b.Open("k", "s0", "s1", 0.1f), "second open on the same key accepted");

        // OkThenQuietConfirms
        b.OnOk("k", 0.2f);
        Assert(b.Tick(3.1f).Count == 0, "confirmed before the grace ran out");
        List<Settled> c = b.Tick(3.3f);
        Assert(c.Count == 1 && c[0].Outcome == PredictionOutcome.Confirmed && !b.IsOpen("k"), "ok + quiet did not confirm");

        // StateBeforeOkSettlesOnce
        b.Open("a", "s0", "s1", 0f);
        Assert(b.OnState("a") == PredictionOutcome.Corrected, "state did not correct");
        b.OnOk("a", 0.1f);
        Assert(b.Tick(10f).Count == 0, "a corrected prediction settled twice");

        // ConcurrentRejectRollsBack
        string snap;
        Settled d;
        b.Open("r", "s0", "s1", 0f);
        Assert(b.OnReject("r", out snap) == PredictionOutcome.RolledBack && snap == "s0", "reject did not roll back to the snapshot");
        Assert(b.OnReject("r", out snap) == PredictionOutcome.None, "a second reject rolled back again");

        // NoAnswerTimesOut
        b.Open("t", "s0", "s1", 0f);
        Assert(b.Tick(9.9f).Count == 0, "timed out early");
        List<Settled> t = b.Tick(10.1f);
        Assert(t.Count == 1 && t[0].Outcome == PredictionOutcome.RolledBack && t[0].Snapshot == "s0", "silence did not roll back");

        // AuthorityChangeRollsBackAll
        b.Open("x", "a0", "a1", 0f); b.Open("y", "b0", "b1", 0f);
        Assert(b.RollBackAll().Count == 2 && !b.IsOpen("x") && !b.IsOpen("y"), "authority change left predictions open");

        // RollbackSkippedWhenAlreadyChanged
        Assert(PredictionBook.ShouldRestore("s1", "s1") && !PredictionBook.ShouldRestore("s2", "s1"), "restore rule wrong");

        // LatePredictedState: a Button presses a frame later, the state it ends in is filled in afterwards
        b.Open("late", "s0", null, 0f);
        Assert(b.SetPredicted("late", "s1") && !b.SetPredicted("nope", "s1"), "SetPredicted answered wrong");
        Assert(b.OnReject("late", out d) == PredictionOutcome.RolledBack && d.Predicted == "s1" && d.Snapshot == "s0", "the late predicted state was not carried");

        // Clear
        b.Open("z", "s0", "s1", 0f); b.Clear();
        Assert(!b.IsOpen("z") && b.Tick(100f).Count == 0, "clear kept predictions");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
