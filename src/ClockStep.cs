// Pure elapsed-time accounting for a guest that follows the host clock (no Unity references, unit tested).
//
// The game's TimeOfDayAzure.CalculateDeltaTime turns the change in floor(timeline * 3600) into game seconds and
// publishes them to every SecondsPassed subscriber (flashlight drain, player needs, plants, fuel, storage ...).
// It treats EVERY backwards step as a midnight rollover, so a guest correction of one second back publishes
// 86,399 seconds. A guest clock that is re-seeded (first sample, new area, after a load) can also jump hours
// forward although nobody lived through them. ClockStep decides what such a step really was.
internal static class ClockStep
{
    public const int Day = 86400;
    public const int HalfDay = Day / 2;
    // A correction this far back (game seconds) is held: nothing is published until the clock passes the old
    // value again, so the seconds already counted are not counted twice. Larger steps back are rebased.
    public const int HoldSeconds = 300;
    // Steps at least this large (either way) are logged as discontinuities.
    public const int LogSeconds = 60;

    internal enum Kind
    {
        Run,     // let the game count the step (ordinary progression, genuine midnight, accelerated time)
        Hold,    // a small correction back: publish nothing, keep the old prevTime
        Rebase,  // a large correction back or a re-seed: publish nothing, prevTime = current
    }

    // prev and cur are the game's integer seconds of the day (floor(timeline * 3600)).
    public static Kind Decide(int prev, int cur, bool reseed)
    {
        if (prev == 0) return Kind.Run; // the game's own first-sample path: it only stores prevTime
        if (reseed) return Kind.Rebase;
        int gap = Gap(prev, cur);
        if (gap >= 0) return Kind.Run;
        return -gap <= HoldSeconds ? Kind.Hold : Kind.Rebase;
    }

    // Signed shortest step from prev to cur on the 24 h circle, in [-HalfDay, HalfDay).
    public static int Gap(int prev, int cur)
    {
        int raw = cur - prev;
        int wrapped = ((raw + HalfDay) % Day + Day) % Day - HalfDay;
        return wrapped;
    }

    // What the unpatched game would publish for this step (0 when it publishes nothing).
    public static int GameDelta(int prev, int cur)
    {
        if (prev == 0) return 0;
        int delta = cur - prev;
        if (delta == 0) return 0;
        return delta < 0 ? cur + Day - prev : delta;
    }
}
