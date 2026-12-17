using System;

// How an NPC walks between two positions from the player who runs the area: in a straight line over the time between
// them, at a steady speed, and standing still once no new position comes. Positions come about five times a second.
internal static class NpcGlide
{
    internal const float MinInterval = 0.1f;
    internal const float MaxInterval = 0.5f;

    internal static float Interval(float now, float lastAt)
    {
        float gap = now - lastAt;
        return gap < MinInterval ? MinInterval : gap > MaxInterval ? MaxInterval : gap;
    }

    // 0 at the old position, 1 at the new one.
    internal static float Part(float now, float at, float interval)
    {
        float part = (now - at) / interval;
        return part < 0f ? 0f : part > 1f ? 1f : part;
    }

    // Still walking: the next position may be a little late before the legs stop.
    internal static bool Walking(float now, float at, float interval)
    {
        return now - at < interval * 1.75f;
    }
}
