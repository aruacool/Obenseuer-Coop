using System;

internal static class LeaveConfirmTests
{
    public static void Run()
    {
        LeaveConfirm.Reset();
        Assert(LeaveConfirm.Press(10f, false, false) == LeaveConfirm.Result.Leave, "on the menu one press should leave");
        Assert(LeaveConfirm.Press(20f, true, false) == LeaveConfirm.Result.Arm, "in a world the first press should only arm");
        Assert(LeaveConfirm.Press(22f, true, false) == LeaveConfirm.Result.Leave, "a second press within the window should leave");
        Assert(LeaveConfirm.Press(30f, true, false) == LeaveConfirm.Result.Arm, "after leaving, the next press arms again");
        Assert(LeaveConfirm.Press(30f + LeaveConfirm.Window + 0.1f, true, false) == LeaveConfirm.Result.Arm, "a late second press should arm again, not leave");
        LeaveConfirm.Reset();
        Assert(LeaveConfirm.Press(40f, true, true) == LeaveConfirm.Result.Ignore, "a press during a travel invite belongs to the invite");
        Assert(LeaveConfirm.Press(41f, true, false) == LeaveConfirm.Result.Arm, "accepting an invite must not count as the first leave press");
        LeaveConfirm.Reset();
        Assert(LeaveConfirm.Press(50f, true, false) == LeaveConfirm.Result.Arm, "arm");
        Assert(LeaveConfirm.Press(51f, true, true) == LeaveConfirm.Result.Ignore, "invite press");
        Assert(LeaveConfirm.Press(52f, true, false) == LeaveConfirm.Result.Arm, "an invite press disarms a pending leave");

        Assert(!FallGuardRule.Rescue(4f, 0), "walking down stairs is not a fall out of the map");
        Assert(!FallGuardRule.Rescue(-3f, 0), "going up is not a fall");
        Assert(FallGuardRule.Rescue(FallGuardRule.FallMeters, 0), "a fall out of the map is rescued");
        Assert(!FallGuardRule.Rescue(100f, FallGuardRule.MaxRescues), "rescues stop after the cap");

        string lamp = "Assets/Content/Prefabs/Building System/Furniture/Lights/Beer Lamp.asset";
        Assert(ShopKey.Compact(lamp) == "~Lights/Beer Lamp", "furniture keys are shortened: " + ShopKey.Compact(lamp));
        Assert(ShopKey.Expand(ShopKey.Compact(lamp)) == lamp, "a short key expands back to the asset path");
        Assert(ShopKey.Compact("Assets/Other/Thing.asset") == "Assets/Other/Thing.asset", "paths outside the furniture folder stay whole");
        Assert(ShopKey.Expand("Assets/Other/Thing.asset") == "Assets/Other/Thing.asset", "a whole path is not expanded");
        Assert(ShopKey.Compact("legacy-id") == "legacy-id" && ShopKey.Expand("legacy-id") == "legacy-id", "furniture ids without a path pass through");
        Assert(ShopKey.Compact(ShopKey.Prefix + ShopKey.Suffix) == ShopKey.Prefix + ShopKey.Suffix, "an empty name is not shortened to nothing");
        int perItem = ShopKey.Compact("Assets/Content/Prefabs/Building System/Furniture/Storage/Large Wooden Wardrobe Double.asset").Length + 4;
        Assert(perItem * 96 < 4096, "a full 96-piece stock fits the stock field");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
