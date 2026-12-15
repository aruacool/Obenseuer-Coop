using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

// The ESC menu first closes every open station screen. The game asks each screen for its station with a plain null
// check, which a removed station passes, so the close threw and the menu never opened until the next area load. A
// screen whose station is gone is now closed without asking that station.
internal static class DeadPanels
{
    internal static readonly string[][] Screens =
    {
        new[] { "SelectionButtonPanel", "activeButton" },
        new[] { "ManufacturingProcessPanel", "ActiveManu" },
        new[] { "ManufacturingPanel", "ActiveManu" },
        new[] { "GrowingPanel", "ActiveManu" },
        new[] { "GeneratorPanel", "ActiveManu" },
        new[] { "PutItemSelectionPanel", "ActiveManu" },
        new[] { "TradePanel", "activeTrade" },
        new[] { "PhoneUI", "currentPhone" }
    };
    private static readonly Dictionary<Type, FieldInfo> stations = new Dictionary<Type, FieldInfo>();

    public static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".deadpanels");
        List<string> missing = new List<string>();
        for (int i = 0; i < Screens.Length; i++)
        {
            try
            {
                Type type = typeof(GeneratorPanel).Assembly.GetType(Screens[i][0]);
                FieldInfo field = type == null ? null : AccessTools.Field(type, Screens[i][1]);
                MethodInfo exit = type == null ? null : AccessTools.Method(type, "ForceExit", Type.EmptyTypes);
                if (field == null || exit == null)
                {
                    missing.Add(Screens[i][0]);
                    continue;
                }
                stations[type] = field;
                harmony.Patch(exit, prefix: new HarmonyMethod(typeof(DeadPanels), "ExitPrefix"));
            }
            catch (Exception e)
            {
                missing.Add(Screens[i][0]);
                CoopLog.Once("DeadPanels.Install." + Screens[i][0], e);
            }
        }
        CoopLog.Log.Info("coop: station screens guarded: " + stations.Count + (missing.Count == 0 ? "" : ", not found: " + string.Join(", ", missing.ToArray())));
    }

    public static void ExitPrefix(object __instance)
    {
        try
        {
            FieldInfo field;
            if (__instance == null || !stations.TryGetValue(__instance.GetType(), out field)) return;
            object raw = field.GetValue(__instance);
            UnityEngine.Object station = raw as UnityEngine.Object;
            if (raw == null || ReferenceEquals(station, null) || station != null) return;
            field.SetValue(__instance, null);
            GameController game = GameController.instance;
            if (game != null) FreeControls(game);
            CoopLog.Log.Info("coop: the station behind " + __instance.GetType().Name + " no longer exists, its screen was closed without it");
        }
        catch (Exception e)
        {
            CoopLog.Once("DeadPanels.Exit", e);
        }
    }

    // A removed station can no longer hand back the controls it took.
    private static readonly string[] Holds = { "disabledList", "disabledKeysList", "disabledWritelockList", "disabledCursorList", "disabledInventoryList" };

    private static void FreeControls(GameController game)
    {
        List<UnityEngine.GameObject> gone = new List<UnityEngine.GameObject>();
        for (int i = 0; i < Holds.Length; i++)
        {
            FieldInfo field = AccessTools.Field(typeof(GameController), Holds[i]);
            List<UnityEngine.GameObject> list = field == null ? null : field.GetValue(game) as List<UnityEngine.GameObject>;
            if (list == null) continue;
            foreach (UnityEngine.GameObject holder in list) if (!ReferenceEquals(holder, null) && holder == null && !gone.Contains(holder)) gone.Add(holder);
        }
        foreach (UnityEngine.GameObject holder in gone)
        {
            game.ControlsEnabled(holder);
            game.EnableInventory(holder);
        }
    }
}
