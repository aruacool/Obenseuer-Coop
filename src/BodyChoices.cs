using System;
using System.Collections.Generic;
using System.Text;

// The look message for a player who picked an NPC body: "NPC|<character key>", the key being the NPC's asset name
// (unique in the game's Characters folder, unlike its ID number). Pure.
internal static class NpcLookText
{
    public const int MaxKey = 120;
    private const string Prefix = "NPC|";

    public static string Text(string key)
    {
        return Prefix + Clean(key);
    }

    public static bool TryParse(string text, out string key)
    {
        key = null;
        if (text == null || !text.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        string rest = text.Substring(Prefix.Length);
        if (!IsKey(rest)) return false;
        key = rest;
        return true;
    }

    public static bool IsKey(string key)
    {
        return !string.IsNullOrEmpty(key) && key.Length <= MaxKey && key.IndexOf('|') < 0 && key.IndexOf('\t') < 0 && key.IndexOf('\n') < 0 && key.IndexOf('\r') < 0;
    }

    public static string Clean(string key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        string plain = key.Replace('|', '/').Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        return plain.Length > MaxKey ? plain.Substring(0, MaxKey) : plain;
    }
}

// The body each save was given, one "save<TAB>choice" per line, where a choice is "own" or "npc:<key>". Pure.
internal static class BodyChoices
{
    public const string Own = "own";
    private const string NpcPrefix = "npc:";

    public static string Npc(string key)
    {
        return NpcPrefix + NpcLookText.Clean(key);
    }

    public static bool NpcOf(string choice, out string key)
    {
        key = null;
        if (choice == null || !choice.StartsWith(NpcPrefix, StringComparison.Ordinal)) return false;
        string rest = choice.Substring(NpcPrefix.Length);
        if (!NpcLookText.IsKey(rest)) return false;
        key = rest;
        return true;
    }

    public static bool IsValid(string choice)
    {
        string key;
        return choice == Own || NpcOf(choice, out key);
    }

    public static Dictionary<string, string> Parse(string text)
    {
        Dictionary<string, string> all = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text)) return all;
        string[] lines = text.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string[] f = lines[i].Split('\t');
            if (f.Length != 2 || f[0].Length == 0 || !IsValid(f[1])) continue;
            all[f[0]] = f[1];
        }
        return all;
    }

    public static string Format(Dictionary<string, string> all)
    {
        StringBuilder b = new StringBuilder();
        foreach (KeyValuePair<string, string> pair in all)
        {
            if (pair.Key.IndexOf('\t') >= 0 || pair.Key.IndexOf('\n') >= 0 || !IsValid(pair.Value)) continue;
            b.Append(pair.Key).Append('\t').Append(pair.Value).Append('\n');
        }
        return b.ToString();
    }
}

internal sealed class NpcEntry
{
    public readonly string Key;
    public readonly string Name;
    public readonly string Job;

    public NpcEntry(string key, string name, string job)
    {
        Key = key ?? "";
        Name = name ?? "";
        Job = job ?? "";
    }
}

// The picker's list: matches on name or job, any case, sorted by name. Pure.
internal static class NpcList
{
    public static List<NpcEntry> Filter(IList<NpcEntry> all, string query)
    {
        string q = (query ?? "").Trim();
        List<NpcEntry> hits = new List<NpcEntry>();
        for (int i = 0; i < all.Count; i++)
        {
            NpcEntry e = all[i];
            if (q.Length == 0 || Has(e.Name, q) || Has(e.Job, q)) hits.Add(e);
        }
        hits.Sort((a, b) =>
        {
            int byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : string.CompareOrdinal(a.Key, b.Key);
        });
        return hits;
    }

    private static bool Has(string text, string q)
    {
        return text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
