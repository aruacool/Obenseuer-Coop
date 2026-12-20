// When the player's own body must be hidden again (see OwnBody).
internal static class OwnBodyPolicy
{
    public static bool ShouldHide(bool firstPerson, bool controlsTaken, int visibleRenderers)
    {
        return firstPerson && !controlsTaken && visibleRenderers > 0;
    }
}
