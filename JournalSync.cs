using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// Notes and recipes are shared by everyone in the lobby (see JournalWire). A note anyone gets goes into every
// player's own journal; a recipe anyone gets goes into the recipe book, which lives in the host's world save.
internal static class JournalSync
{
    private const float SendWindow = 5f;
    private const int MaxWaiting = 32;
    private static readonly FieldInfo PathField = AccessTools.Field(typeof(SavableScriptableObject), "addressableAssetPath");
    private static readonly MethodInfo LoadPath = AccessTools.Method(typeof(SavableScriptableObject), "LoadFromPath");
    private static readonly RecentKeys sent = new RecentKeys(SendWindow, 64);
    private static readonly List<JournalMsg> waiting = new List<JournalMsg>();
    private static readonly Dictionary<string, NoteInfo> notes = new Dictionary<string, NoteInfo>(StringComparer.Ordinal);
    private static bool installed;
    private static bool applying;

    public static bool Install()
    {
        if (installed) return true;
        if (PathField == null || LoadPath == null)
        {
            CoopLog.Log.Error("coop: the note asset path was not found, notes and recipes stay with the player who got them");
            return false;
        }
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".journal");
        try
        {
            MethodBase note = AccessTools.Method(typeof(NoteController), "AddNote", new[] { typeof(NoteInfo), typeof(bool) });
            MethodBase recipe = AccessTools.Method(typeof(RecipeController), "AddRecipe", new[] { typeof(Recipe), typeof(bool), typeof(bool) });
            if (note == null) throw new MissingMethodException("NoteController", "AddNote");
            if (recipe == null) throw new MissingMethodException("RecipeController", "AddRecipe");
            harmony.Patch(note, postfix: new HarmonyMethod(typeof(JournalSync), "NotePostfix"));
            harmony.Patch(recipe, postfix: new HarmonyMethod(typeof(JournalSync), "RecipePostfix"));
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("JournalSync.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    public static void NotePostfix(NoteInfo note)
    {
        try
        {
            if (!Sharing() || note == null) return;
            string path = PathField.GetValue(note) as string;
            string text = JournalWire.Note(path);
            if (text == null)
            {
                CoopLog.Once("JournalSync.notePath", "coop: a note has no asset path, it stays with the player who got it (" + note.name + ")");
                return;
            }
            if (sent.Seen(text, Time.unscaledTime)) return;
            SendAll(text);
            Saved();
        }
        catch (Exception e)
        {
            CoopLog.Once("JournalSync.Note", e);
        }
    }

    public static void RecipePostfix(Recipe recipe, bool learned, bool __result)
    {
        try
        {
            if (!__result || !Sharing() || recipe == null) return;
            string text = JournalWire.Recipe(recipe.ID, learned);
            if (sent.Seen(text, Time.unscaledTime)) return;
            SendAll(text);
            Saved();
        }
        catch (Exception e)
        {
            CoopLog.Once("JournalSync.Recipe", e);
        }
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.IsInLobby || !Session.Peers.Contains(from)) return;
            JournalMsg m;
            if (!JournalWire.TryParse(text, out m))
            {
                CoopLog.Once("JournalSync.bad", "coop: dropped an invalid note or recipe message from " + from);
                return;
            }
            if (Apply(m)) return;
            if (waiting.Count >= MaxWaiting) waiting.RemoveAt(0);
            waiting.Add(m);
        }
        catch (Exception e)
        {
            CoopLog.Once("JournalSync.Handle", e);
        }
    }

    // Notes and recipes that arrived during a load are added once the game is back.
    public static void Tick()
    {
        if (waiting.Count == 0 || Busy()) return;
        List<JournalMsg> now = new List<JournalMsg>(waiting);
        waiting.Clear();
        for (int i = 0; i < now.Count; i++)
        {
            if (!Apply(now[i])) CoopLog.Log.Info("coop: a shared " + (now[i].Kind == JournalWire.KindNote ? "note " + now[i].Path : "recipe " + now[i].RecipeId) + " could not be added and was dropped");
        }
    }

    public static void Reset()
    {
        waiting.Clear();
    }

    private static bool Apply(JournalMsg m)
    {
        if (Busy()) return false;
        if (m.Kind == JournalWire.KindNote) return ApplyNote(m.Path);
        return ApplyRecipe(m.RecipeId, m.Learned);
    }

    private static bool ApplyNote(string path)
    {
        if (NoteController.instance == null) return false;
        NoteInfo note = NoteOf(path);
        if (note == null)
        {
            CoopLog.Once("JournalSync.noNote." + path, "coop: the shared note " + path + " is not in this game, it was skipped");
            return true;
        }
        applying = true;
        try
        {
            NoteController.instance.AddNote(note, true);
        }
        finally
        {
            applying = false;
        }
        Saved();
        return true;
    }

    private static bool ApplyRecipe(int id, bool learned)
    {
        if (RecipeController.instance == null || RecipeDatabase.instance == null) return false;
        Recipe recipe = RecipeDatabase.instance.FetchRecipesById(id);
        if (recipe == null)
        {
            CoopLog.Once("JournalSync.noRecipe." + id, "coop: the shared recipe " + id + " is not in this game, it was skipped");
            return true;
        }
        applying = true;
        try
        {
            RecipeController.instance.AddRecipe(recipe, learned, true);
        }
        finally
        {
            applying = false;
        }
        return true;
    }

    private static NoteInfo NoteOf(string path)
    {
        NoteInfo note;
        if (notes.TryGetValue(path, out note) && note != null) return note;
        foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(typeof(NoteInfo)))
        {
            NoteInfo info = found as NoteInfo;
            if (info != null && PathField.GetValue(info) as string == path)
            {
                notes[path] = info;
                return info;
            }
        }
        NoteInfo probe = ScriptableObject.CreateInstance<NoteInfo>();
        try
        {
            PathField.SetValue(probe, path);
            note = LoadPath.Invoke(probe, null) as NoteInfo;
        }
        finally
        {
            UnityEngine.Object.Destroy(probe);
        }
        if (note != null) notes[path] = note;
        return note;
    }

    private static bool Sharing()
    {
        return !applying && Session.IsInLobby && Session.LocalInWorld && !Busy();
    }

    private static bool Busy()
    {
        return SaveData.Busy || SaveController.Loading;
    }

    private static void Saved()
    {
        if (Session.IsGuest) GuestProfile.AfterTransfer();
    }

    private static void SendAll(string text)
    {
        List<ulong> peers = Session.Peers;
        for (int i = 0; i < peers.Count; i++) Session.Send(peers[i], JournalWire.Channel, text, true);
    }
}
