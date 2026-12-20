using System;
using System.Collections.Generic;

internal static class DeathPenaltyRuleTests
{
    public static void Run()
    {
        // MoneyLoss: OC is kept whole, RM in tenths, always rounded down so the loss never exceeds the percent.
        Assert(DeathPenaltyRule.MoneyLoss(1000, 20, false) == 200, "20% of 1000 OC is not 200");
        Assert(DeathPenaltyRule.MoneyLoss(999, 20, false) == 199, "a fraction of an OC was taken");
        Assert(Math.Abs(DeathPenaltyRule.MoneyLoss(12.5, 20, true) - 2.5) < 1e-9, "20% of 12.5 RM is not 2.5");
        Assert(DeathPenaltyRule.MoneyLoss(0.3, 20, true) == 0, "less than a tenth of RM was taken");
        Assert(DeathPenaltyRule.MoneyLoss(50, 250, false) == 50, "more than the wallet was taken");
        Assert(DeathPenaltyRule.MoneyLoss(50, -5, false) == 0, "a negative percent took money");
        Assert(DeathPenaltyRule.MoneyLoss(-10, 20, false) == 0, "an empty wallet lost money");

        // Pick: distinct stacks, never more than there are.
        Random random = new Random(7);
        List<int> two = DeathPenaltyRule.Pick(5, 2, random);
        Assert(two.Count == 2 && two[0] != two[1] && two[0] >= 0 && two[0] < 5 && two[1] >= 0 && two[1] < 5, "two distinct stacks of five were not picked");
        Assert(DeathPenaltyRule.Pick(1, 3, random).Count == 1, "more stacks were picked than there are");
        Assert(DeathPenaltyRule.Pick(0, 3, random).Count == 0, "a stack was picked from an empty inventory");
        Assert(DeathPenaltyRule.Pick(5, 0, random).Count == 0, "a stack was picked with the item loss off");
        List<int> all = DeathPenaltyRule.Pick(4, 4, random);
        all.Sort();
        Assert(all.Count == 4 && all[0] == 0 && all[3] == 3, "picking every stack missed one");

        // The host's settings on the wire.
        double percent;
        int items;
        Assert(DeathPenaltyRule.TryParse(DeathPenaltyRule.Format(20, 2), out percent, out items) && percent == 20 && items == 2, "the settings do not round-trip");
        Assert(DeathPenaltyRule.TryParse("DP|12.5|0", out percent, out items) && percent == 12.5 && items == 0, "a fractional percent was refused");
        Assert(!DeathPenaltyRule.TryParse("DP|x|2", out percent, out items), "a bad percent was accepted");
        Assert(!DeathPenaltyRule.TryParse("DP|20", out percent, out items), "a short line was accepted");
        Assert(!DeathPenaltyRule.TryParse("TS|20|2", out percent, out items), "another message was accepted");
        Assert(DeathPenaltyRule.TryParse("DP|500|99", out percent, out items) && percent == DeathPenaltyRule.MaxPercent && items == DeathPenaltyRule.MaxItems, "out of range settings were not clamped");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
