using System;
using System.Collections.Generic;
using System.Globalization;

// Pure: each guest's last spot per host world, one line each: worldId|scene|x|y|z|yaw
internal static class SpotBook
{
    internal const int MaxEntries = 64;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal sealed class Spot
    {
        public string Scene = "";
        public float X, Y, Z, Yaw;
    }

    internal static Dictionary<string, Spot> Parse(string text)
    {
        Dictionary<string, Spot> book = new Dictionary<string, Spot>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text)) return book;
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            string[] f = line.Split('|');
            if (f.Length != 6 || !Ok(f[0]) || !Ok(f[1]) || book.Count >= MaxEntries) continue;
            Spot s = new Spot { Scene = f[1] };
            if (!P(f[2], out s.X) || !P(f[3], out s.Y) || !P(f[4], out s.Z) || !P(f[5], out s.Yaw)) continue;
            book[f[0]] = s;
        }
        return book;
    }

    internal static string Write(Dictionary<string, Spot> book)
    {
        List<string> lines = new List<string>();
        foreach (KeyValuePair<string, Spot> e in book)
        {
            if (!Ok(e.Key) || e.Value == null || !Ok(e.Value.Scene)) continue;
            lines.Add(e.Key + "|" + e.Value.Scene + "|" + F(e.Value.X) + "|" + F(e.Value.Y) + "|" + F(e.Value.Z) + "|" + F(e.Value.Yaw));
            if (lines.Count >= MaxEntries) break;
        }
        return string.Join("\n", lines.ToArray());
    }

    internal static bool Ok(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > 96) return false;
        foreach (char c in s) if (c == '|' || c == '\n' || c == '\r') return false;
        return true;
    }

    private static string F(float v)
    {
        return v.ToString("F3", Inv);
    }

    private static bool P(string s, out float v)
    {
        return float.TryParse(s, NumberStyles.Float, Inv, out v) && !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) < 100000f;
    }
}
