// While this game stands still (paused with its window not in front, or a long hitch) it can receive
// nothing, so that time must not count as the host being silent. Without this, every guest who came
// back from a stall of 15 s or more was told "The host left the lobby or the connection was lost".
internal static class StallClock
{
    public const float NeverSeen = -1000f;
    public const float StallAfter = 2f;

    // The host's last-packet time, moved forward by the length of a stall that just ended.
    public static float Shift(float seenAt, float lastTick, float now)
    {
        if (seenAt <= NeverSeen || lastTick < 0f) return seenAt;
        float gap = now - lastTick;
        if (gap <= StallAfter) return seenAt;
        return seenAt + gap;
    }
}
