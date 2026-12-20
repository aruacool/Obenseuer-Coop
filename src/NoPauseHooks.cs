using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Keeps the game running behind the ESC menu while in a co-op world (see PausePolicy).
internal static class NoPauseHooks
{
    private static bool installed;
    private static bool logged;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".nopause");
        try
        {
            MethodBase open = AccessTools.Method(typeof(PauseMenu), "PauseMenuOpen", Type.EmptyTypes);
            if (open == null) throw new MissingMethodException("PauseMenu", "PauseMenuOpen");
            harmony.Patch(open, prefix: new HarmonyMethod(typeof(NoPauseHooks), "OpenPrefix"), postfix: new HarmonyMethod(typeof(NoPauseHooks), "OpenPostfix"));
            MethodBase show = AccessTools.Method(typeof(SavingUI), "ShowSavingUI", new[] { typeof(bool) });
            MethodBase hide = AccessTools.Method(typeof(SavingUI), "HideSavingUI", Type.EmptyTypes);
            if (show != null) harmony.Patch(show, prefix: new HarmonyMethod(typeof(NoPauseHooks), "ShowSavePrefix"));
            if (hide != null) harmony.Patch(hide, postfix: new HarmonyMethod(typeof(NoPauseHooks), "HideSavePostfix"));
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("NoPauseHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    private static readonly FieldInfo SaveSmall = AccessTools.Field(typeof(SavingUI), "savingUI");
    private static readonly FieldInfo SaveFull = AccessTools.Field(typeof(SavingUI), "savingUIFullScreen");
    private static float speedBeforeSave = 1f;
    private static float zeroSince = -1f;
    private static int restored;

    private static bool CoopRunning
    {
        get { return Session.IsInLobby && Session.LocalInWorld && !SharedPause.Active; }
    }

    public static void ShowSavePrefix()
    {
        if (Time.timeScale > 0f) speedBeforeSave = Time.timeScale;
    }

    // The game puts the speed back after saving only when no menu is open; behind the co-op ESC menu it stayed 0.
    public static void HideSavePostfix()
    {
        try
        {
            if (!CoopRunning || Time.timeScale > 0f) return;
            Time.timeScale = speedBeforeSave > 0f ? speedBeforeSave : 1f;
            Restored("a save behind the menu");
        }
        catch (Exception e)
        {
            CoopLog.Once("NoPauseHooks.HideSave", e);
        }
    }

    private static bool Saving()
    {
        SavingUI ui = SavingUI.instance;
        if (ui == null) return false;
        GameObject small = SaveSmall == null ? null : SaveSmall.GetValue(ui) as GameObject;
        GameObject full = SaveFull == null ? null : SaveFull.GetValue(ui) as GameObject;
        return (small != null && small.activeInHierarchy) || (full != null && full.activeInHierarchy);
    }

    // Any other speed 0 in co-op (a scripted event, something not yet known) is undone after a moment.
    public static void Tick()
    {
        try
        {
            if (Time.timeScale > 0f)
            {
                zeroSince = -1f;
                return;
            }
            float now = Time.unscaledTime;
            if (zeroSince < 0f) zeroSince = now;
            bool loading = SaveController.Loading || ObenseuerCore.SaveData.Busy;
            if (!PausePolicy.StuckAtZero(Session.IsInLobby, Session.LocalInWorld, SharedPause.Active, loading, Saving(), now - zeroSince)) return;
            Time.timeScale = 1f;
            zeroSince = -1f;
            Restored("speed 0 with no co-op pause");
        }
        catch (Exception e)
        {
            CoopLog.Once("NoPauseHooks.Tick", e);
        }
    }

    private static void Restored(string why)
    {
        if (restored++ < 20) CoopLog.Log.Info("coop: the game was stuck at speed 0 (" + why + "), set back to running so the shared clock keeps going");
    }

    public static void OpenPrefix(out float __state)
    {
        __state = Time.timeScale;
    }

    public static void OpenPostfix(float __state)
    {
        try
        {
            bool coop = Session.IsInLobby && Session.LocalInWorld;
            float speed = PausePolicy.AfterOpen(coop, __state, Time.timeScale);
            if (speed == Time.timeScale) return;
            Time.timeScale = speed;
            if (logged) return;
            logged = true;
            CoopLog.Log.Info("coop: the ESC menu does not stop time in co-op, the game keeps running behind it");
        }
        catch (Exception e)
        {
            CoopLog.Once("NoPauseHooks.Open", e);
        }
    }
}
