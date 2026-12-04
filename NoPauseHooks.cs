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
