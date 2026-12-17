using System;

internal static class NpcGlideTests
{
    public static void Run()
    {
        Assert(Math.Abs(NpcGlide.Interval(10.2f, 10f) - 0.2f) < 1e-4f, "the real gap between positions is used");
        Assert(NpcGlide.Interval(10.01f, 10f) == NpcGlide.MinInterval, "two positions at once do not make a jump");
        Assert(NpcGlide.Interval(20f, 10f) == NpcGlide.MaxInterval, "a long silence does not make a crawl");
        Assert(NpcGlide.Part(10f, 10f, 0.2f) == 0f && NpcGlide.Part(11f, 10f, 0.2f) == 1f, "starts at the old position, ends at the new one");
        // Steady walking: equal steps for equal times, so the feet match the floor.
        float first = NpcGlide.Part(10.05f, 10f, 0.2f), second = NpcGlide.Part(10.10f, 10f, 0.2f) - first;
        Assert(Math.Abs(first - second) < 1e-3f, "the speed between two positions is steady");
        Assert(NpcGlide.Walking(10.3f, 10f, 0.2f), "a slightly late position does not stop the legs");
        Assert(!NpcGlide.Walking(10.5f, 10f, 0.2f), "the legs stop once nothing new comes");
    }

    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception("NpcGlide: " + what);
    }
}
