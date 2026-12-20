using System;
using System.Globalization;

// Pure: messages for broken walls (Breakable) and taken respawning loot, routed like doors: area|kind|guid|...
//   area|BR|guid|damage|type|dx|dy|dz|px|py|pz   a breakable was broken
//   area|TK|guid                                 a respawning map item was picked up
internal static class WorldBreakWire
{
    internal const int MaxGuid = 80;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal static string Break(string area, string guid, int damage, int type, float[] dir, float[] point)
    {
        return area + "|BR|" + guid + "|" + damage.ToString(Inv) + "|" + type.ToString(Inv) + "|"
            + F(dir[0]) + "|" + F(dir[1]) + "|" + F(dir[2]) + "|" + F(point[0]) + "|" + F(point[1]) + "|" + F(point[2]);
    }

    internal static string Taken(string area, string guid)
    {
        return area + "|TK|" + guid;
    }

    internal static bool GuidOk(string guid)
    {
        if (string.IsNullOrEmpty(guid) || guid.Length > MaxGuid) return false;
        foreach (char c in guid) if (c == '|' || c == '\n' || c == '\r') return false;
        return true;
    }

    internal static bool ParseBreak(string[] f, out int damage, out int type, out float[] dir, out float[] point)
    {
        damage = 0; type = 0; dir = new float[3]; point = new float[3];
        if (f.Length != 11 || f[1] != "BR" || !GuidOk(f[2])) return false;
        if (!int.TryParse(f[3], NumberStyles.Integer, Inv, out damage) || damage < 0) return false;
        if (!int.TryParse(f[4], NumberStyles.Integer, Inv, out type)) return false;
        for (int i = 0; i < 3; i++)
        {
            if (!P(f[5 + i], out dir[i]) || !P(f[8 + i], out point[i])) return false;
        }
        return true;
    }

    internal static bool ParseTaken(string[] f)
    {
        return f.Length == 3 && f[1] == "TK" && GuidOk(f[2]);
    }

    private static string F(float v)
    {
        return v.ToString("F3", Inv);
    }

    private static bool P(string s, out float v)
    {
        return float.TryParse(s, NumberStyles.Float, Inv, out v) && !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) < 1e6f;
    }
}
