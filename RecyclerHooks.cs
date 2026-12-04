using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Guests run the bottle recycler on their own copy of the machine (per-player). The machine's
// credit is never saved for a guest on the host's map, so whatever is left when the panel
// closes is paid into the guest's wallet at once, and the profile is sent to the host.
internal static class RecyclerHooks
{
    private static bool installed;
    private static FieldInfo payoutField;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".recycler");
        try
        {
            MethodBase close = AccessTools.Method(typeof(BottleRecyclingPanel), "Close", new[] { typeof(BottleRecycling) });
            if (close == null) throw new MissingMethodException("BottleRecyclingPanel", "Close");
            payoutField = AccessTools.Field(typeof(BottleRecyclingPanel), "currentCoroutine");
            harmony.Patch(close, prefix: new HarmonyMethod(typeof(RecyclerHooks), "ClosePrefix"));
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("RecyclerHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    public static void ClosePrefix(BottleRecyclingPanel __instance, BottleRecycling bottleRecycling)
    {
        try
        {
            if (!GuestSession.InHostWorld || bottleRecycling == null) return;
            if (__instance != null && __instance.currentBottleRecycling == bottleRecycling) StopPayout(__instance);
            int left = bottleRecycling.bottleRecyclingMoney;
            if (left > 0 && Money.instance != null)
            {
                Money.instance.AddMoney(left, false);
                bottleRecycling.bottleRecyclingMoney = 0;
                CoopLog.Log.Info("coop: recycler: paid out " + left + " OC left in the machine on close");
                Notify("Paid out " + left + " OC left in the machine.");
            }
            GuestProfile.AfterTransfer();
        }
        catch (Exception e)
        {
            CoopLog.Once("RecyclerHooks.Close", e);
        }
    }

    private static void StopPayout(BottleRecyclingPanel panel)
    {
        if (payoutField == null) return;
        Coroutine running = payoutField.GetValue(panel) as Coroutine;
        if (running == null) return;
        panel.StopCoroutine(running);
        payoutField.SetValue(panel, null);
    }

    private static void Notify(string text)
    {
        try
        {
            if (Notifications.instance != null) Notifications.instance.CreateNotification("Co-op", text);
        }
        catch (Exception e)
        {
            CoopLog.Once("RecyclerHooks.Notify", e);
        }
    }
}
