using System;
using System.Collections.Generic;

internal static class ContainerBudgetTests
{
    public static void Run()
    {
        FrameBudget items = new FrameBudget(3, 1000.0);
        int n = 0;
        while (items.Next()) n++;
        Assert(n == 3, "item budget allowed " + n);
        FrameBudget none = new FrameBudget(10, 0.0);
        Assert(none.Next() && !none.Next(), "an exhausted time budget must still allow the first item and then stop");

        DigestQueue q = new DigestQueue(3);
        Assert(q.Add("a", "1") && q.Add("b", "1") && q.Add("a", "2"), "queue refused room it had");
        Assert(q.Count == 2, "a repeated key was queued twice");
        Assert(q.Add("c", "1") && !q.Add("d", "1"), "queue capacity not enforced");
        Assert(q.Add("b", "3"), "updating a waiting key must work when full");
        string key, hash;
        Assert(q.TryTake(out key, out hash) && key == "a" && hash == "2", "first key or newest hash lost: " + key + " " + hash);
        Assert(q.TryTake(out key, out hash) && key == "b" && hash == "3", "second key wrong: " + key + " " + hash);
        Assert(q.TryTake(out key, out hash) && key == "c", "third key wrong");
        Assert(!q.TryTake(out key, out hash) && q.Count == 0, "queue not empty");
        q.Add("x", "1");
        q.Clear();
        Assert(!q.TryTake(out key, out hash), "a cleared queue still handed out work");

        RepairSlots slots = new RepairSlots(2);
        Assert(slots.CanSend(7), "an idle peer was refused");
        slots.Add(7, 100, 0f);
        slots.Add(7, 101, 50f);
        Assert(!slots.CanSend(7) && slots.CanSend(8), "repair cap not per peer");
        Assert(!slots.Finish(555), "an unrelated blob counted as a repair");
        Assert(slots.Finish(100) && slots.CanSend(7) && slots.InFlight(7) == 1, "a finished repair did not free its slot");
        slots.Add(7, -1, 50f);
        Assert(slots.InFlight(7) == 1, "a refused send (id -1) took a slot");
        Assert(slots.Expire(100f, 90f) == 0 && slots.InFlight(7) == 1, "a young repair expired");
        Assert(slots.Expire(140f, 90f) == 1 && slots.InFlight(7) == 0, "a repair that never reported back kept its slot");

        Dictionary<string, float> marks = new Dictionary<string, float>();
        for (int i = 0; i < 256; i++) marks["k" + i] = 0f;
        marks["fresh"] = 100f;
        SyncMarks.Expire(marks, 100f, 60f, new List<string>());
        Assert(marks.Count == 1 && marks.ContainsKey("fresh"), "old asks were not expired at the cap: " + marks.Count);
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
