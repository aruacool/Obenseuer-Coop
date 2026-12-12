using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

// Players saw their afflictions vanish and come back when they took fall damage: the effects were still there, only
// the icons were stale. The game redraws them only from the player stats' per-second tick and from damage, so the
// tick had stopped reaching the stats. This redraws the icons every look, logs when the tick stalls and resumes, and
// logs every condition that appears or goes, the biggest game-time step, and a reload of the stats.
internal static class EffectWatch
{
    private const float LookEvery = 2f;
    private const int BigStep = 300;
    private const float StallAfter = 10f;
    private static float lastDelta = -1f;
    private static bool stalled;
    private static readonly HashSet<string> seen = new HashSet<string>();
    private static PlayerStats watched;
    private static int biggestStep;
    private static float nextLook;
    private static bool installed;

    public static void Install()
    {
        if (installed) return;
        installed = true;
        try
        {
            Harmony harmony = new Harmony(Plugin.PluginGuid + ".effects");
            harmony.Patch(AccessTools.Method(typeof(PlayerStats), "DeltaSeconds", new[] { typeof(int) }), prefix: new HarmonyMethod(typeof(EffectWatch), "DeltaPrefix"));
        }
        catch (Exception e)
        {
            CoopLog.Once("EffectWatch.Install", e);
        }
    }

    public static void DeltaPrefix(int __0)
    {
        if (__0 > biggestStep) biggestStep = __0;
        lastDelta = Time.unscaledTime;
        if (__0 > BigStep && Session.IsInLobby) CoopLog.Log.Info("effects: the player stats got a game-time step of " + __0 + " s at once");
    }

    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (now < nextLook) return;
            nextLook = now + LookEvery;
            PlayerStats stats = PlayerStats.instance;
            if (stats == null || stats.conditions == null || stats.conditions.activeConditions == null || !Session.IsInLobby)
            {
                watched = null;
                seen.Clear();
                return;
            }
            Stall(now, stats);
            HashSet<string> now2 = new HashSet<string>();
            foreach (PlayerStatsConditions.BaseHealthCondition c in stats.conditions.activeConditions)
            {
                if (c != null && !string.IsNullOrEmpty(c.conditionName)) now2.Add(c.conditionName);
            }
            if (watched != stats)
            {
                CoopLog.Log.Info("effects: player stats " + (watched == null ? "found" : "replaced (a load)") + ", conditions now: " + Join(now2));
                watched = stats;
                seen.Clear();
                seen.UnionWith(now2);
                biggestStep = 0;
                return;
            }
            List<string> gone = new List<string>();
            List<string> added = new List<string>();
            foreach (string s in seen) if (!now2.Contains(s)) gone.Add(s);
            foreach (string s in now2) if (!seen.Contains(s)) added.Add(s);
            if (gone.Count > 0 || added.Count > 0)
            {
                CoopLog.Log.Info("effects: conditions" + (added.Count > 0 ? " gained " + string.Join(", ", added.ToArray()) : "") + (gone.Count > 0 ? " lost " + string.Join(", ", gone.ToArray()) : "")
                    + "; biggest game-time step since the last look " + biggestStep + " s; game speed " + Time.timeScale.ToString("0.##"));
                seen.Clear();
                seen.UnionWith(now2);
            }
            biggestStep = 0;
        }
        catch (Exception e)
        {
            CoopLog.Once("EffectWatch.Tick", e);
        }
    }

    private static void Stall(float now, PlayerStats stats)
    {
        bool live = Time.timeScale > 0f && Session.LocalInWorld && !SaveController.Loading && !SharedPause.Active;
        if (lastDelta < 0f || !live)
        {
            if (lastDelta < 0f) lastDelta = now;
            return;
        }
        if (!stalled && now - lastDelta > StallAfter)
        {
            stalled = true;
            TimeOfDayAzure time = TimeOfDayAzure.instance;
            CoopLog.Log.Info("effects: the player stats have not ticked for " + (now - lastDelta).ToString("0") + " s (clock speed "
                + (time == null ? "?" : time.timeSpeedOverrideFactor.ToString("0.##")) + ", game speed " + Time.timeScale.ToString("0.##") + ", " + (Session.IsHost ? "host" : "guest") + ")");
        }
        else if (stalled && now - lastDelta < LookEvery)
        {
            stalled = false;
            CoopLog.Log.Info("effects: the player stats tick again");
        }
        // The icons follow the stats even while the tick is stalled.
        stats.BarUpdate();
    }

    private static string Join(HashSet<string> set)
    {
        if (set.Count == 0) return "none";
        string[] a = new string[set.Count];
        set.CopyTo(a);
        return string.Join(", ", a);
    }
}
