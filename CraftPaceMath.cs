using System;

// Pure: how long a hand-worked craft lasts on a shared clock. Alone, the game speeds the clock so such a craft takes
// RealSeconds (manufacturing.StartSpeedUpTime asks SetSpeedFactorByProgressTime for 10 s). In co-op the clock is never
// sped for crafting, so the craft itself is cut to the game seconds that pass in those real seconds.
internal static class CraftPaceMath
{
    internal const float RealSeconds = 10f;

    internal static int GameSecondsIn(float realSeconds, float dayLengthMinutes)
    {
        if (dayLengthMinutes <= 0f || realSeconds <= 0f || float.IsNaN(dayLengthMinutes) || float.IsInfinity(dayLengthMinutes)) return -1;
        double perReal = 86400.0 / (dayLengthMinutes * 60.0);
        return (int)Math.Max(1.0, Math.Ceiling(realSeconds * perReal));
    }

    // The new remaining time: the shorter of what is left and what the real seconds allow; unchanged when unknown.
    internal static int Cut(int remaining, float dayLengthMinutes)
    {
        int limit = GameSecondsIn(RealSeconds, dayLengthMinutes);
        if (limit <= 0 || remaining <= limit) return remaining;
        return limit;
    }
}
