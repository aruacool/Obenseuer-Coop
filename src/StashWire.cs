using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// The shared furniture stash: the host's stash is the group's. Guests forward their stash changes (SADD/SREM),
// the host sends snapshots (SSNAP), and stored entries (furniture kept with its contents) are placed by the host
// (SPLACE/SACK). Pure: no Unity types, so the tests compile it as it is.
internal sealed class StashEntry
{
    public string Id;
    public int Skin;
    public int Alt;
    public int Amount;
    public string Key;

    public bool IsStored
    {
        get { return Key != null; }
    }

    public string PlainKey
    {
        get { return Id + "|" + Skin.ToString(CultureInfo.InvariantCulture) + "|" + Alt.ToString(CultureInfo.InvariantCulture); }
    }

    public static StashEntry Plain(string id, int skin, int alt, int amount)
    {
        StashEntry e = new StashEntry();
        e.Id = id;
        e.Skin = skin;
        e.Alt = alt;
        e.Amount = amount;
        return e;
    }

    public static StashEntry Stored(string id, int skin, int alt, string key)
    {
        StashEntry e = Plain(id, skin, alt, 1);
        e.Key = key;
        return e;
    }
}

internal sealed class StashMsg
{
    public string Kind;
    public int ReqId;
    public int Rev;
    public StashEntry Entry;
    public List<StashEntry> Entries = new List<StashEntry>();
    public bool Ok;
    public string Reason = "";
    public string Key = "";
    public string Manager = "";
    public float[] Pos;
    public float[] Rot;
    public float[] Child;
}

internal static class StashWire
{
    public const string Channel = "stash";
    public const int MaxEntries = 512;
    public const int MaxText = 160;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Add(StashEntry e)
    {
        return "SADD|" + PlainFields(e);
    }

    public static string Remove(StashEntry e)
    {
        return "SREM|" + PlainFields(e);
    }

    public static string Hello()
    {
        return "SHELLO";
    }

    public static string Snap(int rev, IList<StashEntry> entries)
    {
        int count = Math.Min(entries.Count, MaxEntries);
        StringBuilder b = new StringBuilder();
        b.Append("SSNAP|").Append(rev.ToString(Inv)).Append('|').Append(count.ToString(Inv));
        for (int i = 0; i < count; i++)
        {
            StashEntry e = entries[i];
            b.Append('|').Append(e.IsStored ? "S" : "P").Append('|').Append(Clean(e.Id)).Append('|').Append(e.Skin.ToString(Inv)).Append('|').Append(e.Alt.ToString(Inv))
                .Append('|').Append(e.IsStored ? Clean(e.Key) : e.Amount.ToString(Inv));
        }
        return b.ToString();
    }

    public static string Place(int reqId, string key, string manager, float[] pos, float[] rot, float[] child)
    {
        StringBuilder b = new StringBuilder();
        b.Append("SPLACE|").Append(reqId.ToString(Inv)).Append('|').Append(Clean(key)).Append('|').Append(Clean(manager));
        Floats(b, pos, 3);
        Floats(b, rot, 4);
        Floats(b, child, 4);
        return b.ToString();
    }

    public static string Ack(int reqId, bool ok, string reason)
    {
        return "SACK|" + reqId.ToString(Inv) + "|" + (ok ? "1" : "0") + "|" + Clean(reason);
    }

    // The host's answer to a guest's request to keep a piece that holds things.
    public static string Stored(int reqId, bool ok, string reason)
    {
        return "SSTORED|" + reqId.ToString(Inv) + "|" + (ok ? "1" : "0") + "|" + Clean(reason);
    }

    // Order does not matter: the same stash always hashes the same.
    public static string Hash(IList<StashEntry> entries)
    {
        List<string> parts = new List<string>();
        for (int i = 0; i < entries.Count; i++)
        {
            StashEntry e = entries[i];
            parts.Add(e.IsStored ? "S" + e.PlainKey + "|" + e.Key : "P" + e.PlainKey + "|" + e.Amount.ToString(Inv));
        }
        parts.Sort(StringComparer.Ordinal);
        uint h = 2166136261;
        for (int i = 0; i < parts.Count; i++)
        {
            string p = parts[i];
            for (int j = 0; j < p.Length; j++)
            {
                h ^= p[j];
                h *= 16777619;
            }
            h ^= 10;
            h *= 16777619;
        }
        return parts.Count.ToString(Inv) + ":" + h.ToString("x8", Inv);
    }

