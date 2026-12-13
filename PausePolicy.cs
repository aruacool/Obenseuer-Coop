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

    internal const float StuckAfter = 1.5f;

    // A co-op game at speed 0 for no co-op reason is stuck: saving behind an open ESC menu leaves the speed at 0
    // (SavingUI.HideSavingUI only restores it when no menu is open), and a host at 0 stops every guest's clock.
    public static bool StuckAtZero(bool inCoop, bool inWorld, bool sharedPause, bool loading, bool saving, float zeroFor)
    {
        return inCoop && inWorld && !sharedPause && !loading && !saving && zeroFor >= StuckAfter;
    }
}
