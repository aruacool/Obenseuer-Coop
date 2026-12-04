using System.Collections.Generic;
using System.Text;

// Everyone has to be on the starter's map before a group talk is asked for. Pure.
internal static class GroupTalkGate
{
    public static string Missing(string starterArea, IList<KeyValuePair<string, string>> nameAndArea)
    {
        StringBuilder away = null;
        for (int i = 0; i < nameAndArea.Count; i++)
        {
            string area = nameAndArea[i].Value;
            if (area != null && area == starterArea) continue;
            if (away == null) away = new StringBuilder();
            else away.Append(", ");
            away.Append(nameAndArea[i].Key).Append(" (").Append(area ?? "somewhere else").Append(')');
        }
        if (away == null) return null;
        return "Everyone needs to be in " + (starterArea ?? "the same place") + ". Missing: " + away;
    }
}