    public static bool TryParse(string raw, out StashMsg msg)
    {
        msg = null;
        if (string.IsNullOrEmpty(raw)) return false;
        string[] f = raw.Split('|');
        StashMsg m = new StashMsg();
        m.Kind = f[0];
        switch (m.Kind)
        {
            case "SADD":
            case "SREM":
                if (f.Length != 5) return false;
                m.Entry = ParsePlain(f[1], f[2], f[3], f[4]);
                if (m.Entry == null || m.Entry.Amount < 1) return false;
                break;
            case "SHELLO":
                if (f.Length != 1) return false;
                break;
            case "SSNAP":
                int count;
                if (f.Length < 3 || !Int(f[1], out m.Rev) || !Int(f[2], out count)) return false;
                if (count > MaxEntries || f.Length != 3 + count * 5) return false;
                for (int i = 0; i < count; i++)
                {
                    int at = 3 + i * 5;
                    StashEntry e;
                    if (f[at] == "P") e = ParsePlain(f[at + 1], f[at + 2], f[at + 3], f[at + 4]);
                    else if (f[at] == "S") e = ParseStored(f[at + 1], f[at + 2], f[at + 3], f[at + 4]);
                    else return false;
                    if (e == null) return false;
                    m.Entries.Add(e);
                }
                break;
            case "SPLACE":
                if (f.Length != 15 || !Int(f[1], out m.ReqId) || f[2].Length == 0 || f[3].Length == 0) return false;
                m.Key = f[2];
                m.Manager = f[3];
                m.Pos = new float[3];
                m.Rot = new float[4];
                m.Child = new float[4];
                if (!ParseFloats(f, 4, m.Pos) || !ParseFloats(f, 7, m.Rot) || !ParseFloats(f, 11, m.Child)) return false;
                break;
            case "SACK":
            case "SSTORED":
                if (f.Length != 4 || !Int(f[1], out m.ReqId) || (f[2] != "0" && f[2] != "1")) return false;
                m.Ok = f[2] == "1";
                m.Reason = f[3];
                break;
            default:
                return false;
        }
        msg = m;
        return true;
    }

    private static string PlainFields(StashEntry e)
    {
        return Clean(e.Id) + "|" + e.Skin.ToString(Inv) + "|" + e.Alt.ToString(Inv) + "|" + e.Amount.ToString(Inv);
    }

    private static StashEntry ParsePlain(string id, string skin, string alt, string amount)
    {
        int s, a, n;
        if (id.Length == 0 || !Int(skin, out s) || !Int(alt, out a) || !Int(amount, out n) || n < 1) return null;
        return StashEntry.Plain(id, s, a, n);
    }

    private static StashEntry ParseStored(string id, string skin, string alt, string key)
    {
        int s, a;
        if (id.Length == 0 || key.Length == 0 || !Int(skin, out s) || !Int(alt, out a)) return null;
        return StashEntry.Stored(id, s, a, key);
    }

    private static void Floats(StringBuilder b, float[] values, int count)
    {
        for (int i = 0; i < count; i++) b.Append('|').Append((values != null && i < values.Length ? values[i] : 0f).ToString("R", Inv));
    }

    private static bool ParseFloats(string[] f, int at, float[] into)
    {
        for (int i = 0; i < into.Length; i++)
        {
            float v;
            if (!float.TryParse(f[at + i], NumberStyles.Float, Inv, out v) || float.IsNaN(v) || float.IsInfinity(v)) return false;
            into[i] = v;
        }
        return true;
    }

    private static bool Int(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.None, Inv, out value);
    }

    private static string Clean(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string plain = text.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ');
        return plain.Length > MaxText ? plain.Substring(0, MaxText) : plain;
    }
}

// What a guest has to change to match the host's stash. Pure.
internal static class StashDiff
{
    public static void Plain(IList<StashEntry> local, IList<StashEntry> host, out List<StashEntry> add, out List<StashEntry> remove)
    {
        Dictionary<string, StashEntry> have = Sum(local);
        Dictionary<string, StashEntry> want = Sum(host);
        add = new List<StashEntry>();
        remove = new List<StashEntry>();
        foreach (KeyValuePair<string, StashEntry> pair in want)
        {
            StashEntry mine;
            int now = have.TryGetValue(pair.Key, out mine) ? mine.Amount : 0;
            if (pair.Value.Amount > now) add.Add(StashEntry.Plain(pair.Value.Id, pair.Value.Skin, pair.Value.Alt, pair.Value.Amount - now));
        }
        foreach (KeyValuePair<string, StashEntry> pair in have)
        {
            StashEntry theirs;
            int target = want.TryGetValue(pair.Key, out theirs) ? theirs.Amount : 0;
            if (pair.Value.Amount > target) remove.Add(StashEntry.Plain(pair.Value.Id, pair.Value.Skin, pair.Value.Alt, pair.Value.Amount - target));
        }
    }

    public static void Stored(IList<string> localKeys, IList<StashEntry> host, out List<string> drop, out List<StashEntry> add)
    {
        HashSet<string> hostKeys = new HashSet<string>(StringComparer.Ordinal);
        add = new List<StashEntry>();
        drop = new List<string>();
        HashSet<string> mine = new HashSet<string>(localKeys, StringComparer.Ordinal);
        for (int i = 0; i < host.Count; i++)
        {
            if (!host[i].IsStored) continue;
            hostKeys.Add(host[i].Key);
            if (!mine.Contains(host[i].Key)) add.Add(host[i]);
        }
        for (int i = 0; i < localKeys.Count; i++)
        {
            if (!hostKeys.Contains(localKeys[i])) drop.Add(localKeys[i]);
        }
    }

    private static Dictionary<string, StashEntry> Sum(IList<StashEntry> entries)
    {
        Dictionary<string, StashEntry> sum = new Dictionary<string, StashEntry>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Count; i++)
        {
            StashEntry e = entries[i];
            if (e.IsStored) continue;
            StashEntry total;
            if (sum.TryGetValue(e.PlainKey, out total)) total.Amount += e.Amount;
            else sum[e.PlainKey] = StashEntry.Plain(e.Id, e.Skin, e.Alt, e.Amount);
        }
        return sum;
    }
}
