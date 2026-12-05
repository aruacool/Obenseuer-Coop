using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// Picking plants by hand in co-op: one ripe fruit (GrowItem.Interact) or the whole plant (grow.Harvest, which is
// also the end of pulling a plant up). A guest does not change its own copy: it asks the area's authority, whose
// game runs the pick with the items sent to the guest and the guest's skill used for their quality. After any pick
// on the authority, the others in the area get the plant's new state: plants in a grow bed through the station
// push, other plants as their save data, or "gone" when the plant was removed.
internal static class PlantPick
{
    private const string NoticeKind = "plant";
    private const float PendingSeconds = 3f;
    private static readonly FieldInfo FruitPlant = AccessTools.Field(typeof(GrowItem), "grow");
    private static readonly MethodInfo FruitReach = AccessTools.Method(typeof(GrowItem), "IsWithinHarvestReach");
    private static readonly MethodInfo HasVisible = AccessTools.Method(typeof(grow), "HasVisibleItems");
    private static readonly MethodInfo VisibleFit = AccessTools.Method(typeof(grow), "VisibleItemsFitInventory");
    private static readonly MethodInfo RemoveAnimated = AccessTools.Method(typeof(grow), "RemoveWithAnimation");
    private const float MaxPerSecond = 40f;
    private static readonly Dictionary<ulong, float[]> rates = new Dictionary<ulong, float[]>();
    private static readonly Dictionary<string, float> pending = new Dictionary<string, float>(StringComparer.Ordinal);
    private static ulong servingFor;
    private static int servingSkill = -1;
    private static float servingEffect;
    private static int given;
    private static grow acting;
    private static int actingFrame = -1;
    private static bool actingOwn;
    private static bool removed;
    private static bool applying;
    public static int Patched;

