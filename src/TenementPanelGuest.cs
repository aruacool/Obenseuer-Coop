using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// The tenement menu opens only for a player who carries the tenement's key item, which the host holds. In the host's
// world a guest manages the host's tenement (rent, evictions and renovations go through the host), so the check
// passes for a guest there.
internal static class TenementPanelGuest
{
    private static readonly FieldInfo MainPanel = AccessTools.Field(typeof(TenementPanelUI), "mainPanel");
    private static bool installed;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".tenementpanel");
        try
        {
            if (MainPanel == null) throw new MissingFieldException("TenementPanelUI", "mainPanel");
            harmony.Patch(Method("OnEnable"), postfix: new HarmonyMethod(typeof(TenementPanelGuest), "EnablePostfix"));
            harmony.Patch(Method("PlayerCanRentApartment"), prefix: new HarmonyMethod(typeof(TenementPanelGuest), "HasItemPrefix"));
            harmony.Patch(Method("PlayerHasRequiredItem"), prefix: new HarmonyMethod(typeof(TenementPanelGuest), "HasItemPrefix"));
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("TenementPanelGuest.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    public static void EnablePostfix(TenementPanelUI __instance)
    {
        try
        {
            if (!GuestSession.InHostWorld) return;
            GameObject panel = MainPanel.GetValue(__instance) as GameObject;
            if (panel != null && !panel.activeSelf) panel.SetActive(true);
        }
        catch (Exception e)
        {
            CoopLog.Once("TenementPanelGuest.Enable", e);
        }
    }

    // Only while the menu itself is open: the same check also decides the crazy-neighbor sleep event and renting,
    // which must keep asking whether this player really holds the key item.
    public static bool HasItemPrefix(TenementPanelUI __instance, ref bool __result)
    {
        if (!GuestSession.InHostWorld || __instance == null || !__instance.isActiveAndEnabled) return true;
        __result = true;
        return false;
    }

    private static MethodInfo Method(string name)
    {
        MethodInfo method = AccessTools.Method(typeof(TenementPanelUI), name, Type.EmptyTypes);
        if (method == null) throw new MissingMethodException("TenementPanelUI", name);
        return method;
    }
}
