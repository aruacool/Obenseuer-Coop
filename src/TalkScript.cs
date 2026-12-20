using System.Collections.Generic;
using System.Text.RegularExpressions;

// What a dialogue line's script sets: Variable["Name"] = ... and Actor["Name"].Field = ... (Field is null for a variable).
internal static class TalkScript
{
    private const int MaxTargets = 64;
    private static readonly Regex Assign = new Regex(@"\b(?:(Variable)\s*\[\s*""([^""]+)""\s*\]|(Actor|Item|Quest|Location)\s*\[\s*""([^""]+)""\s*\]\s*\.\s*(\w+))\s*=(?!=)", RegexOptions.CultureInvariant);

    internal struct Target
    {
        public string Table, Name, Field;
    }

    internal static List<Target> Targets(string script)
    {
        List<Target> found = new List<Target>();
        if (string.IsNullOrEmpty(script) || script.IndexOf('=') < 0) return found;
        foreach (Match m in Assign.Matches(script))
        {
            Target t = new Target();
            bool variable = m.Groups[1].Success;
            t.Table = m.Groups[variable ? 1 : 3].Value;
            t.Name = m.Groups[variable ? 2 : 4].Value;
            t.Field = variable ? null : m.Groups[5].Value;
            if (!found.Contains(t)) found.Add(t);
            if (found.Count >= MaxTargets) break;
        }
        return found;
    }
}
