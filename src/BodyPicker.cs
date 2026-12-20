using System;
using System.Collections.Generic;
using UnityEngine;

// The window for picking how the others see this player: their own character or one of the game's NPCs. Opens by
// itself the first time on a save (BodyPick), or from the "Change look" button in the pause menu. While it is open the
// game's controls are held so the mouse is free and the player does not walk.
internal static class BodyPicker
{
    private const int PageSize = 7;
    private static CoopMenu menu;
    private static UnityEngine.UI.RawImage picture;
    private static TMPro.TMP_Text caption, info, pageLabel;
    private static UnityEngine.UI.Button prev, next;
    private static readonly UnityEngine.UI.Button[] options = new UnityEngine.UI.Button[PageSize];
    private static int page;
    private static bool open;
    private static bool first;
    private static string selected;
    private static string query = "";
    private static string listedFor;
    private static List<NpcEntry> listed = new List<NpcEntry>();

    private static GameObject holder;
    private static GameController grabbedOn;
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
        page = 0;
        CoopUi.ClosePlayers();
        Grab();
    }

    public static void Close()
    {
        if (!open) return;
        open = false;
        if (menu != null) menu.Remove();
        menu = null;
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
        try
        {
            if (CoopUi.DeathOpen || Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
            if (grabbedOn != GameController.instance) Grab();
            if (menu == null || !menu.Alive) Build();
            menu.Fit();
            BodyPreview.Show(selected);
            picture.texture = BodyPreview.Picture;
            picture.enabled = picture.texture != null;
            info.text = picture.enabled ? "" : BodyPreview.Failed ? "Preview unavailable" : "Preparing preview...";
        }
        catch (Exception e)
        {
            CoopLog.Once("BodyPicker.Tick",e);
            Close();
        }
    }

    private static void Build()
    {
        menu = new CoopMenu("Co-op character",900,600);
        menu.Text("CHANGE LOOK",28,16,840,44,32,CoopMenu.Amber);
        menu.Text("Choose how other players see you in this save.",28,60,840,30,18,CoopMenu.Muted);
        menu.Action("My own character",28,104,444,40,() => Select(BodyChoices.Own));
        menu.Search(28,154,444,38,q => { query = q; page = 0; Refresh(); });
        for (int i=0;i<PageSize;i++)
        {
            int index = i;
            options[i] = menu.Action("",28,202+i*39,444,35,() => {
                var list = Listed();
                int n = page*PageSize+index;
                if (n<list.Count) Select(BodyChoices.Npc(list[n].Key));
            });
        }
        prev = menu.Action("Previous",28,484,132,35,() => { page--; Refresh(); });
        next = menu.Action("Next",340,484,132,35,() => { page++; Refresh(); });
        pageLabel = menu.Text("",166,484,168,35,16,CoopMenu.Muted);
        pageLabel.alignment = TMPro.TextAlignmentOptions.Center;
        picture = menu.Picture(516,104,344);
        info = menu.Text("",516,240,344,48,18,CoopMenu.Muted);
        info.alignment = TMPro.TextAlignmentOptions.Center;
        caption = menu.Text("",496,458,376,54,23,CoopMenu.Amber);
        caption.alignment = TMPro.TextAlignmentOptions.Center;
        menu.Action("Use this look",28,536,444,43,() => { BodyPick.Choose(selected); Close(); });
        menu.Action(first ? "Decide later" : "Cancel",496,536,376,43,Cancel);
        Refresh();
    }

    private static void Select(string choice)
    {
        selected = choice;
        Refresh();
    }

    private static void Refresh()
    {
        var list = Listed();
        int pages = Math.Max(1,(list.Count+PageSize-1)/PageSize);
        page = Math.Max(0,Math.Min(page,pages-1));
        caption.text = Describe(selected);
        pageLabel.text = list.Count == 0 ? "No matches" : (page+1)+" / "+pages;
        prev.interactable = page > 0;
        next.interactable = page+1 < pages;
        for (int i=0;i<PageSize;i++)
        {
            int n = page*PageSize+i;
            options[i].gameObject.SetActive(n<list.Count);
            if (n>=list.Count) continue;
            NpcEntry entry = list[n];
            var label = options[i].GetComponentInChildren<TMPro.TMP_Text>();
            label.text = entry.Name + (entry.Job.Length>0 ? "  -  "+entry.Job : "");
            label.color = selected == BodyChoices.Npc(entry.Key) ? CoopMenu.Amber : Color.white;
        }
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
}
