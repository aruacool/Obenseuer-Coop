using System;

internal static class RestRuleTests
{
    public static void Run()
    {
        // Alone: the game's own speed, whatever it is.
        Assert(RestRule.Want(false, 40f, false, true, 40f, 1f) == 40f, "alone, sleeping keeps the game's speed");
        Assert(RestRule.Want(false, 8f, false, false, 1f, 1f) == 8f, "alone, crafting keeps the game's speed");

        // Co-op: nobody fast-forwards the others unless everyone rests.
        Assert(RestRule.Want(true, 40f, false, true, 40f, 1f) == 1f, "the host asleep alone does not skip time");
        Assert(RestRule.Want(true, 8f, false, false, 1f, 1f) == 1f, "the host crafting does not skip time");
        Assert(RestRule.Want(true, 1f, false, false, 1f, 60f) == 1f, "a guest waiting alone does not skip time");
        Assert(RestRule.Want(true, 0.5f, false, false, 1f, 1f) == 0.5f, "a slow-down (card game) is kept");

        // Everyone resting: the fastest resting speed.
        Assert(RestRule.Want(true, 40f, true, true, 40f, 1f) == 40f, "everyone asleep: the host's sleep speed");
        Assert(RestRule.Want(true, 40f, true, true, 40f, 60f) == 60f, "everyone resting: a faster guest wait wins");
        Assert(RestRule.Want(true, 1f, true, true, 1f, 1f) == 1f, "everyone in bed but nobody asleep yet: normal");
        Assert(RestRule.Want(true, 8f, true, false, 8f, 30f) == 30f, "a host factor that is not rest does not count");

        Assert(RestRule.AllResting(3, 3) && !RestRule.AllResting(2, 3) && !RestRule.AllResting(0, 0), "all resting counts every player");
        Assert(RestRule.NightOver(true, false) && !RestRule.NightOver(true, true) && !RestRule.NightOver(false, false), "the night ends when someone gets up during the skip");

        Assert(!RestRule.PassOutOver(100f, 100f + RestRule.PassOutSeconds - 1f), "a passed-out player stays down for the full time");
        Assert(RestRule.PassOutOver(100f, 100f + RestRule.PassOutSeconds), "a passed-out player comes to after the full time");
        Assert(!RestRule.PassOutOver(-1f, 1000f), "no pass-out, no wake");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
