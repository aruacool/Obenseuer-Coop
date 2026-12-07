using System;
using System.Reflection;
using HarmonyLib;

// Keeps a guest's copy of the tenement from changing on its own: renovations and tenant changes run
// on the host (RenovationGuestFlow/RenovationHostFlow, TenantActions) and arrive as host snapshots.
internal static class RenovationGuard
{
    private static bool installed;
    public static bool Ready { get { return installed; } }

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".renovationguard");
        try
        {
            MethodInfo method = AccessTools.Method(typeof(UpgradeUI), "OnPressed", Type.EmptyTypes);
            if (method == null) return false;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(RenovationGuard), "Prefix"));
            Patch(harmony, typeof(TenementGeneral), "StartUpdate", new[] { typeof(TenementUpgrade), typeof(int), typeof(bool) }, "StartPrefix");
            Patch(harmony, typeof(TenementApartment), "StartUpdate", new[] { typeof(TenementUpgrade), typeof(int), typeof(bool) }, "StartPrefix");
            Patch(harmony, typeof(TenementUpgradeProgress), "FinishUpgrade", new[] { typeof(bool) }, "MutationPrefix");
            Patch(harmony, typeof(TenementUpgradeStart), "Upgrade", Type.EmptyTypes, "MutationPrefix");
            Patch(harmony, typeof(TenementController), "CompleteUpgradeInstantly", new[] { typeof(TenementUpgradeProgress) }, "MutationPrefix");
            Patch(harmony, typeof(TenementController), "RentApartment", new[] { typeof(TenementResident), typeof(int), typeof(float), typeof(bool) }, "MutationPrefix");
            Patch(harmony, typeof(TenementController), "RentApartment", new[] { typeof(TenementResident), typeof(TenementApartment), typeof(float), typeof(bool) }, "MutationPrefix");
            Patch(harmony, typeof(TenementController), "StartEviction", new[] { typeof(TenementApartment), typeof(float) }, "MutationPrefix");
            Patch(harmony, typeof(TenementController), "CancelEviction", new[] { typeof(TenementApartment) }, "MutationPrefix");
            Patch(harmony, typeof(TenementController), "EvictResident", new[] { typeof(TenementApartment), typeof(bool), typeof(bool), typeof(bool) }, "MutationPrefix");
            Patch(harmony, typeof(TenementController), "MoveResident", new[] { typeof(TenementApartment) }, "MutationPrefix");
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            CoopLog.Once("RenovationGuard.Install", e);
            return false;
        }
    }

    private static void Patch(Harmony harmony, Type type, string method, Type[] args, string prefix)
    {
        MethodInfo original = AccessTools.Method(type, method, args);
        if (original == null) throw new MissingMethodException(type.Name, method);
        harmony.Patch(original, prefix: new HarmonyMethod(typeof(RenovationGuard), prefix));
    }

    public static bool StartPrefix(ref TenementUpgradeProgress __result)
    {
        if (!GuestSession.InHostWorld || TenementState.Applying) return true;
        __result = null;
        return false;
    }

    public static bool MutationPrefix()
    {
        return !GuestSession.InHostWorld || TenementState.Applying;
    }

    // Guests ask the host (RenovationGuestFlow); the host's own presses wait while a guest's
    // purchase is open so they cannot take the upgrade the guest is paying for.
    public static bool Prefix(UpgradeUI __instance)
    {
        if (Session.IsHost && RenovationHostFlow.Holding)
        {
            GuestGate.Notice("renovation", "A guest's renovation payment is being settled, try again in a moment");
            return false;
        }
        if (!GuestSession.InHostWorld) return true;
        return RenovationGuestFlow.OnButton(__instance);
    }
}
