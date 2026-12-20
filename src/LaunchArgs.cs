using System;

// Steam starts the game from an accepted invite with "+connect_lobby <id>" on the command line (one argument or two).
internal static class LaunchArgs
{
    private const string Flag = "+connect_lobby";

    public static ulong LobbyFrom(string[] args)
    {
        if (args == null) return 0UL;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i] == null ? "" : args[i].Trim();
            string id = null;
            if (string.Equals(a, Flag, StringComparison.OrdinalIgnoreCase)) id = i + 1 < args.Length ? args[i + 1] : null;
            else if (a.StartsWith(Flag + " ", StringComparison.OrdinalIgnoreCase)) id = a.Substring(Flag.Length);
            ulong lobby;
            if (id != null && ulong.TryParse(id.Trim(), out lobby) && lobby != 0UL) return lobby;
        }
        return 0UL;
    }
}
