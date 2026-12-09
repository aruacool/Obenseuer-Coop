using System;

internal static class LightDamperTests
{
    public static void Run()
    {
        LightDamper d = new LightDamper();
        Assert(!d.ShouldSend("a", 0f, false, false), "a call that changed nothing was sent");
        Assert(d.ShouldSend("a", 0f, false, true), "a real switch was not sent");

        d.NoteRemote("b", 10f);
        Assert(!d.ShouldSend("b", 10.5f, true, false), "a local switch right after a remote one was sent back");
        Assert(d.ShouldSend("b", 12f, false, true), "a switch long after the remote one was held back");

        LightDamper loop = new LightDamper();
        bool on = false;
        int sent = 0;
        for (int i = 0; i < 40; i++)
        {
            if (loop.ShouldSend("c", i * 0.5f, on, !on)) sent++;
            on = !on;
        }
        Assert(sent <= LightDamper.MaxSends, "a light that flips forever kept being sent: " + sent);
        Assert(loop.Muted("c"), "a flapping light was not muted");
        Assert(loop.ShouldSend("d", 20f, false, true), "muting one light muted another");

        loop.Reset();
        Assert(!loop.Muted("c"), "a scene change did not clear the mute");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
