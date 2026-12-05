using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// The look message for a player who picked an NPC body: "NPC|<character id>". Pure.
internal static class NpcLookText
{
    private const string Prefix = "NPC|";

    public static string Text(int id)
    {
        return Prefix + id.ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string text, out int id)
    {
        id = -1;
        if (text == null || !text.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        return int.TryParse(text.Substring(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }
}

// The body each save was given, one "key<TAB>choice" per line, where a choice is "own" or "npc:<id>". Pure.
internal static class BodyChoices
{
    public const string Own = "own";
    private const string NpcPrefix = "npc:";

    public static string Npc(int id)
    {
        return NpcPrefix + id.ToString(CultureInfo.InvariantCulture);
    }

    public static bool NpcOf(string choice, out int id)
    {
        id = -1;
        if (choice == null || !choice.StartsWith(NpcPrefix, StringComparison.Ordinal)) return false;
        return int.TryParse(choice.Substring(NpcPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    public static bool IsValid(string choice)
    {
        int id;
        return choice == Own || NpcOf(choice, out id);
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
    public readonly int Id;
    public readonly string Name;
    public readonly string Job;

    public NpcEntry(int id, string name, string job)
    {
        Id = id;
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
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        });
        return hits;
    }

    private static bool Has(string text, string q)
    {
        return text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
