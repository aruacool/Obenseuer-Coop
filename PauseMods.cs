using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// The framework's Mods window opens from the Esc menu, by a copy of the game's own Options button, instead of from a
// tab in the Tab menu. The framework itself is left as it is: its tab is just never built.
internal static class PauseMods
{
    private const string ButtonName = "Coop Mods";
    private const string Label = "Mods";
    private const string After = "Options";
    private static readonly FieldInfo ResumeField = AccessTools.Field(typeof(PauseMenu), "resumeMenuButton");
    private static MethodInfo open;
    private static bool ready;

    internal static bool Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".pausemods");
        try
        {
            Type window = AccessTools.TypeByName("ObenseuerCore.ModMenuWindow");
            MethodInfo tick = AccessTools.Method(AccessTools.TypeByName("ObenseuerCore.ModMenuTab"), "Tick");
            open = window == null ? null : AccessTools.Method(window, "Open", Type.EmptyTypes);
            // Without a way to open the window here, the framework keeps its tab.
            if (open == null || tick == null || ResumeField == null) return false;
            harmony.Patch(tick, prefix: new HarmonyMethod(typeof(PauseMods), "NoTab"));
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
        return false;
    }

    internal static void Tick()
    {
        if (!ready) return;
        PauseMenu pause = PauseMenu.instance;
        if (pause == null || !pause.PauseIsActive()) return;
        try
        {
            GameObject resume = ResumeField.GetValue(pause) as GameObject;
            Transform grid = resume == null ? null : resume.transform.parent;
            if (grid == null || grid.Find(ButtonName) != null) return;
            Transform options = grid.Find(After);
            UnityEngine.UI.Button template = options == null ? null : options.GetComponent<UnityEngine.UI.Button>();
            if (template == null)
            {
                CoopLog.Once("PauseMods.template", "coop: the Esc menu has no Options button, the Mods button is not added");
                return;
            }
            UnityEngine.UI.Button button = MainMenuButton.CloneButton(template, grid, ButtonName, Label, Open);
            if (button == null) return;
            button.transform.SetSiblingIndex(options.GetSiblingIndex() + 1);
            CoopLog.Log.Info("coop: the Mods button was added to the Esc menu");
        }
        catch (Exception e)
        {
            CoopLog.Once("PauseMods.Tick", e);
        }
    }

    private static void Open()
    {
        try
        {
            open.Invoke(null, null);
        }
        catch (Exception e)
        {
            CoopLog.Once("PauseMods.Open", e);
        }
    }
}
