using System;
using System.Collections.Generic;
using System.Globalization;

// Notes and recipes are shared between everyone in the lobby: whoever gets one tells the others, who add it to
// their own note journal or to the shared recipe book. Pure: no Unity types, so the tests compile it as it is.
internal sealed class JournalMsg
{
    public string Kind;
    public string Path;
    public int RecipeId;
    public bool Learned;
}

internal static class JournalWire
{
    public const string Channel = "journal";
    public const string KindNote = "N";
    public const string KindRecipe = "R";
    public const int MaxPath = 256;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Null when the path cannot travel; the note then stays with the player who got it.
    public static string Note(string path)
    {
        return PathOk(path) ? KindNote + "|" + path : null;
    }

    public static string Recipe(int id, bool learned)
    {
        return KindRecipe + "|" + id.ToString(Inv) + "|" + (learned ? "1" : "0");
    }

    public static bool TryParse(string text, out JournalMsg msg)
    {
        msg = null;
        if (string.IsNullOrEmpty(text)) return false;
        int bar = text.IndexOf('|');
        if (bar < 0) return false;
        string kind = text.Substring(0, bar);
        string rest = text.Substring(bar + 1);
        JournalMsg m = new JournalMsg();
        m.Kind = kind;
        if (kind == KindNote)
        {
            if (!PathOk(rest)) return false;
            m.Path = rest;
        }
        else if (kind == KindRecipe)
        {
            string[] f = rest.Split('|');
            if (f.Length != 2) return false;
            if (!int.TryParse(f[0], NumberStyles.None, Inv, out m.RecipeId)) return false;
            if (f[1] != "0" && f[1] != "1") return false;
            m.Learned = f[1] == "1";
        }
        else return false;
        msg = m;
        return true;
    }

    private static bool PathOk(string path)
    {
        return !string.IsNullOrEmpty(path) && path.Length <= MaxPath && path.IndexOfAny(new[] { '|', '\r', '\n' }) < 0;
    }
}

// Keys seen in the last few seconds, so one pickup is sent once even if the game adds the same note twice.
internal sealed class RecentKeys
{
    private readonly float window;
    private readonly int cap;
    private readonly Dictionary<string, float> seen = new Dictionary<string, float>(StringComparer.Ordinal);

    public RecentKeys(float window, int cap)
    {
        this.window = window;
        this.cap = cap;
    }

    public int Count
    {
        get { return seen.Count; }
    }

    // True when the key was already seen inside the window; either way it is remembered as seen now.
    public bool Seen(string key, float now)
    {
        float at;
        bool recent = seen.TryGetValue(key, out at) && now - at < window;
        if (!seen.ContainsKey(key) && seen.Count >= cap) Prune(now);
        seen[key] = now;
        return recent;
    }

    private void Prune(float now)
    {
        List<string> old = new List<string>();
        string oldest = null;
        float oldestAt = float.MaxValue;
        foreach (KeyValuePair<string, float> pair in seen)
        {
            if (now - pair.Value >= window) old.Add(pair.Key);
            if (pair.Value < oldestAt)
            {
                oldestAt = pair.Value;
                oldest = pair.Key;
            }
        }
        if (old.Count == 0 && oldest != null) old.Add(oldest);
        for (int i = 0; i < old.Count; i++) seen.Remove(old[i]);
    }
}
