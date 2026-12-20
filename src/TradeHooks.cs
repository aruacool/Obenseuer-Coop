using System;
using System.Reflection;
using HarmonyLib;

// Trade counters (Trade) are shared: one player at a time holds a counter through the container lock, and its stock
// and trader cash travel with the lock (TradeState). A guest's open goes to the area authority first, like a container.
internal static class TradeHooks
{
    private static bool installed;
    public static bool Ready { get; private set; }

    public static bool Install()
    {
        if (installed) return true;
        if (!TradeState.Ready)
        {
            CoopLog.Log.Error("coop: the trade counter fields were not found, trade counters stay unsynced");
            return false;
        }
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".trade");
        try
        {
            Patch(harmony, "StartTrade", Type.EmptyTypes, "StartPrefix", null);
            Patch(harmony, "Buy", new[] { typeof(ItemData), typeof(int) }, null, "TradedPostfix");
            Patch(harmony, "Sell", new[] { typeof(ItemData), typeof(int) }, null, "TradedPostfix");
            Patch(harmony, "MoneyRestock", Type.EmptyTypes, "RestockPrefix", null);
            installed = true;
        }
        catch (Exception e)
        {
            CoopLog.Once("TradeHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
        Ready = true;
        return true;
    }

    public static bool StartPrefix(Trade __instance)
    {
        try
        {
            if (!Session.IsInLobby) return true;
            Storage storage = TradeState.StorageOf(__instance);
            if (storage == null) return true;
            if (FreeRoam.IAmAuthority) return !ContainerHost.GuestHolds(storage);
            if (!GuestSession.InHostWorld || ContainerGuest.TradeReentry) return true;
            return !ContainerGuest.OnEnterTrade(__instance, storage);
        }
        catch (Exception e)
        {
            CoopLog.Once("TradeHooks.Start", e);
            return !GuestSession.InHostWorld;
        }
    }

    public static void TradedPostfix(Trade __instance, bool __result)
    {
        try
        {
            if (!__result || !GuestSession.InHostWorld || FreeRoam.IAmAuthority) return;
            ContainerGuest.TradeChanged(TradeState.StorageOf(__instance));
        }
        catch (Exception e)
        {
            CoopLog.Once("TradeHooks.Traded", e);
        }
    }

    // A guest's counter cash comes from the authority; the authority does not restock a counter a guest holds,
    // because the guest's close would then overwrite the restock.
    public static bool RestockPrefix(Trade __instance)
    {
        try
        {
            if (!Session.IsInLobby) return true;
            if (GuestSession.InHostWorld && !FreeRoam.IAmAuthority) return false;
            if (!FreeRoam.IAmAuthority) return true;
            string key = ContainerWire.KeyOf(TradeState.StorageOf(__instance));
            ulong holder;
            return !(ContainerHost.HeldBy(key, out holder) && holder != 0UL);
        }
        catch (Exception e)
        {
            CoopLog.Once("TradeHooks.Restock", e);
            return true;
        }
    }

    public static string SelfCheck()
    {
        if (!TradeState.Ready) return "Trade.currentMoney, Trade.storage or Trade.furniture was not found";
        if (AccessTools.Method(typeof(Trade), "StartTrade", Type.EmptyTypes) == null) return "Trade.StartTrade() was not found";
        if (AccessTools.Method(typeof(Trade), "EndTrade", Type.EmptyTypes) == null) return "Trade.EndTrade() was not found";
        if (AccessTools.Method(typeof(Trade), "Buy", new[] { typeof(ItemData), typeof(int) }) == null) return "Trade.Buy(ItemData, int) was not found";
        if (AccessTools.Method(typeof(Trade), "Sell", new[] { typeof(ItemData), typeof(int) }) == null) return "Trade.Sell(ItemData, int) was not found";
        if (AccessTools.Method(typeof(Trade), "MoneyRestock", Type.EmptyTypes) == null) return "Trade.MoneyRestock() was not found";
        return "trade hooks ok";
    }

    private static void Patch(Harmony harmony, string name, Type[] args, string prefix, string postfix)
    {
        MethodBase original = AccessTools.Method(typeof(Trade), name, args);
        if (original == null) throw new MissingMethodException("Trade", name);
        harmony.Patch(original,
            prefix: prefix == null ? null : new HarmonyMethod(typeof(TradeHooks), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(TradeHooks), postfix));
    }
}
