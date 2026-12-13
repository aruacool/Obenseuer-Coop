using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Crafting in co-op takes about 10 real seconds, the way waiting for it does alone, and never moves the shared clock.
// Alone, a hand-worked station (manufacturing.RequirePlayer, e.g. the sawbuck) speeds the clock so its craft passes in
// 10 s, and any other machine finishes when you wait or sleep it out. Co-op never speeds the clock for crafting, so a
// craft took its whole game time in real time and its station stayed taken. Here every timed craft (manufacturing
// crafts and manufacturingProcess runs) is cut to the game seconds that pass in 10 real seconds, and the host running
// a guest's craft gets no speed-up or waiting screen of its own.
internal static class CraftPace
{
    private static readonly FieldInfo InProgress = AccessTools.Field(typeof(manufacturing), "craftsInProgresses");
    private static readonly FieldInfo ProcessTimer = AccessTools.Field(typeof(manufacturingProcess), "process");
    private static int told;

    public static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".craftpace");
        try
        {
            harmony.Patch(AccessTools.Method(typeof(manufacturing), "Craft"), prefix: new HarmonyMethod(typeof(CraftPace), "CraftPrefix"), postfix: new HarmonyMethod(typeof(CraftPace), "CraftPostfix"));
            harmony.Patch(AccessTools.Method(typeof(manufacturing), "StartSpeedUpTime"), prefix: new HarmonyMethod(typeof(CraftPace), "SpeedPrefix"));
            harmony.Patch(AccessTools.Method(typeof(manufacturingProcess), "ProcessStarted", new[] { typeof(int) }), postfix: new HarmonyMethod(typeof(CraftPace), "ProcessPostfix"));
            CoopLog.Log.Info("coop: crafts take about " + CraftPaceMath.RealSeconds + " real seconds in co-op, without moving the clock");
        }
        catch (Exception e)
        {
            CoopLog.Once("CraftPace.Install", e);
            harmony.UnpatchSelf();
        }
    }

    private static List<CraftInProgress> ListOf(manufacturing m)
    {
        return InProgress == null || m == null ? null : InProgress.GetValue(m) as List<CraftInProgress>;
    }

    public static void CraftPrefix(manufacturing __instance, out int __state)
    {
        List<CraftInProgress> list = ListOf(__instance);
        __state = list == null ? -1 : list.Count;
    }

    // Runs after Craft, so after the game's own StartSpeedUpTime too.
    public static void CraftPostfix(manufacturing __instance, int __state)
    {
        try
        {
            if (!Session.IsInLobby || __instance == null || __state < 0) return;
            List<CraftInProgress> list = ListOf(__instance);
            TimeOfDayAzure tod = TimeOfDayAzure.instance;
            if (list == null || tod == null || list.Count <= __state) return;
            for (int i = __state; i < list.Count; i++)
            {
                TimeOfDayAzure.Timer timer = list[i] == null ? null : list[i].timer;
                if (timer == null) continue;
                Cut(timer, tod, __instance.name);
            }
            // The game set its waiting screen's end to the full craft time; point it at the cut end, so it counts the
            // real remaining game minutes down while the clock runs at its normal pace.
            ManufacturingPanel panel = ManufacturingPanel.instance;
            WaitingUISimple wait = panel == null || panel.manufacturingPanelUI == null ? null : panel.manufacturingPanelUI.waitingUI;
            if (wait != null && CraftingBase.currentCraftingBase == __instance && list.Count > 0 && list[0] != null && list[0].timer != null && tod.currentTimeAndDay != null)
                wait.SetEndTime(tod.currentTimeAndDay.TotalSeconds + (ulong)Math.Max(0, list[0].timer.remainingInSeconds));
        }
        catch (Exception e)
        {
            CoopLog.Once("CraftPace.Craft", e);
        }
    }

    public static void ProcessPostfix(manufacturingProcess __instance, bool __result)
    {
        try
        {
            if (!Session.IsInLobby || !__result || __instance == null || ProcessTimer == null) return;
            TimeOfDayAzure.Timer timer = ProcessTimer.GetValue(__instance) as TimeOfDayAzure.Timer;
            TimeOfDayAzure tod = TimeOfDayAzure.instance;
            if (timer != null && tod != null) Cut(timer, tod, __instance.name);
        }
        catch (Exception e)
        {
            CoopLog.Once("CraftPace.Process", e);
        }
    }

    private static void Cut(TimeOfDayAzure.Timer timer, TimeOfDayAzure tod, string where)
    {
        int before = timer.remainingInSeconds;
        int after = CraftPaceMath.Cut(before, tod.dayLenghtInMinutes);
        if (after == before) return;
        timer.remainingInSeconds = after;
        timer.timeInSeconds = after;
        if (told++ < 30) CoopLog.Log.Info("coop: craft on " + where + " cut from " + before + " to " + after + " game seconds (about " + CraftPaceMath.RealSeconds + " real seconds, the clock does not move)");
    }

    // The host running a guest's craft is not the one at the station: no speed-up request, no waiting screen.
    public static bool SpeedPrefix()
    {
        return !(Session.IsInLobby && CraftHost.InHostRun);
    }
}
