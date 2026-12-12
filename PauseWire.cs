using System;

// Pure: the shared pause. Anyone asks the host (PAUSEREQ|1 or |0); the host decides and tells everyone
// (PAUSE|1|name while paused, repeated as a heartbeat, PAUSE|0|name once on resume). A guest that hears no
// heartbeat for StaleSeconds resumes by itself, so a vanished host can never leave everyone frozen.
internal static class PauseWire
{
    internal const string Req = "PAUSEREQ|";
    internal const string State = "PAUSE|";
    internal const float HeartbeatSeconds = 2f;
    internal const float StaleSeconds = 10f;
    internal const int MaxName = 24;

    internal static string Request(bool on)
    {
        return Req + (on ? "1" : "0");
    }

    internal static string Announce(bool on, string name)
    {
        return State + (on ? "1" : "0") + "|" + Clean(name);
    }

    internal static bool ParseRequest(string text, out bool on)
    {
        on = false;
        if (text == null || !text.StartsWith(Req, StringComparison.Ordinal) || text.Length != Req.Length + 1) return false;
        char c = text[Req.Length];
        if (c != '0' && c != '1') return false;
        on = c == '1';
        return true;
    }

    internal static bool ParseState(string text, out bool on, out string name)
    {
        on = false;
        name = "";
        if (text == null || !text.StartsWith(State, StringComparison.Ordinal)) return false;
        string[] parts = text.Split('|');
        if (parts.Length != 3 || (parts[1] != "0" && parts[1] != "1") || parts[2].Length > MaxName) return false;
        on = parts[1] == "1";
        name = Clean(parts[2]);
        return true;
    }

    internal static bool Stale(float heardAt, float now)
    {
        return now - heardAt > StaleSeconds;
    }

    internal static string Clean(string name)
    {
        if (string.IsNullOrEmpty(name)) return "someone";
        string text = "";
        foreach (char c in name)
        {
            if (text.Length >= MaxName) break;
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == ' ' || c == '-' || c == '_' || c == '.' || c == '\'';
            text += ok ? c : '_';
        }
        text = text.Trim();
        return text.Length == 0 ? "someone" : text;
    }
}
