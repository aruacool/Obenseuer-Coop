using System;

internal static class LendWireTests
{
    public static void Run()
    {
        StorePackage package = new StorePackage { Id = "shelf", Skin = 1, Alt = 0 };
        package.Parts.Add(new StorePart { Type = "Storage", Guid = "g1", Json = "{\"a\":\"x|y\nz\"}" });
        LendOrder order = new LendOrder
        {
            LendId = 7, Key = "stored-guid", Manager = "manager-guid",
            Pos = new float[] { 1.5f, -2f, 3.25f }, Rot = new float[] { 0f, 0.7071f, 0f, 0.7071f }, Child = new float[] { 0f, 0f, 0f, 1f },
            Package = package
        };
        LendOrder back;
        Assert(LendWire.TryDecode(LendWire.Encode(order), out back), "a lend order did not decode");
        Assert(back.LendId == 7 && back.Key == "stored-guid" && back.Manager == "manager-guid", "the lend header changed");
        Assert(back.Pos[2] == 3.25f && back.Rot[1] == 0.7071f && back.Child[3] == 1f, "the place pose changed");
        Assert(back.Package.Id == "shelf" && back.Package.Parts.Count == 1 && back.Package.Parts[0].Json == package.Parts[0].Json, "the packed piece changed");

        string good = LendWire.Encode(order);
        Assert(!LendWire.TryDecode(null, out back) && !LendWire.TryDecode("", out back), "an empty lend order was accepted");
        Assert(!LendWire.TryDecode(good.Replace("LEND1|", "LEND2|"), out back), "an unknown version was accepted");
        Assert(!LendWire.TryDecode(good.Replace("|1.5|", "|NaN|"), out back), "a broken position was accepted");
        Assert(!LendWire.TryDecode(good.Substring(0, good.Length - 4), out back), "a cut-off piece was accepted");
        Assert(!LendWire.TryDecode(good.Replace("stored-guid", ""), out back), "a lend order without a key was accepted");

        int id;
        Assert(LendWire.TryLendId(LendWire.BlobName(42), out id) && id == 42, "the lend blob name did not round trip");
        Assert(!LendWire.TryLendId(StoreWire.BlobName(42), out id), "a store blob was taken for a lend");

        bool ok;
        string reason;
        Assert(LendWire.TryAnswer(LendWire.Answer(9, true, ""), out id, out ok, out reason) && id == 9 && ok && reason == "", "a yes answer did not round trip");
        Assert(LendWire.TryAnswer(LendWire.Answer(9, false, "no room|here"), out id, out ok, out reason) && !ok && reason == "no room_here", "a no answer did not round trip");
        Assert(!LendWire.TryAnswer("SLENT|x|1|", out id, out ok, out reason) && !LendWire.TryAnswer("SLENT|1|2|", out id, out ok, out reason), "a broken answer was accepted");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
