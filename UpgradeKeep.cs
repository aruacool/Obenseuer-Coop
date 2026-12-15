// Pure: when the host's tenement state arrives, a building part that is already standing as the host has it stays as
// it is. The game's own loader rebuilds every part from scratch, which is fine once behind a loading screen but not
// during play: picked mushrooms came back, the generator started over and its open screen pointed at a removed object.
internal static class UpgradeKeep
{
    internal static bool Keep(bool applying, bool known, bool standing, bool sameObject, bool samePrefab, int wasLevel, int level, bool wasBuilding, bool building)
    {
        return applying && known && standing && sameObject && samePrefab && wasLevel == level && wasBuilding == building;
    }
}
