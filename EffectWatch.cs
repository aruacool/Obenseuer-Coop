using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

// Watches the player stats, changes nothing. Every area load builds a new HUD whose condition icons all start hidden;
// the game draws them on the first clock tick after that, or on damage. Players saw all icons gone until they took
// fall damage: a save behind the ESC menu had left the host's game at speed 0, so the shared clock stood still and the
// first tick never came. NoPauseHooks undoes that speed 0. This logs a clock that stands still and why, a HUD that was
// never drawn, conditions gained or lost, and big game-time steps.
internal static class EffectWatch
{
    private const float LookEvery = 2f;
    private const int BigStep = 300;
    private const float StallAfter = 10f;
    private static float lastDelta = -1f;
    private static bool stalled;
    private static PlayerStats drawnFor;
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

    public static void DeltaPrefix(PlayerStats __instance, int __0)
    {
        if (__0 > biggestStep) biggestStep = __0;
        lastDelta = Time.unscaledTime;
        drawnFor = __instance;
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
            Mood(now, stats);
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
                + (time == null ? "?" : time.timeSpeedOverrideFactor.ToString("0.##")) + ", game speed " + Time.timeScale.ToString("0.##") + ", " + (Session.IsHost ? "host" : "guest") + ", " + WorldSync.ClockState()
                + (drawnFor == stats ? "" : "; the condition icons of this area were never drawn") + ")");
        }
        else if (stalled && now - lastDelta < LookEvery)
        {
            stalled = false;
            CoopLog.Log.Info("effects: the player stats tick again");
        }
    }

    private static readonly System.Reflection.FieldInfo MhCurrent = HarmonyLib.AccessTools.Field(typeof(PlayerStatsMentalHealth), "currentStatus");
    private static readonly System.Reflection.FieldInfo MhTarget = HarmonyLib.AccessTools.Field(typeof(PlayerStatsMentalHealth), "mentalHealthTarget");
    private static readonly System.Reflection.FieldInfo MhRate = HarmonyLib.AccessTools.Field(typeof(PlayerStatsMentalHealth), "mentalHealthChangeRate");
    private static readonly System.Reflection.FieldInfo MhEffective = HarmonyLib.AccessTools.Field(typeof(PlayerStatsMentalHealth), "effectiveMentalHealth");
    private static float nextMood;
    private static string lastMood;
    private static int moodLines;

    // Mental health moves its current value toward a target, per game second (PlayerStats.DeltaSeconds); the
    // difficulty can switch it off. Logged once a minute when it changed, so a stuck value shows in the log.
    private static void Mood(float now, PlayerStats stats)
    {
        if (now < nextMood || moodLines >= 120) return;
        nextMood = now + 60f;
        PlayerStatsMentalHealth mh = stats.mentalHealth;
        if (mh == null || MhCurrent == null || MhTarget == null) return;
        float cur = (float)MhCurrent.GetValue(mh), target = (float)MhTarget.GetValue(mh);
        float rate = MhRate == null ? -1f : (float)MhRate.GetValue(mh), eff = MhEffective == null ? -1f : (float)MhEffective.GetValue(mh);
        DifficultyController dc = DifficultyController.instance;
        bool off = dc != null && dc.currentDifficultyInfo != null && dc.currentDifficultyInfo.mentalHealthDisabled;
        string text = "mental health " + cur.ToString("0.00") + " heading to " + target.ToString("0.00") + " (rate " + rate.ToString("0.###") + " a game minute, effective " + eff.ToString("0.00") + (off ? ", switched off by the difficulty" : "") + ")";
        if (text == lastMood) return;
        lastMood = text;
        moodLines++;
        CoopLog.Log.Info("effects: " + text + "; seconds since the stats last ticked " + (lastDelta < 0f ? "?" : (now - lastDelta).ToString("0")));
    }

    private static string Join(HashSet<string> set)
    {
        if (set.Count == 0) return "none";
        string[] a = new string[set.Count];
        set.CopyTo(a);
        return string.Join(", ", a);
    }
}
