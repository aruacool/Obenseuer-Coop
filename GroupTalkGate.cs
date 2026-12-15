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

// A talk this player was offered to watch. Pressing that NPC means "I want in", also after the invite was declined
// or ran out, so this player never gets a second talk with the same NPC next to the running one. Pure.
internal sealed class WatchOffer
{
    private int id;
    private string npc;

    public void Note(int offered, string npcKey)
    {
        id = offered;
        npc = npcKey;
    }

    public void Over(int ended)
    {
        if (id == ended) Clear();
    }

    public void Clear()
    {
        id = 0;
        npc = null;
    }

    // The talk to join when this NPC is pressed, or 0.
    public int For(string pressed)
    {
        return id != 0 && !string.IsNullOrEmpty(pressed) && pressed == npc ? id : 0;
    }
}
