// Pure: whether a guest that dropped below where a load placed it is put back. A real fall down stairs or off a
// ledge stays well under FallMeters in the game's interiors and yards; falling out of the map does not. A few
// rescues at most, so a spot that keeps failing cannot loop forever.
internal static class FallGuardRule
{
    internal const float FallMeters = 25f;
    internal const int MaxRescues = 3;

    internal static bool Rescue(float drop, int rescuesSoFar)
    {
        return drop >= FallMeters && rescuesSoFar < MaxRescues;
    }
}
