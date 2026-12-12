using System;

internal static class ClockStepTests
{
    public static void Run()
    {
        // The bug: what the unpatched game publishes.
        Assert(ClockStep.GameDelta(36005, 36004) == 86399, "the game no longer treats one second back as a day");

        // Ordinary progression and accelerated time are counted.
        Assert(ClockStep.Decide(36000, 36001, false) == ClockStep.Kind.Run, "one second forward was not counted");
        Assert(ClockStep.Decide(36000, 36000 + 3 * 3600, false) == ClockStep.Kind.Run, "accelerated time (sleep/wait) was not counted");
        Assert(ClockStep.Decide(36000, 36000, false) == ClockStep.Kind.Run, "no change should go to the game (it publishes nothing)");

        // Genuine midnight is counted as the small forward step it is.
        Assert(ClockStep.Decide(86399, 2, false) == ClockStep.Kind.Run, "a real midnight was not counted");
        Assert(ClockStep.Gap(86399, 2) == 3, "midnight gap wrong: " + ClockStep.Gap(86399, 2));
        Assert(ClockStep.GameDelta(86399, 2) == 3, "the game's own midnight delta changed");

        // Corrections back are never published as a day.
        Assert(ClockStep.Decide(36005, 36004, false) == ClockStep.Kind.Hold, "one second back was not held");
        Assert(ClockStep.Decide(36005, 36005 - ClockStep.HoldSeconds, false) == ClockStep.Kind.Hold, "a correction at the hold limit was not held");
        Assert(ClockStep.Decide(36005, 36005 - ClockStep.HoldSeconds - 1, false) == ClockStep.Kind.Rebase, "a large correction back was not rebased");
        Assert(ClockStep.Decide(3, 86398, false) == ClockStep.Kind.Hold, "a correction back across midnight was not held");

        // Re-seeding (first sample, new area, after a load) publishes nothing, whatever the direction.
        Assert(ClockStep.Decide(8 * 3600, 20 * 3600, true) == ClockStep.Kind.Rebase, "a forward re-seed was counted");
        Assert(ClockStep.Decide(20 * 3600, 8 * 3600, true) == ClockStep.Kind.Rebase, "a backward re-seed was counted");
        Assert(ClockStep.Decide(0, 20 * 3600, true) == ClockStep.Kind.Run, "the game's first-sample path must stay the game's");

        // Held: once the clock passes the old prevTime again only the new seconds count.
        int prev = 36005;
        Assert(ClockStep.Decide(prev, 36005, false) == ClockStep.Kind.Run && ClockStep.GameDelta(prev, 36005) == 0, "catching up re-published seconds");
        Assert(ClockStep.GameDelta(prev, 36007) == 2, "after a hold the new seconds were not counted");

        // Gap stays inside [-12 h, 12 h).
        for (int p = 1; p < ClockStep.Day; p += 3607)
            for (int c = 0; c < ClockStep.Day; c += 4999)
            {
                int g = ClockStep.Gap(p, c);
                Assert(g >= -ClockStep.HalfDay && g < ClockStep.HalfDay, "gap out of range " + p + " " + c + " " + g);
                Assert(((p + g) % ClockStep.Day + ClockStep.Day) % ClockStep.Day == c, "gap does not land on cur " + p + " " + c);
            }
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
