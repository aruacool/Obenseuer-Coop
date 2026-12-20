using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;

// Item givers (cup dispensers, free newspapers, shopping bags, food trays) for a guest, see MachineSync.
internal static partial class MachineSync
{
    private static readonly FieldInfo GiverAmount = AccessTools.Field(typeof(InteractableItemGiver), "currentAmount");
    private static readonly MethodInfo GiverUpdate = AccessTools.Method(typeof(InteractableItemGiver), "UpdateState", Type.EmptyTypes);
    private static readonly MethodInfo GiverInfinite = AccessTools.PropertyGetter(typeof(InteractableItemGiver), "HasInfiniteAmount");
    // These two say what the authority's world should do. onEmpty and onNotEmpty are the giver's look, which every
    // machine works out from the amount.
    private static readonly string[] GiverRelays = { "onInteract", "onInteractFailed" };
    private static InteractableItemGiver giving;
    private static int givingAmount;
    private static bool givingCan;

    // Also the lobby host in an area a guest runs: what it takes is counted there as well.
    private static bool GiverFollower
    {
        get
        {
            if (Guest) return true;
            if (!Session.IsInLobby || FreeRoam.IAmAuthority || FreeRoam.Authority == 0UL) return false;
            return string.Equals(Session.AreaOf(FreeRoam.Authority), GameRefs.AreaId, StringComparison.Ordinal);
        }
    }

    private static bool HasQuestItem(TaskItem item)
    {
        return TaskItemsManager.instance != null && TaskItemsManager.instance.CheckIfPlayerHasTaskItem(item);
    }

    public static bool GiverPrefix(InteractableItemGiver __instance)
    {
        try
        {
            giving = null;
            if (__instance == null || !Session.IsInLobby || GiverAmount == null) return true;
            if (GiverFollower)
            {
                string here;
                if (KeyOf(__instance) == null)
                {
                    Refuse();
                    return false;
                }
                if (AuthorityHere(out here) == 0UL) return false;
                muted = new Dictionary<Relay, string>();
                mutedFired = new List<string>();
                mutedFor = null;
                Dictionary<string, FieldInfo> fields = RelayFields(__instance.GetType());
                for (int i = 0; i < GiverRelays.Length; i++)
                {
                    FieldInfo field;
                    Relay relay = fields.TryGetValue(GiverRelays[i], out field) ? field.GetValue(__instance) as Relay : null;
                    if (relay != null && !muted.ContainsKey(relay)) muted[relay] = GiverRelays[i];
                }
            }
            givingAmount = (int)GiverAmount.GetValue(__instance);
            givingCan = __instance.canGive;
            giving = __instance;
            return true;
        }
        catch (Exception e)
        {
            giving = null;
            Unmute();
            CoopLog.Once("MachineSync.GiverPrefix", e);
            return !InHostWorld;
        }
    }

    public static Exception GiverFinalizer(InteractableItemGiver __instance, Exception __exception)
    {
        try
        {
            if (giving == null || __instance != giving) return __exception;
            giving = null;
            List<string> fired = mutedFired;
            Unmute();
            bool taken = (int)GiverAmount.GetValue(__instance) < givingAmount || (givingCan && !__instance.canGive);
            if (!GiverFollower)
            {
                if (taken && FreeRoam.IAmAuthority) SendGiver(__instance);
                return __exception;
            }
            if (!taken && (fired == null || fired.Count == 0)) return __exception;
            string here;
            ulong authority = AuthorityHere(out here);
            string key = KeyOf(__instance);
            if (authority == 0UL || key == null) return __exception;
            Session.Send(authority, MachineWire.Channel, MachineWire.Take(here, key, taken, fired == null ? null : fired.ToArray()), true);
            CoopLog.Log.Info("coop: machine: used the item giver " + key + (taken ? ", one less is left" : ""));
        }
        catch (Exception e)
        {
            giving = null;
            Unmute();
            CoopLog.Once("MachineSync.GiverFinalizer", e);
        }
        return __exception;
    }

    // Everyone's copy refills on its own timer with its own roll; the authority's amount is the one that counts.
    public static Exception GiverRefillFinalizer(InteractableItemGiver __instance, Exception __exception)
    {
        if (Session.IsInLobby && FreeRoam.IAmAuthority) SendGiver(__instance);
        return __exception;
    }

    private static void SendGiver(InteractableItemGiver giver)
    {
        try
        {
            string here = GameRefs.AreaId;
            List<ulong> peers = here == null || here.Length > MachineWire.MaxArea ? null : Session.PeersInArea(here);
            if (peers == null || peers.Count == 0) return;
            string key = KeyOf(giver);
            if (key == null) return;
            int amount = Math.Max(-1, Math.Min(MachineWire.MaxGiver, (int)GiverAmount.GetValue(giver)));
            string text = MachineWire.Giver(here, key, amount, giver.canGive);
            for (int i = 0; i < peers.Count; i++) Session.Send(peers[i], MachineWire.Channel, text, true);
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.SendGiver", e);
        }
    }

    private static void SetGiver(InteractableItemGiver giver, int amount, bool can)
    {
        if (giver == null || GiverAmount == null) return;
        giver.canGive = can;
        if ((int)GiverAmount.GetValue(giver) == amount) return;
        GiverAmount.SetValue(giver, amount);
        if (GiverUpdate != null) GiverUpdate.Invoke(giver, null);
    }

    private static void ServeTake(ulong from, MachineMsg m)
    {
        InteractableItemGiver giver = Find(m.Key) as InteractableItemGiver;
        if (giver == null || GiverAmount == null || GiverInfinite == null) return;
        if (m.Index == 1)
        {
            int left = (int)GiverAmount.GetValue(giver);
            bool infinite = (bool)GiverInfinite.Invoke(giver, null);
            SetGiver(giver, infinite ? left : Math.Max(0, left - 1), giver.canGive && !giver.selfDisable);
        }
        Dictionary<string, FieldInfo> fields = RelayFields(giver.GetType());
        for (int i = 0; i < m.Names.Length; i++)
        {
            FieldInfo field;
            if (Array.IndexOf(GiverRelays, m.Names[i]) < 0 || !fields.TryGetValue(m.Names[i], out field)) continue;
            Relay relay = field.GetValue(giver) as Relay;
            if (relay != null) relay.triggerOutputs();
        }
        SendGiver(giver);
        CoopLog.Log.Info("coop: machine: " + Session.DisplayName(from) + " used the item giver " + m.Key);
    }
}
