using System;
using System.Globalization;

// "EMO|twerk|<seconds into the dance>" while someone dances, "EMO|-" when they stop. Sent on the held-items channel.
internal static class EmoteWire
{
    internal const string Twerk = "twerk";
    private const string Prefix = "EMO|";
    private const int MaxLength = 40;
    private const float MaxSeconds = 86400f;

    internal static string Dance(string name, float seconds)
    {
        return Prefix + name + "|" + seconds.ToString("0.00", CultureInfo.InvariantCulture);
    }

    internal static string Stop()
    {
        return Prefix + "-";
    }

    // name is null for a stop.
    internal static bool Parse(string text, out string name, out float seconds)
    {
        name = null;
        seconds = 0f;
        if (text == null || text.Length > MaxLength || !text.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        string[] f = text.Split('|');
        if (f.Length == 2) return f[1] == "-";
        if (f.Length != 3 || f[1] != Twerk) return false;
        if (!float.TryParse(f[2], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds) || !(seconds >= 0f && seconds <= MaxSeconds)) return false;
        name = f[1];
        return true;
    }
}
