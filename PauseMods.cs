using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// The framework's Mods window opens from the Esc menu, by a copy of the game's own Options button, instead of from a
// tab in the Tab menu. The framework itself is left as it is: its tab is just never built (ModMenu.Update builds it
// through ModMenuTab.Build whenever the Tab menu has no Mods tab yet).
internal static class PauseMods
{
    private const string ButtonName = "Coop Mods";
    private const string Label = "Mods";
    private const string After = "Options";
    // Pause Menu/Hide/Pause Menu/Menu/Main holds the Esc menu's buttons in a grid.
    private const string Grid = "Main";
    private static MethodInfo open;
    private static bool ready;
    private static bool tabKept;
    private static PauseMenu doneFor;
    private static PauseMenu failedFor;

    internal static bool Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".pausemods");
        try
        {
            Type window = AccessTools.TypeByName("ObenseuerCore.ModMenuWindow");
            Type tab = AccessTools.TypeByName("ObenseuerCore.ModMenuTab");
            MethodInfo build = tab == null ? null : AccessTools.Method(tab, "Build");
            open = window == null ? null : AccessTools.Method(window, "Open", Type.EmptyTypes);
            // Without a way to open the window here, the framework keeps its tab.
            if (open == null || build == null) return false;
            harmony.Patch(build, prefix: new HarmonyMethod(typeof(PauseMods), "NoTab"));
            ready = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("PauseMods.Install", e);
            return false;
        }
    }

    public static bool NoTab()
    {
        if (!tabKept)
        {
            tabKept = true;
            CoopLog.Log.Info("coop: the framework's Mods tab is kept out of the Tab menu, Mods is in the Esc menu");
        }
        return false;
    }

    internal static void Tick()
    {
        if (!ready) return;
        PauseMenu pause = PauseMenu.instance;
        if (pause == null || pause == doneFor || pause == failedFor) return;
        try
        {
            UnityEngine.UI.Button template = null;
            foreach (UnityEngine.UI.Button b in pause.GetComponentsInChildren<UnityEngine.UI.Button>(true))
            {
                Transform parent = b.transform.parent;
                if (parent == null || parent.name != Grid) continue;
                if (b.name == ButtonName)
                {
                    doneFor = pause;
                    return;
                }
                if (b.name == After) template = b;
            }
            if (template == null)
            {
                failedFor = pause;
                CoopLog.Log.Error("coop: the Esc menu has no " + Grid + "/" + After + " button, the Mods button is not added");
                return;
            }
            UnityEngine.UI.Button button = MainMenuButton.CloneButton(template, template.transform.parent, ButtonName, Label, Open);
            if (button == null)
            {
                failedFor = pause;
                return;
            }
            button.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
            doneFor = pause;
            CoopLog.Log.Info("coop: the Mods button was added to the Esc menu under " + After);
        }
        catch (Exception e)
        {
            failedFor = pause;
            CoopLog.Once("PauseMods.Tick", e);
        }
    }

    private static void Open()
    {
        try
        {
            CoopLog.Log.Info("coop: Mods opened from the Esc menu");
            open.Invoke(null, null);
        }
        catch (Exception e)
        {
            CoopLog.Once("PauseMods.Open", e);
        }
    }
}
