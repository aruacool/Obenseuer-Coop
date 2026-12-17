using System;
using System.Collections.Generic;

internal static class BedPlaceTests
{
    internal static void Run()
    {
        Assert(BedPlace.Offset(0, 1) == 0f, "alone in the middle");
        for (int n = 1; n <= 4; n++)
        {
            float sum = 0f;
            for (int i = 0; i < n; i++) sum += BedPlace.Offset(i, n);
            Assert(Math.Abs(sum) < 0.0001f, n + " people lie around the middle");
            Assert(Math.Abs(BedPlace.Offset(n - 1, n)) <= 0.37f, n + " people fit on a mattress of one metre");
        }
        // Every machine sees the others in its own order, and still lays everyone in a place of their own.
        ulong[] all = { 40, 10, 30, 20 };
        HashSet<int> taken = new HashSet<int>();
        foreach (ulong me in all)
        {
            List<ulong> others = new List<ulong>();
            foreach (ulong o in all) if (o != me) others.Add(o);
            int at = BedPlace.Index(me, others);
            others.Reverse();
            Assert(BedPlace.Index(me, others) == at && taken.Add(at) && at < 4, "one place each, the same on every machine");
        }

        float top;
        int head;
        Assert(BedPlace.Rank("Plane.006", "Plane.006", out top, out head) == 4 && top < 0f, "the mattress of the common bed, people lie on its top");
        Assert(BedPlace.Rank("Plane.006", "mattress_001_usable", out top, out head) == 4, "a mattress on the floor");
        Assert(BedPlace.Rank("matress", "matress", out top, out head) > BedPlace.Rank("bed", "bed", out top, out head), "the mattress before the frame");
        Assert(BedPlace.Rank("pillow", "pillow", out top, out head) == 0 && BedPlace.IsPillow("Pillow_LOD0", ""), "nobody lies on the pillow");
        Assert(BedPlace.Rank("bed_003_reference.001", "bed_002_usable", out top, out head) == 3 && top == 0.56f, "a bed made in one piece has its height noted");
        Assert(BedPlace.Rank("sleepingbag_001_empty_LOD0", "x", out top, out head) == 3 && head == -1, "a sleeping bag");
        Assert(BedPlace.Rank("chair", "chair", out top, out head) == 0 && BedPlace.Rank(null, null, out top, out head) == 0, "anything else is no bed");

        SitWire.SitRecord r;
        Assert(SitWire.Parse(SitWire.Bed(1.5f, -2f, 3.25f, 270f), out r) && r.Lying && !r.Sitting && r.X == 1.5f && r.Y == -2f && r.Yaw == 270f, "lying round-trips");
        Assert(SitWire.Parse(SitWire.Seat(1.5f, -2f, 3.25f, 270f), out r) && r.Sitting && !r.Lying, "sitting still does");
        Assert(SitWire.Parse(SitWire.Stand(), out r) && !r.Sitting && !r.Lying, "and standing up");
        Assert(!SitWire.Parse("3|1|2|3|4", out r) && !SitWire.Parse("2|1|2|3", out r) && !SitWire.Parse("2|NaN|2|3|4", out r), "bad lines are refused");
    }

    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception("BedPlace: " + what);
    }
}
