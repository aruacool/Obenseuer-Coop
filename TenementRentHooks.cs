using System;
using System.Reflection;
using HarmonyLib;

internal static class TenementRentHooks
{
    private static bool installed;
    public static bool Ready { get { return installed; } }

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".tenement");
        try
        {
            MethodBase rent = AccessTools.Method(typeof(TenementController), "UpdateRentPayment", new[] { typeof(int) });
            MethodBase add = AccessTools.Method(typeof(Money), "AddMoney", new[] { typeof(float), typeof(bool) });
            if (rent == null || add == null) throw new MissingMethodException("tenement rent hooks");
            harmony.Patch(rent, prefix: new HarmonyMethod(typeof(TenementRentHooks), "RentPrefix"), finalizer: new HarmonyMethod(typeof(TenementRentHooks), "RentFinalizer"));
            harmony.Patch(add, prefix: new HarmonyMethod(typeof(TenementRentHooks), "MoneyPrefix"), postfix: new HarmonyMethod(typeof(TenementRentHooks), "MoneyPostfix"));
            RentSync.Init();
            installed = true;
        }
        catch (Exception e)
        {
            CoopLog.Once("TenementRentHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
        return true;
    }

    public static bool RentPrefix()
    {
        try
        {
            if (Session.IsGuest || GuestSession.InHostWorld) return false;
            RentSync.Begin();
        }
        catch (Exception e)
        {
            RentSync.End();
            CoopLog.Once("TenementRentHooks.RentPrefix", e);
        }
        return true;
    }

    public static Exception RentFinalizer(Exception __exception)
    {
        RentSync.End();
        return __exception;
    }

    public static void MoneyPrefix(ref float amount, bool RM, out RentSync.Credit __state)
    {
        __state = null;
        try
        {
            __state = RentSync.Split(ref amount, RM);
        }
        catch (Exception e)
        {
            CoopLog.Once("TenementRentHooks.MoneyPrefix", e);
        }
    }

    public static void MoneyPostfix(RentSync.Credit __state)
    {
        try
        {
            RentSync.Paid(__state);
        }
        catch (Exception e)
        {
            CoopLog.Once("TenementRentHooks.MoneyPostfix", e);
        }
    }
}
