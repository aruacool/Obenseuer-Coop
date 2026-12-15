// Pure: the co-op time share. With other players in the world, time only runs faster while every player is resting
// (in a bed asleep, or using Wait); then it runs at the fastest speed any resting player's game asked for. Crafting,
// prison and anything else that speeds the clock up does nothing for the others. A player who passes out is down
// for PassOutSeconds of real time, one who chose to sleep alone for AloneSeconds; both then wake rested, and neither
// skips time for anyone. Alone, the game's own
// speed applies.
internal static class RestRule
{
    internal const float Normal = 1f;
    internal const float PassOutSeconds = 90f;
    internal const float AloneSeconds = 60f;

    internal static float Want(bool coop, float baseWant, bool allResting, bool hostResting, float hostRestFactor, float guestRestMax)
    {
        if (!coop) return baseWant;
        if (!allResting) return baseWant < Normal ? baseWant : Normal;
        float want = Normal;
        if (hostResting && hostRestFactor > want) want = hostRestFactor;
        if (guestRestMax > want) want = guestRestMax;
        return want;
    }

    internal static bool AllResting(int resting, int total)
    {
        return total > 0 && resting >= total;
    }

    // The shared night ends as soon as someone stops resting while time was running faster.
    internal static bool NightOver(bool skipping, bool allResting)
    {
        return skipping && !allResting;
    }

    internal static float Left(float since, float now, float length)
    {
        if (since < 0f) return 0f;
        float left = length - (now - since);
        return left < 0f ? 0f : left > length ? length : left;
    }

    internal static bool PassOutOver(float since, float now)
    {
        return since >= 0f && now - since >= PassOutSeconds;
    }
}
