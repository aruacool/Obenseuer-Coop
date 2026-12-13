using System;
using System.Collections.Generic;
using System.Globalization;

// Pure: who is lying in bed waiting to sleep together.
//   BEDR|1 / BEDR|0          a guest pressed Sleep (lies down awake) / got up again; repeated every few seconds
//   BEDL|<names in bed>|<names still up>   the host's list, names comma separated
//   BEDGO                     the host saw everyone lying down: everyone falls asleep now
internal static class BedWire
{
    internal const string ReadyOn = "BEDR|1";
    internal const string ReadyOff = "BEDR|0";
    internal const string Go = "BEDGO";
    internal const int MaxName = 20;
    internal const int MaxNames = 16;

    internal static string List(IList<string> inBed, IList<string> up)
    {
        return "BEDL|" + Join(inBed) + "|" + Join(up);
    }

    internal static bool ParseList(string text, List<string> inBed, List<string> up)
    {
        inBed.Clear();
        up.Clear();
        if (text == null || !text.StartsWith("BEDL|", StringComparison.Ordinal) || text.Length > 2 * MaxNames * (MaxName + 1) + 8) return false;
        string[] f = text.Split('|');
        if (f.Length != 3) return false;
        Split(f[1], inBed);
        Split(f[2], up);
        return inBed.Count + up.Count > 0;
    }

    // Everyone falls asleep once every player in the world lies down, and there is someone to wait for.
    internal static bool AllReady(int inBed, int total)
    {
        return total >= 2 && inBed == total;
    }

    internal static string Clean(string name)
    {
        if (name == null) return "";
        string text = "";
        foreach (char c in name)
        {
            if (text.Length >= MaxName) break;
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == ' ' || c == '-' || c == '_' || c == '.' || c == '\'';
            text += ok ? c : '_';
        }
        return text.Trim();
    }

    private static string Join(IList<string> names)
    {
        string text = "";
        int n = 0;
        foreach (string name in names)
        {
            string c = Clean(name);
            if (c.Length == 0) c = "player";
            if (n++ >= MaxNames) break;
            text += (text.Length > 0 ? "," : "") + c;
        }
        return text;
    }

    private static void Split(string field, List<string> into)
    {
        if (field.Length == 0) return;
        foreach (string part in field.Split(','))
        {
            string c = Clean(part);
            if (c.Length > 0 && into.Count < MaxNames) into.Add(c);
        }
    }
}
