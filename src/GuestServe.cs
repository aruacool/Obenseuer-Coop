using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// The authority running a game action for a guest: while it runs, reach and inventory-space checks pass (the guest
// checked its own), items the action puts in the player's inventory go to the guest instead (IGIVE), and the guest's
// skill-with-effects is used for one skill type. Used by plant picking and rat traps (MachineSync).
internal static class GuestServe
{
    private static ulong guest;
    private static int skill = -1;
    private static float effect;
    private static int given;
    public static int Patched;

    public static bool Active
    {
        get { return guest != 0UL; }
    }

    public static int Given
    {
        get { return given; }
    }

    public static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".serve");
        Patch(harmony, AccessTools.Method(typeof(InteractObjects), "IsWithinUseDistance"), "PassPrefix");
        foreach (MethodInfo m in typeof(Inventory).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            if (m.Name == "InventoryIsNotFull" && m.ReturnType == typeof(bool)) Patch(harmony, m, "PassPrefix");
        }
        Patch(harmony, AccessTools.Method(typeof(ItemOperations), "AddItems", new[] { typeof(Item), typeof(int), typeof(int), typeof(object[]), typeof(SlotController), typeof(bool), typeof(bool) }), "AddPrefix");
        Patch(harmony, AccessTools.Method(typeof(ItemOperations), "AddItemAndReturnRemaining", new[] { typeof(Item), typeof(int), typeof(SlotController), typeof(object[]), typeof(int), typeof(int), typeof(ItemOperations.ItemOperationSettings) }), "RemainingPrefix");
        Patch(harmony, AccessTools.Method(typeof(PlayerStats), "GetSkillWithEffects", new[] { typeof(PlayerStats.PlayerSkillType) }), "SkillPrefix");
        CoopLog.Log.Info("coop: guest serving patched " + Patched + " methods");
    }

    private static void Patch(Harmony harmony, MethodInfo target, string prefix)
    {
        if (target == null)
        {
            CoopLog.Once("GuestServe.Install." + prefix, "coop: a guest serving hook target was not found (" + prefix + ")");
            return;
        }
        try
        {
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(GuestServe), prefix));
            Patched++;
        }
        catch (Exception e)
        {
            CoopLog.Once("GuestServe.Install." + target.Name, e);
        }
    }

    // Runs action for the guest; returns how many item stacks went to the guest.
    public static int Run(ulong forGuest, int skillType, float skillEffect, Action action)
    {
        if (forGuest == 0UL || action == null || Active) return 0;
        guest = forGuest;
        skill = skillType;
        effect = skillEffect;
        given = 0;
        try
        {
            action();
        }
        finally
        {
            guest = 0UL;
            skill = -1;
        }
        return given;
    }

    public static void Reset()
    {
        guest = 0UL;
        skill = -1;
    }

    public static bool PassPrefix(ref bool __result)
    {
        if (guest == 0UL) return true;
        __result = true;
        return false;
    }

    public static bool AddPrefix(Item item, int amount, object[] meta, SlotController slot, ref bool __result)
    {
        if (guest == 0UL || item == null || amount <= 0 || slot != null) return true;
        Give(item, amount, meta);
        __result = true;
        return false;
    }

    // Picking up a world item (CollectibleItem.GetItem, used by rat traps) adds through this one instead.
    public static bool RemainingPrefix(Item item, SlotController slot, object[] meta, int amount, ref int __result)
    {
        if (guest == 0UL || item == null || amount <= 0 || slot != null) return true;
        Give(item, amount, meta);
        __result = 0;
        return false;
    }

    private static void Give(Item item, int amount, object[] meta)
    {
        try
        {
            string text;
            string refused;
            if (!ItemMeta.TryEncode(meta, out text, out refused)) text = "";
            Session.Send(guest, ItemWire.Channel, ItemWire.Give(Harvest.NextGiveId(), item.ID, amount, text), true);
            given++;
            CoopLog.Log.Info("coop: served: " + item.ID + " x" + amount + " sent to guest " + guest);
        }
        catch (Exception e)
        {
            CoopLog.Once("GuestServe.Give", e);
        }
    }

    public static bool SkillPrefix(PlayerStats.PlayerSkillType Type, ref float __result)
    {
        if (guest == 0UL || skill < 0 || (int)Type != skill) return true;
        __result = effect;
        return false;
    }
}