    public static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".plant");
        Patch(harmony, AccessTools.Method(typeof(GrowItem), "Interact", Type.EmptyTypes), "FruitPrefix", "FruitPostfix");
        Patch(harmony, AccessTools.Method(typeof(grow), "Harvest", Type.EmptyTypes), "PlantPrefix", "PlantPostfix");
        Patch(harmony, RemoveAnimated, "RemovePrefix", null);
        Patch(harmony, AccessTools.Method(typeof(InteractObjects), "IsWithinUseDistance"), "ServingTrue", null);
        foreach (MethodInfo m in typeof(Inventory).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
        {
            if (m.Name == "InventoryIsNotFull" && m.ReturnType == typeof(bool)) Patch(harmony, m, "ServingTrue", null);
        }
        Patch(harmony, AccessTools.Method(typeof(ItemOperations), "AddItems", new[] { typeof(Item), typeof(int), typeof(int), typeof(object[]), typeof(SlotController), typeof(bool), typeof(bool) }), "AddPrefix", null);
        Patch(harmony, AccessTools.Method(typeof(PlayerStats), "GetSkillWithEffects", new[] { typeof(PlayerStats.PlayerSkillType) }), "SkillPrefix", null);
        NetBlob.Received += OnBlob;
        CoopLog.Log.Info("coop: plant picking patched " + Patched + " methods");
    }

    private static void Patch(Harmony harmony, MethodInfo target, string prefix, string postfix)
    {
        if (target == null)
        {
            CoopLog.Once("PlantPick.Install." + prefix, "coop: a plant picking hook target was not found (" + prefix + ")");
            return;
        }
        try
        {
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(PlantPick), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(PlantPick), postfix));
            Patched++;
        }
        catch (Exception e)
        {
            CoopLog.Once("PlantPick.Install." + target.Name, e);
        }
    }

    public static void Reset()
    {
        pending.Clear();
        acting = null;
        actingOwn = false;
        servingFor = 0UL;
        servingSkill = -1;
    }

    // ---- the guest's side: ask instead of picking

    public static bool FruitPrefix(GrowItem __instance)
    {
        try
        {
            grow plant = __instance == null || FruitPlant == null ? null : FruitPlant.GetValue(__instance) as grow;
            if (plant == null || applying) return true;
            if (!MustAsk(plant))
            {
                if (HeldByGuest(plant)) return false;
                BeginOwn(plant);
                return true;
            }
            if (!Bool(FruitReach, __instance)) return false;
            if (!__instance.enabled || !__instance.readyToPick) return true;
            if (!__instance.InventoryHasSpace())
            {
                Warn();
                return false;
            }
            int index = plant.visibleGrownItems == null ? -1 : Array.IndexOf(plant.visibleGrownItems, __instance);
            if (index < 0 || index > PlantWire.MaxIndex)
            {
                GuestGate.Notice(NoticeKind, "This plant cannot be picked in co-op yet");
                return false;
            }
            Ask(plant, index);
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("PlantPick.FruitPrefix", e);
            return !Session.IsGuest;
        }
    }

    public static bool PlantPrefix(grow __instance)
    {
        try
        {
            if (__instance == null || applying) return true;
            if (!MustAsk(__instance))
            {
                if (HeldByGuest(__instance)) return false;
                BeginOwn(__instance);
                return true;
            }
            if (!__instance.isActiveAndEnabled || __instance.IsInteractDisabled() || !__instance.IsWithinHarvestReach()) return false;
            if (Bool(HasVisible, __instance) && !Bool(VisibleFit, __instance))
            {
                Warn();
                return false;
            }
            Ask(__instance, PlantWire.WholePlant);
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("PlantPick.PlantPrefix", e);
            return !Session.IsGuest;
        }
    }

    // A guest in the host's world that is not the area's authority asks, unless the plant's grow bed is open by
    // this guest (its copy of the bed is pushed back when it closes).
    private static bool MustAsk(grow plant)
    {
        if (!Session.IsGuest || !GuestSession.InHostWorld || FreeRoam.IAmAuthority) return false;
        string bedKey = BedKey(plant);
        return bedKey == null || !ContainerGuest.IsOpen(bedKey);
    }

    private static void Ask(grow plant, int index)
    {
        string here = GameRefs.AreaId;
        ulong authority = FreeRoam.Authority;
        string key = KeyOf(plant);
        if (here == null || authority == 0UL || authority == Session.Me || !string.Equals(Session.AreaOf(authority), here, StringComparison.Ordinal))
        {
            GuestGate.Notice(NoticeKind, "Waiting for the host");
            return;
        }
        if (key == null || key.Length > PlantWire.MaxKey || here.Length > PlantWire.MaxArea)
        {
            GuestGate.Notice(NoticeKind, "This plant cannot be picked in co-op yet");
            return;
        }
        string ask = key + "#" + index;
        float now = Time.unscaledTime;
        float at;
        if (pending.TryGetValue(ask, out at) && now - at < PendingSeconds) return;
        pending[ask] = now;
        int skill = (int)plant.relevantSkill;
        float effect = 0f;
        if (PlayerStats.instance != null && plant.relevantSkill != PlayerStats.PlayerSkillType.None) effect = PlayerStats.instance.GetSkillWithEffects(plant.relevantSkill);
        if (float.IsNaN(effect) || float.IsInfinity(effect)) effect = 0f;
        effect = Mathf.Clamp(effect, 0f, 1000f);
        Session.Send(authority, PlantWire.Channel, PlantWire.Pick(here, key, index, Mathf.Clamp(skill, 0, PlantWire.MaxSkill), effect), true);
        CoopLog.Log.Info("coop: plant: asked to pick " + (index < 0 ? "the plant " : "fruit " + index + " of ") + key);
    }

    private static void Warn()
    {
        if (UseText.instance != null) UseText.instance.WarningUseEffect(false);
    }

    // ---- the authority's side: its own picks, and picks it runs for a guest

    // The authority's own pick from a grow bed a guest has open would come back when the guest closes it.
    private static bool HeldByGuest(grow plant)
    {
        if (servingFor != 0UL || !Session.IsInLobby || !FreeRoam.IAmAuthority || !BedBusy(plant)) return false;
        CraftHost.Notice("A guest is using that grow bed");
        return true;
    }

    private static void BeginOwn(grow plant)
    {
        if (servingFor != 0UL || !FreeRoam.IAmAuthority || !Session.IsInLobby) return;
        if (acting != null && actingFrame == Time.frameCount) return;
        acting = plant;
        actingFrame = Time.frameCount;
        actingOwn = true;
        removed = false;
    }

    public static void FruitPostfix(GrowItem __instance)
    {
        grow plant = __instance == null || FruitPlant == null ? null : FruitPlant.GetValue(__instance) as grow;
        EndOwn(plant);
    }

    public static void PlantPostfix(grow __instance)
    {
        EndOwn(__instance);
    }

    private static void EndOwn(grow plant)
    {
        try
        {
            if (!actingOwn || plant == null || acting != plant) return;
            bool gone = removed;
            actingOwn = false;
            acting = null;
            Broadcast(plant, gone, 0UL);
        }
        catch (Exception e)
        {
            CoopLog.Once("PlantPick.EndOwn", e);
        }
    }

    public static void RemovePrefix(grow __instance)
    {
        if (__instance != null && __instance == acting && actingFrame == Time.frameCount) removed = true;
    }

    public static bool ServingTrue(ref bool __result)
    {
        if (servingFor == 0UL) return true;
        __result = true;
        return false;
    }

    public static bool AddPrefix(Item item, int amount, object[] meta, SlotController slot, ref bool __result)
    {
        if (servingFor == 0UL || item == null || amount <= 0 || slot != null) return true;
        try
        {
            string text;
            string refused;
            if (!ItemMeta.TryEncode(meta, out text, out refused)) text = "";
            Session.Send(servingFor, ItemWire.Channel, ItemWire.Give(Harvest.NextGiveId(), item.ID, amount, text), true);
            given++;
            CoopLog.Log.Info("coop: plant: " + item.ID + " x" + amount + " sent to guest " + servingFor);
        }
        catch (Exception e)
        {
            CoopLog.Once("PlantPick.AddPrefix", e);
        }
        __result = true;
        return false;
    }

    public static bool SkillPrefix(PlayerStats.PlayerSkillType Type, ref float __result)
    {
        if (servingFor == 0UL || servingSkill < 0 || (int)Type != servingSkill) return true;
        __result = servingEffect;
        return false;
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.Peers.Contains(from) || !Admit(from)) return;
            PlantMsg m;
            if (!PlantWire.TryParse(text, out m) || m.Area != GameRefs.AreaId) return;
            if (m.Kind == PlantWire.KindPick)
            {
                if (FreeRoam.IAmAuthority && string.Equals(Session.AreaOf(from), m.Area, StringComparison.Ordinal)) Serve(from, m);
                return;
            }
            if (from != FreeRoam.Authority) return;
            Settled(m.Key);
            if (m.Kind == PlantWire.KindNo)
            {
                GuestGate.Notice(NoticeKind, PlantWire.ReasonText(m.Reason));
                return;
            }
            grow plant = Find(m.Key);
            if (plant == null || RemoveAnimated == null) return;
            applying = true;
            try { RemoveAnimated.Invoke(plant, null); }
            finally { applying = false; }
        }
        catch (Exception e)
        {
            applying = false;
            CoopLog.Once("PlantPick.Handle", e);
        }
    }

    // Its own budget, not combat's: holding interact over a full grow bed asks for every plant at once.
    private static bool Admit(ulong peer)
    {
        float now = Time.unscaledTime;
        float[] r;
        if (!rates.TryGetValue(peer, out r)) rates[peer] = r = new float[2];
        if (now - r[0] >= 1f)
        {
            r[0] = now;
            r[1] = 0f;
        }
        r[1] += 1f;
        return r[1] <= MaxPerSecond;
    }

    private static void Serve(ulong from, PlantMsg m)
    {
        grow plant = Find(m.Key);
        if (plant == null)
        {
            Session.Send(from, PlantWire.Channel, PlantWire.No(m.Area, m.Key, PlantWire.ReasonGone), true);
            return;
        }
        if (BedBusy(plant))
        {
            Session.Send(from, PlantWire.Channel, PlantWire.No(m.Area, m.Key, PlantWire.ReasonBusy), true);
            return;
        }
        GrowItem fruit = null;
        if (m.Index >= 0)
        {
            GrowItem[] fruits = plant.visibleGrownItems;
            fruit = fruits != null && m.Index < fruits.Length ? fruits[m.Index] : null;
            if (fruit == null)
            {
                Session.Send(from, PlantWire.Channel, PlantWire.No(m.Area, m.Key, PlantWire.ReasonNotReady), true);
                Broadcast(plant, false, from);
                return;
            }
        }
        bool gone;
        servingFor = from;
        servingSkill = m.Skill;
        servingEffect = m.Effect;
        given = 0;
        acting = plant;
        actingFrame = Time.frameCount;
        actingOwn = false;
        removed = false;
        try
        {
            if (fruit != null) fruit.Interact();
            else plant.Harvest();
        }
        finally
        {
            gone = removed;
            servingFor = 0UL;
            servingSkill = -1;
            acting = null;
        }
        if (given == 0 && !gone) Session.Send(from, PlantWire.Channel, PlantWire.No(m.Area, m.Key, PlantWire.ReasonNotReady), true);
        CoopLog.Log.Info("coop: plant: picked " + (fruit == null ? "the plant " : "fruit " + m.Index + " of ") + m.Key + " for guest " + from + " (" + given + " stacks" + (gone ? ", plant removed" : "") + ")");
        if (plant != null) Broadcast(plant, gone, from);
    }

    // Plants in a grow bed travel with the bed's station state; others as their own save data, or "gone".
    private static void Broadcast(grow plant, bool gone, ulong alsoTo)
    {
        string here = GameRefs.AreaId;
        if (here == null) return;
        List<ulong> peers = Session.PeersInArea(here);
        if (alsoTo != 0UL && !peers.Contains(alsoTo)) peers.Add(alsoTo);
        if (peers.Count == 0) return;
        Growing bed = BedOf(plant);
        if (bed != null && ContainerWire.KeyOf(bed.InputOutputStorage) != null)
        {
            CraftHost.PushAll(bed);
            return;
        }
        string key = KeyOf(plant);
        if (key == null) return;
        if (gone)
        {
            string text = PlantWire.Gone(here, key);
            for (int i = 0; i < peers.Count; i++) Session.Send(peers[i], PlantWire.Channel, text, true);
            return;
        }
        string json = SaveData.Capture(plant);
        if (json == null)
        {
            CoopLog.Once("PlantPick.capture", "coop: the state of plant " + key + " could not be read");
            return;
        }
        byte[] data = ContainerWire.Bytes(json);
        string name = PlantWire.BlobName(here, key);
        for (int i = 0; i < peers.Count; i++)
        {
            if (NetBlob.Send(peers[i], PlantWire.ModId, name, data) < 0) CoopLog.Once("PlantPick.blob", "coop: the state of plant " + key + " could not be sent to " + peers[i]);
        }
    }

    public static void OnBlob(ulong peer, string modId, string name, byte[] data)
    {
        try
        {
            string area;
            string key;
            if (modId != PlantWire.ModId || !PlantWire.TryBlobName(name, out area, out key)) return;
            if (peer != FreeRoam.Authority || FreeRoam.IAmAuthority || area != GameRefs.AreaId) return;
            Settled(key);
            string json = ContainerWire.Text(data);
            grow plant = json == null ? null : Find(key);
            if (plant == null) return;
            applying = true;
            bool ok;
            try { ok = SaveData.Apply(plant, json); }
            finally { applying = false; }
            if (!ok) CoopLog.Once("PlantPick.apply", "coop: a plant state was refused for " + key);
        }
        catch (Exception e)
        {
            applying = false;
            CoopLog.Once("PlantPick.OnBlob", e);
        }
    }

    private static void Settled(string key)
    {
        if (pending.Count == 0) return;
        List<string> done = new List<string>();
        foreach (string ask in pending.Keys)
        {
            if (ask.StartsWith(key + "#", StringComparison.Ordinal)) done.Add(ask);
        }
        for (int i = 0; i < done.Count; i++) pending.Remove(done[i]);
    }

    // ---- plants, beds and keys

    private static string KeyOf(grow plant)
    {
        if (plant == null) return null;
        try
        {
            string guid = SaveController.GetObjectGUID(plant);
            return string.IsNullOrEmpty(guid) || guid.IndexOf('|') >= 0 ? null : guid;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static grow Find(string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        try
        {
            grow byGuid = SaveController.GetObjectByGUID(key, typeof(grow)) as grow;
            if (byGuid != null) return byGuid;
        }
        catch (Exception)
        {
        }
        foreach (grow plant in UnityEngine.Object.FindObjectsByType<grow>(FindObjectsSortMode.None))
        {
            if (plant != null && KeyOf(plant) == key) return plant;
        }
        return null;
    }

    private static Growing BedOf(grow plant)
    {
        if (plant == null) return null;
        if (plant.growingSpot != null)
        {
            Growing bed = plant.growingSpot.GetComponentInParent<Growing>();
            if (bed != null) return bed;
        }
        return plant.GetComponentInParent<Growing>();
    }

    private static string BedKey(grow plant)
    {
        Growing bed = BedOf(plant);
        return bed == null ? null : ContainerWire.KeyOf(bed.InputOutputStorage);
    }

    // Open by someone other than the authority itself: their copy of the bed comes back when they close it.
    private static bool BedBusy(grow plant)
    {
        string key = BedKey(plant);
        ulong holder;
        return key != null && ContainerHost.HeldBy(key, out holder) && holder != 0UL && holder != Session.Me;
    }

    private static bool Bool(MethodInfo method, object target)
    {
        if (method == null || target == null) return false;
        object v = method.Invoke(target, null);
        return v is bool && (bool)v;
    }
}
