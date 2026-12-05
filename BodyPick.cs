using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using ObenseuerCore;
using UnityEngine;

// The body this player shows the others on each save: their own character or one of the game's NPCs. The choice is
// kept per save in BepInEx/config, and the picker opens by itself the first time the player is in co-op on a save
// with no choice yet (a guest in the host's world; the host once a guest is in its lobby).
internal static class BodyPick
{
    private const string StoreName = "obenseuer.coop.bodies.txt";
    private const float SettleSeconds = 3f;
    private static Dictionary<string, string> choices;
    private static readonly HashSet<string> asked = new HashSet<string>(StringComparer.Ordinal);
    private static float readySince = -1f;

    // The NPC this player wears on the save being played, or null for their own character (or no choice yet).
    public static string WornNpc
    {
        get
        {
            try
            {
                string save = SaveKey();
                if (save == null) return null;
                string choice;
                string key;
                if (!Choices().TryGetValue(save, out choice) || !BodyChoices.NpcOf(choice, out key)) return null;
                return NpcBody.Find(key) == null ? null : key;
            }
            catch (Exception e)
            {
                CoopLog.Once("BodyPick.WornNpc", e);
                return null;
            }
        }
    }

    // The current choice for this save ("own", "npc:<key>"), or null when none was made yet.
    public static string Current
    {
        get
        {
            string save = SaveKey();
            string choice;
            return save != null && Choices().TryGetValue(save, out choice) ? choice : null;
        }
    }

    public static bool CanChoose
    {
        get { return SaveKey() != null; }
    }

    public static void Choose(string choice)
    {
        string save = SaveKey();
        if (save == null || !BodyChoices.IsValid(choice)) return;
        Choices()[save] = choice;
        asked.Add(save);
        Write();
        string key;
        CoopLog.Log.Info("coop: bodies: this save now shows " + (BodyChoices.NpcOf(choice, out key) ? "the NPC " + key : "your own character"));
        AppearanceSync.Resend();
    }

    // Closed without choosing: not asked again on this save until the game restarts.
    public static void Later()
    {
        string save = SaveKey();
        if (save != null) asked.Add(save);
    }

    public static void Tick()
    {
        try
        {
            if (BodyPicker.IsOpen || !Ready())
            {
                readySince = -1f;
                return;
            }
            string save = SaveKey();
            if (save == null || asked.Contains(save) || Choices().ContainsKey(save))
            {
                readySince = -1f;
                return;
            }
            float now = Time.unscaledTime;
            if (readySince < 0f) readySince = now;
            if (now - readySince < SettleSeconds) return;
            readySince = -1f;
            asked.Add(save);
            CoopLog.Log.Info("coop: bodies: first time in co-op on this save, the body picker opens");
            BodyPicker.Show(true);
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPick.Tick", e);
        }
    }

    public static void Reset()
    {
        readySince = -1f;
    }

    // In the world with a player to look at, nothing else on screen asking for an answer.
    private static bool Ready()
    {
        if (!Session.IsInLobby || GameRefs.LocalPlayer == null || MainMenu.Instance != null || CoopUi.DeathOpen || SaveData.Busy) return false;
        if (Session.IsGuest) return GuestSession.InHostWorld && GuestSession.Loaded;
        return Session.IsHost && Session.Peers.Count > 0;
    }

    // Which save is being played: the host's world as a guest, or the host's own save slot.
    private static string SaveKey()
    {
        if (!Session.IsInLobby) return null;
        if (Session.IsGuest)
        {
            if (!GuestSession.InHostWorld) return null;
            string world = GuestSession.WorldId;
            return string.IsNullOrEmpty(world) ? null : "guest:" + Session.HostId + ":" + world;
        }
        if (!Session.IsHost) return null;
        string id = Session.WorldIdFor(Session.WorldSlot);
        return string.IsNullOrEmpty(id) ? null : "host:" + id;
    }

    private static Dictionary<string, string> Choices()
    {
        if (choices != null) return choices;
        choices = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            string path = StorePath();
            if (path != null && File.Exists(path)) choices = BodyChoices.Parse(File.ReadAllText(path));
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPick.Read", e);
        }
        return choices;
    }

    private static void Write()
    {
        try
        {
            string path = StorePath();
            if (path == null) return;
            string temp = path + ".tmp";
            File.WriteAllText(temp, BodyChoices.Format(Choices()));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPick.Write", e);
        }
    }

    private static string StorePath()
    {
        string folder = Paths.ConfigPath;
        return string.IsNullOrEmpty(folder) ? null : Path.Combine(folder, StoreName);
    }
}
