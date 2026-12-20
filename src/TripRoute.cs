// How the host sends a guest who asked to travel. A trip through a door (an entry) lands at that door,
// even when the scene is the one the host stands in; only a trip with no door follows the host.
internal static class TripRoute
{
    public const string NoEntry = "NONE";

    public static bool ByEntry(string scene, string hostScene, string entry)
    {
        if (!string.Equals(scene, hostScene, System.StringComparison.Ordinal)) return true;
        return !string.IsNullOrEmpty(entry) && entry != NoEntry;
    }
}
