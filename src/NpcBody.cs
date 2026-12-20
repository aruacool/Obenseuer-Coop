using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

// The game's NPCs as bodies a player can wear: the list for the picker, and dressing a puppet as one.
internal static class NpcBody
{
    private const string Folder = "Characters";
    private static List<NpcEntry> cached;

    public static List<NpcEntry> All()
    {
        if (cached != null && cached.Count > 0) return cached;
        List<NpcEntry> list = new List<NpcEntry>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (Character c in Characters())
        {
            if (!Wearable(c) || !NpcLookText.IsKey(c.name) || !seen.Add(c.name)) continue;
            string name = ((c.Name ?? "") + " " + (c.LastName ?? "")).Trim();
            list.Add(new NpcEntry(c.name, name.Length > 0 ? name : c.name, c.Job));
        }
        cached = list;
        CoopLog.Log.Info("coop: bodies: " + list.Count + " NPC bodies can be picked");
        return list;
    }

    public static Character Find(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        foreach (Character c in Characters())
        {
            if (c != null && c.name == key) return c;
        }
        return null;
    }

    public static string NameOf(string key)
    {
        List<NpcEntry> all = All();
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Key == key) return all[i].Name;
        }
        return key;
    }

    // Dresses a puppet as the NPC. The game writes a body back into the character it loads, so the puppet gets a
    // copy, never the NPC itself. worn is the copy the puppet had before; it is replaced and destroyed.
    public static bool Apply(Appearance ap, string key, ref Character worn)
    {
        Character npc = Find(key);
        if (ap == null || npc == null || SaveData.Busy) return false;
        Character copy = UnityEngine.Object.Instantiate(npc);
        copy.name = npc.name + " (coop body)";
        Character old = worn;
        ap.createdCharacter = copy;
        try
        {
            ap.LoadCharacter();
        }
        catch
        {
            UnityEngine.Object.Destroy(copy);
            throw;
        }
        worn = copy;
        if (old != null && old != copy) UnityEngine.Object.Destroy(old);
        return true;
    }

    private static IEnumerable<Character> Characters()
    {
        List<Character> db = CharacterDatabase.Characters;
        if (db != null && db.Count > 0) return db;
        Character[] loaded = Resources.LoadAll<Character>(Folder);
        return loaded ?? new Character[0];
    }

    // Only NPCs made from the game's body system: they have a head to wear.
    private static bool Wearable(Character c)
    {
        return c != null && c.Head != null;
    }
}
