using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// Pure: lamp and candle states in an area.
//   <area>|<kind>|<key>|<state>          one change   (kind: PW furniture power, MS multi-state lamp, CL candle, LO light set)
//   <area>|LB|<kind>,<key>,<state>;...   the area's current states, sent by the area's authority to a newcomer
internal static class LampWire
{
    internal const int MaxText = 900;
    internal const int MaxState = 63;
    internal static readonly string[] Kinds = { "PW", "MS", "CL", "LO" };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal struct Entry
    {
        public string Kind;
        public string Key;
        public int State;
    }

    internal static bool IsKind(string k)
    {
        return Array.IndexOf(Kinds, k) >= 0;
    }

    // A key safe inside the message: the object's GUID as it is, anything else (a scene path) hashed.
    internal static string SafeKey(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        if (raw.Length <= 60)
        {
            bool ok = true;
            foreach (char c in raw) if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.')) { ok = false; break; }
            if (ok) return raw;
        }
        ulong h = 14695981039346656037UL;
        foreach (byte b in Encoding.UTF8.GetBytes(raw)) { h ^= b; h *= 1099511628211UL; }
        return "h" + h.ToString("x16", Inv);
    }

    internal static string One(string area, string kind, string key, int state)
    {
        return area + "|" + kind + "|" + key + "|" + state.ToString(Inv);
    }

    internal static List<string> Batch(string area, IList<Entry> entries)
    {
        List<string> outList = new List<string>();
        StringBuilder sb = null;
        foreach (Entry e in entries)
        {
            string part = e.Kind + "," + e.Key + "," + e.State.ToString(Inv);
            if (sb != null && Encoding.UTF8.GetByteCount(sb.ToString()) + part.Length + 1 > MaxText)
            {
                outList.Add(sb.ToString());
                sb = null;
            }
            if (sb == null) sb = new StringBuilder(area + "|LB|" + part);
            else sb.Append(';').Append(part);
        }
        if (sb != null) outList.Add(sb.ToString());
        return outList;
    }

    internal static bool Parse(string text, out string area, out bool batch, List<Entry> into)
    {
        area = null;
        batch = false;
        into.Clear();
        if (text == null || Encoding.UTF8.GetByteCount(text) > MaxText) return false;
        string[] f = text.Split('|');
        if (f.Length == 3 && f[1] == "LB")
        {
            area = f[0];
            batch = true;
            foreach (string part in f[2].Split(';'))
            {
                string[] p = part.Split(',');
                Entry e;
                if (p.Length != 3 || !Make(p[0], p[1], p[2], out e)) return false;
                into.Add(e);
            }
            return into.Count > 0;
        }
        if (f.Length != 4) return false;
        area = f[0];
        Entry one;
        if (!Make(f[1], f[2], f[3], out one)) return false;
        into.Add(one);
        return true;
    }

    private static bool Make(string kind, string key, string state, out Entry e)
    {
        e = new Entry();
        int s;
        if (!IsKind(kind) || SafeKey(key) != key || !int.TryParse(state, NumberStyles.Integer, Inv, out s) || s < 0 || s > MaxState) return false;
        if (kind != "MS" && s > 1) return false;
        e = new Entry { Kind = kind, Key = key, State = s };
        return true;
    }
}
