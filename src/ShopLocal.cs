using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Market checkouts, trade counters, ticket machines and pay points are per-player: a guest uses its own
// copy of them, like the bottle recycler and the bank exchange (GuestGateHooks lets the guest through).
// Two things make that safe: the goods a guest's checkout puts on the belt exist only on the guest's
// machine, so they are picked up locally instead of being asked of the host, and every change to a
// guest's wallet sends the profile to the host soon (GuestProfile.AfterTransfer), so purchases and
// sales are still there after a rejoin.
internal static class ShopLocal
{
    private static bool installed;
    private static FieldInfo beltField;
    private static FieldInfo placedField;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".shoplocal");
        try
        {
            MethodBase add = AccessTools.Method(typeof(Money), "AddMoney", new[] { typeof(float), typeof(Money.Currency) });
            if (add == null) throw new MissingMethodException("Money", "AddMoney(float, Currency)");
            MethodBase remove = AccessTools.Method(typeof(Money), "RemoveMoney", new[] { typeof(float), typeof(Money.Currency) });
            if (remove == null) throw new MissingMethodException("Money", "RemoveMoney(float, Currency)");
            beltField = AccessTools.Field(typeof(MarketShop), "items");
            placedField = AccessTools.Field(typeof(MarketShop), "conveyorItems");
            if (beltField == null || placedField == null) throw new MissingFieldException("MarketShop", "items/conveyorItems");
            HarmonyMethod saved = new HarmonyMethod(typeof(ShopLocal), "WalletPostfix");
            harmony.Patch(add, postfix: saved);
            harmony.Patch(remove, postfix: saved);
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("ShopLocal.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    public static void WalletPostfix()
    {
        try
        {
            if (GuestSession.InHostWorld && GuestSession.Loaded) GuestProfile.AfterTransfer();
        }
        catch (Exception e)
        {
            CoopLog.Once("ShopLocal.Wallet", e);
        }
    }

    // True for anything lying on a market checkout belt on this machine: the goods a guest put down or
    // paid for, and the shopping bag. The host never has these, so asking it for them always fails.
    public static bool IsMarketGoods(Collectible item)
    {
        if (!installed || item == null) return false;
        try
        {
            Transform piece = item.transform;
            UnityEngine.Object[] shops = UnityEngine.Object.FindObjectsByType(typeof(MarketShop), FindObjectsSortMode.None);
            for (int i = 0; i < shops.Length; i++)
            {
                if (OnBelt(beltField.GetValue(shops[i]) as IList, piece)) return true;
                if (OnBelt(placedField.GetValue(shops[i]) as IList, piece)) return true;
            }
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("ShopLocal.MarketGoods", e);
            return false;
        }
    }

    private static bool OnBelt(IList belt, Transform piece)
    {
        if (belt == null) return false;
        for (int i = 0; i < belt.Count; i++)
        {
            object entry = belt[i];
            if (entry == null) continue;
            FieldInfo field = AccessTools.Field(entry.GetType(), "gameObject");
            GameObject go = field == null ? null : field.GetValue(entry) as GameObject;
            if (go != null && (piece.gameObject == go || piece.IsChildOf(go.transform))) return true;
        }
        return false;
    }
}
