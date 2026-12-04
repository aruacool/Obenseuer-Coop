// The game's ESC menu (PauseMenu.PauseMenuOpen) sets the game speed to 0. In co-op that stops this
// player's world while the others keep playing, and a host that stops also stops every guest's clock.
// The menu stays open and the controls stay blocked (GameIsPaused); only the game speed is kept.
internal static class PausePolicy
{
    // The game speed to leave after the menu opened: before = the speed before, set = what the game set.
    public static float AfterOpen(bool inCoop, float before, float set)
    {
        return inCoop ? before : set;
    }
}
