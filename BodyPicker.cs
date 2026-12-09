using System;
using System.Collections.Generic;
using UnityEngine;

// The window for picking how the others see this player: their own character or one of the game's NPCs. Opens by
// itself the first time on a save (BodyPick), or from the "Change look" button in the pause menu. While it is open the
// game's controls are held so the mouse is free and the player does not walk.
internal static class BodyPicker
{
    private const float Width = 840f;
    private const float PreviewWidth = 300f;
    private const float Height = 600f;
    private const string SearchName = "CoopBodySearch";
    private static bool open;
    private static bool first;
    private static string selected;
    private static string query = "";
    private static string listedFor;
    private static List<NpcEntry> listed = new List<NpcEntry>();
    private static Vector2 scroll;
    private static GameObject holder;
    private static GameController grabbedOn;
    private static GUIStyle box;
    private static GUIStyle label;
    private static GUIStyle small;
    private static GUIStyle button;
    private static GUIStyle row;
    private static GUIStyle rowOn;
    private static GUIStyle field;

    public static bool IsOpen
    {
        get { return open; }
    }

    // firstTime: opened by itself on a save with no choice yet (closing it means "ask me later").
    public static void Show(bool firstTime)
    {
        if (!BodyPick.CanChoose) return;
        open = true;
        first = firstTime;
        selected = BodyPick.Current ?? BodyChoices.Own;
        query = "";
        listedFor = null;
        scroll = Vector2.zero;
        Grab();
    }

    public static void Close()
    {
        if (!open) return;
        open = false;
        Release();
    }

    public static void Reset()
    {
        Close();
    }

    public static void Tick()
    {
        if (!open) return;
        if (!BodyPick.CanChoose)
        {
            Close();
            return;
        }
        if (grabbedOn != GameController.instance) Grab();
    }

    public static void Draw()
    {
        if (!open) return;
        try
        {
            Styles();
            Event e = Event.current;
            if (e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                Cancel();
                e.Use();
                return;
            }
            Rect r = new Rect((Screen.width - Width) / 2f, (Screen.height - Height) / 2f, Width, Height);
            Color old = GUI.color;
            GUI.color = new Color(0.08f, 0.07f, 0.06f, 0.95f);
            GUI.Box(r, GUIContent.none, box);
            GUI.color = old;
            BodyPreview.Show(selected);
            DrawPreview(new Rect(r.xMax - PreviewWidth - 18f, r.y + 60f, PreviewWidth, r.height - 80f));
            GUILayout.BeginArea(new Rect(r.x + 18, r.y + 14, r.width - 54 - PreviewWidth, r.height - 28));
            GUILayout.Label("<size=22><b>How the others see you</b></size>", label);
            GUILayout.Label(first
                ? "Pick a body for this save. Your friends see you as it; your own view does not change. You can change it later from the pause menu (Change look)."
                : "Pick a body for this save. Your friends see you as it; your own view does not change.", small);
            GUILayout.Space(6f);
            if (GUILayout.Button("My own character", selected == BodyChoices.Own ? rowOn : row)) selected = BodyChoices.Own;
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Search", label, GUILayout.Width(64f));
            GUI.SetNextControlName(SearchName);
            query = GUILayout.TextField(query ?? "", 40, field);
            GUILayout.EndHorizontal();
            List<NpcEntry> list = Listed();
            GUILayout.Label(list.Count + " NPC bod" + (list.Count == 1 ? "y" : "ies"), small);
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            for (int i = 0; i < list.Count; i++)
            {
                NpcEntry entry = list[i];
                string choice = BodyChoices.Npc(entry.Key);
                string text = entry.Job.Length > 0 ? entry.Name + "  -  " + entry.Job : entry.Name;
                if (GUILayout.Button(text, selected == choice ? rowOn : row)) selected = choice;
            }
            if (list.Count == 0) GUILayout.Label("No NPC matches that.", small);
            GUILayout.EndScrollView();
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Use " + Describe(selected), button))
            {
                BodyPick.Choose(selected);
                Close();
            }
            if (GUILayout.Button(first ? "Decide later" : "Cancel", button, GUILayout.Width(150f))) Cancel();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPicker.Draw", e);
        }
    }

    private static void DrawPreview(Rect r)
    {
        GUI.Label(new Rect(r.x, r.y - 26f, r.width, 24f), "What the others see", small);
        Texture picture = BodyPreview.Picture;
        float side = Mathf.Min(r.width, r.height);
        Rect pic = new Rect(r.x, r.y, r.width, side);
        if (picture != null) GUI.DrawTexture(pic, picture, ScaleMode.ScaleAndCrop);
        else
        {
            GUI.Box(pic, GUIContent.none);
            GUI.Label(new Rect(pic.x + 12f, pic.y + pic.height / 2f - 12f, pic.width - 24f, 48f), BodyPreview.Failed ? "No preview here, the pick still works." : "Dressing the preview...", small);
        }
        GUI.Label(new Rect(r.x, pic.yMax + 6f, r.width, 40f), Describe(selected), label);
    }

    private static void Cancel()
    {
        if (first) BodyPick.Later();
        Close();
    }

    private static string Describe(string choice)
    {
        string key;
        if (!BodyChoices.NpcOf(choice, out key)) return "my own character";
        string name = NpcBody.NameOf(key);
        return name.Length > 28 ? name.Substring(0, 28) + "..." : name;
    }

    private static List<NpcEntry> Listed()
    {
        string q = query ?? "";
        if (listedFor == q) return listed;
        listedFor = q;
        listed = NpcList.Filter(NpcBody.All(), q);
        return listed;
    }

    private static void Grab()
    {
        try
        {
            GameController game = GameController.instance;
            if (game == null) return;
            if (grabbedOn != null && grabbedOn != game) grabbedOn = null;
            if (holder == null)
            {
                holder = new GameObject("CoopBodyPicker");
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            if (grabbedOn == game) return;
            grabbedOn = game;
            game.ControlsDisabled(holder, true);
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPicker.Grab", e);
        }
    }

    private static void Release()
    {
        GameController game = grabbedOn;
        grabbedOn = null;
        try
        {
            if (game == null || holder == null || GameController.instance != game) return;
            game.ControlsEnabled(holder);
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPicker.Release", e);
        }
    }

    private static void Styles()
    {
        if (box != null) return;
        box = new GUIStyle(GUI.skin.box);
        box.normal.background = Texture2D.whiteTexture;
        label = new GUIStyle(GUI.skin.label);
        label.fontSize = 15;
        label.richText = true;
        label.wordWrap = true;
        label.normal.textColor = new Color(0.93f, 0.88f, 0.76f);
        small = new GUIStyle(label);
        small.fontSize = 13;
        small.normal.textColor = new Color(0.75f, 0.71f, 0.62f);
        button = new GUIStyle(GUI.skin.button);
        button.fontSize = 16;
        button.fixedHeight = 36f;
        row = new GUIStyle(GUI.skin.button);
        row.fontSize = 14;
        row.alignment = TextAnchor.MiddleLeft;
        row.fixedHeight = 28f;
        rowOn = new GUIStyle(row);
        rowOn.normal.textColor = new Color(1f, 0.85f, 0.4f);
        rowOn.hover.textColor = rowOn.normal.textColor;
        rowOn.fontStyle = FontStyle.Bold;
        field = new GUIStyle(GUI.skin.textField);
        field.fontSize = 15;
        field.fixedHeight = 26f;
    }
}
