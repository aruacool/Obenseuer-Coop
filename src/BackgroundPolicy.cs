// Decides the game's "run in background" setting during a co-op session. With it off, the game stops
// while its window is not in front (alt-tab, the Steam overlay, a click on another screen), and a stopped
// player sends nothing: the others are told the host left and the stopped player's body disappears.
// The game's own options menu applies the player's setting whenever it starts, so it is forced on again
// every frame while in a lobby, and the player's setting is put back when the lobby is left.
internal sealed class BackgroundPolicy
{
    private bool forcing;
    private bool saved;

    // Returns the value to apply now, or null to leave the setting as it is.
    public bool? Next(bool inLobby, bool current)
    {
        if (inLobby)
        {
            if (!forcing)
            {
                forcing = true;
                saved = current;
            }
            if (current) return null;
            return true;
        }
        if (!forcing) return null;
        forcing = false;
        if (saved == current) return null;
        return saved;
    }
}
