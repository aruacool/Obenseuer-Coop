using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;
using UnityEngine.SceneManagement;

// Machines a guest uses in the host's world. The guest's own part (its money, its items, the machine's container it
// holds open) stays on the guest; what the machine does to the world runs on the area's authority:
//   PutItemSelection   the guest takes the input item and adds the output to the container it holds, the authority
//                      fires the option's effects (MSEL). Invoice payment machines are the guest's own business.
//   InteractableMoney  the guest pays with its own money, the authority fires the purchase outputs (MFIRE money) and
//                      answers (MPAID); a refused or unanswered payment is refunded. Coin slots of the gambling
//                      machines each player runs locally (slot machine, pajatso, card table) stay local.
//   InteractableItemRemover  the items leave the guest's inventory, the authority fires the relays that fired (MFIRE relays).
//   InteractableItemGiver  cups, newspapers, bags, trays: the guest takes into its own inventory, the authority
//                      counts it, fires the relays (MTAKE) and tells everyone what is left (MGIVER).
//   RatTrap            the authority empties the trap with the catch sent to the guest (MTRAP, GuestServe).
//   MinitrainFuelTank  the guest's fill is sent as a delta, the authority keeps and broadcasts the level (MFUEL, MTANK).
// Also the guest's mail: parcels go straight to its inventory, incoming calls stay with the host.
internal static partial class MachineSync
{
    private const string NoticeKind = "machine";
    private const float MaxPerSecond = 10f;
    private const float PendingSeconds = 3f;
    private const float IndexEvery = 1f;
    private const float TickEvery = 0.25f;
    private const float TankMinGap = 1f;
    private const float TankFullEvery = 10f;
    private const float TankStep = 0.05f;
    private const float TankListEvery = 5f;
    private static readonly string[] Machines = { "PutItemSelection", "InteractableMoney", "InteractableItemRemover", "InteractableItemGiver" };

    private static readonly FieldInfo SelectionStorage = AccessTools.Field(typeof(PutItemSelection), "Storage");
    private static readonly FieldInfo TrapItem = AccessTools.Field(typeof(RatTrap), "trapItem");
    private static readonly MethodInfo TrapRoom = AccessTools.Method(typeof(RatTrap), "InventoryIsNotFull");
    private static readonly FieldInfo IncomingCall = AccessTools.Field(typeof(Phone), "incomingCall");

    private static readonly Dictionary<ulong, float[]> rates = new Dictionary<ulong, float[]>();
    private static readonly Dictionary<string, float> pending = new Dictionary<string, float>(StringComparer.Ordinal);
    private static readonly Dictionary<string, Interactable> cache = new Dictionary<string, Interactable>(StringComparer.Ordinal);
    private static readonly Dictionary<Type, Dictionary<string, FieldInfo>> relayFields = new Dictionary<Type, Dictionary<string, FieldInfo>>();
    private static int sceneHandle = -1;
    private const float PayTimeout = 15f;
    private static readonly PendingPays pays = new PendingPays();
    private static readonly Dictionary<InteractableMoney, bool> personalSlots = new Dictionary<InteractableMoney, bool>();
    private static float nextIndex;

    // relays of the item remover a guest is using, muted while its Interact runs
    private static Dictionary<Relay, string> muted;
    private static List<string> mutedFired;
    private static InteractableItemRemover mutedFor;

    // fuel tanks: the authority's last sent level, the guest's last known level
    private static readonly Dictionary<string, float> tankSent = new Dictionary<string, float>(StringComparer.Ordinal);
    private static readonly Dictionary<string, float> tankSentAt = new Dictionary<string, float>(StringComparer.Ordinal);
    private static readonly Dictionary<string, float> tankKnown = new Dictionary<string, float>(StringComparer.Ordinal);
    private static readonly List<MinitrainFuelTank> tanks = new List<MinitrainFuelTank>();
    private static float nextTick;
    private static float nextTankList;
    private static float nextTankFull;
    private static int tankScene = -1;
    public static int Patched;

    public static void Install()
    {
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".machine");
        Patch(harmony, AccessTools.Method(typeof(PutItemSelection), "Select", new[] { typeof(PutItemSelection.SelectionOption), typeof(SlotController), typeof(object[]) }), "SelectPrefix", null);
        Patch(harmony, AccessTools.Method(typeof(InteractableMoney), "Interact", Type.EmptyTypes), "MoneyPrefix", null);
        Patch(harmony, AccessTools.Method(typeof(InteractableItemRemover), "Interact", Type.EmptyTypes), "RemoverPrefix", "RemoverFinalizer");
        Patch(harmony, AccessTools.Method(typeof(InteractableItemGiver), "Interact", Type.EmptyTypes), "GiverPrefix", "GiverFinalizer");
        Patch(harmony, AccessTools.Method(typeof(InteractableItemGiver), "RefillItemGiver", Type.EmptyTypes), null, "GiverRefillFinalizer");
        Patch(harmony, AccessTools.Method(typeof(Relay), "triggerOutputs", Type.EmptyTypes), "RelayPrefix", null);
        Patch(harmony, AccessTools.Method(typeof(RatTrap), "Interact", Type.EmptyTypes), "TrapPrefix", null);
        Patch(harmony, AccessTools.Method(typeof(ParcelLocker), "Interact", Type.EmptyTypes), "LockerPrefix", null);
        Patch(harmony, AccessTools.Method(typeof(ParcelLocker), "TakeParcelFromLocker", new[] { typeof(int) }), "LockerTakePrefix", null);
        Patch(harmony, AccessTools.Method(typeof(Phone), "Use", Type.EmptyTypes), "PhoneUsePrefix", null);
        CoopLog.Log.Info("coop: machine sync patched " + Patched + " methods");
    }

    private static void Patch(Harmony harmony, MethodInfo target, string prefix, string finalizer)
    {
        if (target == null)
        {
            CoopLog.Once("MachineSync.Install." + (prefix ?? finalizer), "coop: a machine hook target was not found (" + (prefix ?? finalizer) + ")");
            return;
        }
        try
        {
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(MachineSync), prefix),
                finalizer: finalizer == null ? null : new HarmonyMethod(typeof(MachineSync), finalizer));
            Patched++;
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.Install." + target.Name, e);
        }
    }

    public static void Reset()
    {
        pending.Clear();
        cache.Clear();
        sceneHandle = -1;
        Unmute();
        tankSent.Clear();
        tankSentAt.Clear();
        tankKnown.Clear();
        tanks.Clear();
        tankScene = -1;
    }

    // A guest in the host's world that is not the area's authority.
    private static bool Guest
    {
        get { return Session.IsGuest && GuestSession.InHostWorld && !FreeRoam.IAmAuthority; }
    }

    private static bool InHostWorld
    {
        get { return Session.IsGuest && GuestSession.InHostWorld; }
    }

    // The authority to ask, or 0 with a notice when there is none in this area.
    private static ulong AuthorityHere(out string here)
    {
        here = GameRefs.AreaId;
        ulong authority = FreeRoam.Authority;
        if (here == null || authority == 0UL || authority == Session.Me || !string.Equals(Session.AreaOf(authority), here, StringComparison.Ordinal))
        {
            GuestGate.Notice(NoticeKind, "Waiting for the host");
            return 0UL;
        }
        if (here.Length > MachineWire.MaxArea) return 0UL;
        return authority;
    }

    private static bool Once(string ask)
    {
        float now = Time.unscaledTime;
        float at;
        if (pending.TryGetValue(ask, out at) && now - at < PendingSeconds) return false;
        pending[ask] = now;
        return true;
    }

    private static string KeyOf(Interactable target)
    {
        string key = InteractableSync.KeyFor(target);
        return key == null || key.Length > MachineWire.MaxKey ? null : key;
    }

    private static void Refuse()
    {
        GuestGate.Notice(NoticeKind, "This machine cannot be used in co-op yet");
    }

    // ---- item-input machines (PutItemSelection)

    public static bool SelectPrefix(PutItemSelection __instance, PutItemSelection.SelectionOption option, SlotController inputitem)
    {
        try
        {
            if (__instance == null || option == null || __instance is InvoicePaymentMachine || !Guest) return true;
            int index = __instance.allOptions == null ? -1 : __instance.allOptions.IndexOf(option);
            string key = KeyOf(__instance);
            if (index < 0 || index > MachineWire.MaxOption || key == null)
            {
                Refuse();
                return false;
            }
            string here;
            ulong authority = AuthorityHere(out here);
            if (authority == 0UL) return false;
            if (inputitem != null) inputitem.TakeItem(1);
            Storage storage = SelectionStorage == null ? null : SelectionStorage.GetValue(__instance) as Storage;
            if (option.hasOutputItem && option.outputItem != null && storage != null) storage.AddItem(option.outputItem.Item, 1, -1, null, 0, false);
            Session.Send(authority, MachineWire.Channel, MachineWire.Select(here, key, index), true);
            CoopLog.Log.Info("coop: machine: chose option " + index + " of " + key);
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.SelectPrefix", e);
            return !InHostWorld;
        }
    }

    // ---- pay machines (InteractableMoney)

    public static bool MoneyPrefix(InteractableMoney __instance)
    {
        try
        {
            if (__instance == null || !__instance.active || !Guest) return true;
            // A gambling machine is played on this machine with this player's money: its coin goes into the local
            // machine, not into the authority's copy (which is why guests could not gamble).
            if (PersonalSlot(__instance)) return true;
            string key = KeyOf(__instance);
            if (key == null)
            {
                Refuse();
                return false;
            }
            string here;
            ulong authority = AuthorityHere(out here);
            if (authority == 0UL) return false;
            if (Money.instance == null || !Money.instance.Buy(__instance.price, __instance.RM, false))
            {
                if (UseText.instance != null) UseText.instance.WarningUseEffect(false);
                if (__instance.rejectSound != null) __instance.rejectSound.PlayMisc(__instance.gameObject, false);
                Fire(__instance.onFailPurchase);
                return false;
            }
            if (__instance.purchaseSound != null) __instance.purchaseSound.PlayMisc(__instance.gameObject, false);
            PendingPays.Pay pay = pays.Add(__instance.price, __instance.RM, key, authority, Time.unscaledTime);
            if (!Session.Send(authority, MachineWire.Channel, MachineWire.Pay(here, key, pay.Id), true))
            {
                pays.Settle(pay.Id, authority);
                Refund(pay, "it could not be sent to the player running this area");
                return false;
            }
            CoopLog.Log.Info("coop: machine: paid " + __instance.price + (__instance.RM ? " RM" : " OC") + " at " + key + " (payment " + pay.Id + ")");
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.MoneyPrefix", e);
            return !InHostWorld;
        }
    }

    // True for the coin slot of a gambling machine every player runs locally (see InteractableGuard LocalKind):
    // the slot sits on the machine, or its purchase outputs call into one.
    private static bool PersonalSlot(InteractableMoney pay)
    {
        bool known;
        if (personalSlots.TryGetValue(pay, out known)) return known;
        bool personal = LocalGame(pay.gameObject);
        if (!personal && pay.onPurchase != null)
        {
            for (int i = 0; i < pay.onPurchase.Length && !personal; i++)
            {
                Outputs.output output = pay.onPurchase[i];
                UnityEngine.Events.UnityEvent evt = output == null ? null : output.OnTrigger;
                if (evt == null) continue;
                for (int c = 0; c < evt.GetPersistentEventCount() && !personal; c++)
                {
                    UnityEngine.Object target = evt.GetPersistentTarget(c);
                    Component component = target as Component;
                    GameObject go = component != null ? component.gameObject : target as GameObject;
                    if (go != null && LocalGame(go)) personal = true;
                }
            }
        }
        if (personalSlots.Count > 256) personalSlots.Clear();
        personalSlots[pay] = personal;
        if (personal) CoopLog.Log.Info("coop: machine: the coin slot " + pay.name + " belongs to a gambling machine, it is played locally");
        return personal;
    }

    private static bool LocalGame(GameObject go)
    {
        return go.GetComponentInParent<SlotMachineGameplay>() != null || go.GetComponentInParent<PajatsoGameplay>() != null
            || go.GetComponentInParent<CardGameTable>() != null;
    }

    // The authority is leaving its area (loading the next scene or following the host): what it fires now happens in
    // a scene nobody keeps, so it refuses and the guest gets its money back.
    private static bool Departing
    {
        get
        {
            GuestSession.Phase phase = GuestSession.Current;
            return SaveController.Loading || phase == GuestSession.Phase.Placing || phase == GuestSession.Phase.Loading;
        }
    }

    private static void Refund(PendingPays.Pay pay, string why)
    {
        if (pay == null) return;
        if (Money.instance == null)
        {
            CoopLog.Log.Error("coop: machine: payment " + pay.Id + " at " + pay.Key + " (" + pay.Price + (pay.Rm ? " RM" : " OC") + ") could not be refunded, there is no wallet: " + why);
            return;
        }
        Money.instance.AddMoney((float)pay.Price, pay.Rm);
        GuestGate.Notice(NoticeKind, "The machine did not work, your money was returned");
        CoopLog.Log.Info("coop: machine: refunded " + pay.Price + (pay.Rm ? " RM" : " OC") + " for payment " + pay.Id + " at " + pay.Key + ": " + why);
    }

    private static void OnPaid(ulong from, MachineMsg m)
    {
        PendingPays.Pay pay = pays.Settle(m.Index, from);
        if (pay == null)
        {
            CoopLog.Log.Info("coop: machine: an answer for payment " + m.Index + " from " + from + " matched nothing (already refunded?)");
            return;
        }
        if (m.Amount > 0f)
        {
            CoopLog.Log.Info("coop: machine: payment " + pay.Id + " at " + pay.Key + " was used by the area's authority");
            ReplayPaid(pay.Key);
        }
        else Refund(pay, "the player running this area refused it");
    }

    // The authority fired the machine's outputs on its own game only: a paid gate opened there and stayed shut here
    // (12-12). Once the payment is confirmed, the outputs run here too when every call they make only changes how the
    // world looks or sounds (doors, animators, objects on or off, sounds; RelayAllow), the same rule the host uses to
    // press a relay for a guest. Anything else (items, money, quests) stays the authority's alone.
    private static void ReplayPaid(string key)
    {
        try
        {
            InteractableMoney machine = Find(key) as InteractableMoney;
            if (machine == null)
            {
                CoopLog.Log.Info("coop: machine: " + key + " is not in this scene any more, its outputs are not replayed here");
                return;
            }
            string blocker = InteractableSync.OutputsBlocker(machine.onPurchase);
            if (blocker != null)
            {
                CoopLog.Log.Info("coop: machine: the outputs of " + key + " are left to the authority, " + blocker + " is more than a look or sound change");
                return;
            }
            Shared.Apply(() => Fire(machine.onPurchase));
            CoopLog.Log.Info("coop: machine: replayed the outputs of " + key + " on this game after the authority used the payment");
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.ReplayPaid", e);
        }
    }

    private static void PayTick(float now)
    {
        if (pays.Count == 0) return;
        if (!InHostWorld)
        {
            List<PendingPays.Pay> left = pays.TakeAll();
            CoopLog.Log.Info("coop: machine: " + left.Count + " unanswered payment(s) dropped, this player left the host's world");
            return;
        }
        List<PendingPays.Pay> late = pays.Expired(now, PayTimeout);
        for (int i = 0; i < late.Count; i++) Refund(late[i], "no answer within " + PayTimeout + " s");
    }

    private static void Fire(Outputs.output[] outputs)
    {
        if (outputs == null) return;
        for (int i = 0; i < outputs.Length; i++)
        {
            if (outputs[i] != null) outputs[i].Fire();
        }
    }

    // ---- item removers (InteractableItemRemover): the guest's Interact runs with the remover's relays muted

    public static bool RemoverPrefix(InteractableItemRemover __instance)
    {
        try
        {
            if (__instance == null || __instance.cantUse || !Guest) return true;
            // The game takes the plain items before it looks for the quest item, so a missing one is caught here.
            if (__instance.requiredTaskItem != null && !HasQuestItem(__instance.requiredTaskItem))
            {
                GuestGate.Notice(NoticeKind, "You do not have the quest item for this");
                return false;
            }
            string key = KeyOf(__instance);
            if (key == null)
            {
                Refuse();
                return false;
            }
            string here;
            if (AuthorityHere(out here) == 0UL) return false;
            Dictionary<string, FieldInfo> fields = RelayFields(__instance.GetType());
            muted = new Dictionary<Relay, string>();
            foreach (KeyValuePair<string, FieldInfo> pair in fields)
            {
                Relay relay = pair.Value.GetValue(__instance) as Relay;
                if (relay != null && !muted.ContainsKey(relay)) muted[relay] = pair.Key;
            }
            mutedFired = new List<string>();
            mutedFor = __instance;
            return true;
        }
        catch (Exception e)
        {
            Unmute();
            CoopLog.Once("MachineSync.RemoverPrefix", e);
            return !InHostWorld;
        }
    }

    public static Exception RemoverFinalizer(InteractableItemRemover __instance, Exception __exception)
    {
        try
        {
            if (mutedFor == null || __instance != mutedFor) return __exception;
            List<string> fired = mutedFired;
            Unmute();
            if (fired == null || fired.Count == 0) return __exception;
            string key = KeyOf(__instance);
            string here;
            ulong authority = key == null ? 0UL : AuthorityHere(out here);
            if (authority == 0UL) return __exception;
            here = GameRefs.AreaId;
            if (fired.Count > MachineWire.MaxNames) fired.RemoveRange(MachineWire.MaxNames, fired.Count - MachineWire.MaxNames);
            Session.Send(authority, MachineWire.Channel, MachineWire.Fire(here, key, MachineWire.FireRelays, fired.ToArray()), true);
            CoopLog.Log.Info("coop: machine: removed items at " + key + ", the host fires " + string.Join(",", fired.ToArray()));
        }
        catch (Exception e)
        {
            Unmute();
            CoopLog.Once("MachineSync.RemoverFinalizer", e);
        }
        return __exception;
    }

    public static bool RelayPrefix(Relay __instance)
    {
        if (muted == null || __instance == null) return true;
        string name;
        if (!muted.TryGetValue(__instance, out name)) return true;
        if (!mutedFired.Contains(name)) mutedFired.Add(name);
        return false;
    }

    private static void Unmute()
    {
        muted = null;
        mutedFired = null;
        mutedFor = null;
    }

    private static Dictionary<string, FieldInfo> RelayFields(Type type)
    {
        Dictionary<string, FieldInfo> fields;
        if (relayFields.TryGetValue(type, out fields)) return fields;
        fields = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
        Type at = type;
        int depth = 0;
        while (at != null && at != typeof(MonoBehaviour) && depth < 16)
        {
            FieldInfo[] all = at.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].FieldType == typeof(Relay) && !fields.ContainsKey(all[i].Name) && all[i].Name.Length <= MachineWire.MaxName) fields[all[i].Name] = all[i];
            }
            at = at.BaseType;
            depth++;
        }
        relayFields[type] = fields;
        return fields;
    }

    // ---- rat traps: the authority empties the trap for the guest

    public static bool TrapPrefix(RatTrap __instance)
    {
        try
        {
            if (__instance == null || !Guest) return true;
            CollectibleItem trap = TrapItem == null ? null : TrapItem.GetValue(__instance) as CollectibleItem;
            string id = trap == null ? null : ItemWire.StrongId(trap);
            if (id == null || id.Length > MachineWire.MaxKey)
            {
                GuestGate.Notice(NoticeKind, "This trap cannot be used in co-op yet");
                return false;
            }
            if (TrapRoom != null && !(bool)TrapRoom.Invoke(__instance, null))
            {
                if (UseText.instance != null) UseText.instance.WarningUseEffect(false);
                return false;
            }
            string here;
            ulong authority = AuthorityHere(out here);
            if (authority == 0UL || !Once("trap#" + id)) return false;
            Session.Send(authority, MachineWire.Channel, MachineWire.Trap(here, id), true);
            CoopLog.Log.Info("coop: machine: asked to empty the rat trap " + id);
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.TrapPrefix", e);
            return !InHostWorld;
        }
    }

    // ---- the guest's own mail

    // The lockers show the host's parcels; a guest's own parcels (its MailSystem) go straight to its inventory.
    public static bool LockerPrefix()
    {
        try
        {
            if (!InHostWorld) return true;
            MailController mail = MailController.instance;
            if (mail == null) return false;
            // FetchPackages(false) empties the list (true leaves it, for the parcels the locker spawns).
            List<MailController.Mail> parcels = mail.FetchPackages(false);
            if (parcels == null || parcels.Count == 0)
            {
                if (UseText.instance != null) UseText.instance.WarningUseEffect(false);
                return false;
            }
            for (int i = 0; i < parcels.Count; i++)
            {
                if (parcels[i] != null) mail.TakeMailitem(parcels[i], false);
            }
            GuestGate.Notice("parcel", parcels.Count == 1 ? "Your parcel went to your inventory" : "Your " + parcels.Count + " parcels went to your inventory");
            CoopLog.Log.Info("coop: machine: took " + parcels.Count + " own parcels from a locker");
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.LockerPrefix", e);
            return false;
        }
    }

    public static bool LockerTakePrefix()
    {
        if (!InHostWorld) return true;
        GuestGate.Notice("parcel", "Those are the host's parcels");
        return false;
    }

    public static bool PhoneUsePrefix(Phone __instance)
    {
        try
        {
            if (!InHostWorld || __instance == null || IncomingCall == null) return true;
            UnityEngine.Object call = IncomingCall.GetValue(__instance) as UnityEngine.Object;
            if (call == null) return true;
            GuestGate.Notice(GuestGate.KindPhone, "Only the host can answer this call");
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.PhoneUsePrefix", e);
            return false;
        }
    }

    // ---- the authority's side

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.Peers.Contains(from)) return;
            MachineMsg m;
            if (!MachineWire.TryParse(text, out m)) return;
            if (m.Kind == MachineWire.KindPaid)
            {
                OnPaid(from, m);
                return;
            }
            if (m.Area != GameRefs.AreaId)
            {
                if (m.Kind == MachineWire.KindFire && m.What == MachineWire.FireMoney && m.Index > 0)
                    Session.Send(from, MachineWire.Channel, MachineWire.Paid(m.Area, m.Key, m.Index, false), true);
                return;
            }
            if (m.Kind == MachineWire.KindGiver)
            {
                if (from == FreeRoam.Authority && !FreeRoam.IAmAuthority) SetGiver(Find(m.Key) as InteractableItemGiver, m.Index, m.What == "1");
                return;
            }
            if (m.Kind == MachineWire.KindTank)
            {
                if (from == FreeRoam.Authority && !FreeRoam.IAmAuthority) ApplyTank(m.Key, m.Amount);
                return;
            }
            if (!FreeRoam.IAmAuthority || !string.Equals(Session.AreaOf(from), m.Area, StringComparison.Ordinal) || !Admit(from))
            {
                if (m.Kind == MachineWire.KindFire && m.What == MachineWire.FireMoney && m.Index > 0)
                    Session.Send(from, MachineWire.Channel, MachineWire.Paid(m.Area, m.Key, m.Index, false), true);
                return;
            }
            if (m.Kind == MachineWire.KindSelect) ServeSelect(from, m);
            else if (m.Kind == MachineWire.KindTake) ServeTake(from, m);
            else if (m.Kind == MachineWire.KindFire) ServeFire(from, m);
            else if (m.Kind == MachineWire.KindTrap) ServeTrap(from, m);
            else if (m.Kind == MachineWire.KindFuel) ServeFuel(from, m);
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.Handle", e);
        }
    }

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

    private static void ServeSelect(ulong from, MachineMsg m)
    {
        PutItemSelection machine = Find(m.Key) as PutItemSelection;
        if (machine == null || machine is InvoicePaymentMachine || machine.allOptions == null || m.Index >= machine.allOptions.Count)
        {
            CoopLog.Log.Info("coop: machine: option " + m.Index + " of " + m.Key + " for guest " + from + " was not found");
            return;
        }
        PutItemSelection.SelectionOption option = machine.allOptions[m.Index];
        if (option == null) return;
        if (option.onSelected != null) option.onSelected.triggerOutputs();
        if (option._onSelected != null) option._onSelected();
        CoopLog.Log.Info("coop: machine: fired option " + m.Index + " of " + m.Key + " for guest " + from);
    }

    private static void ServeFire(ulong from, MachineMsg m)
    {
        Interactable target = Find(m.Key);
        if (m.What == MachineWire.FireMoney)
        {
            InteractableMoney pay = target as InteractableMoney;
            string refused = Departing ? "this machine is leaving the area" : pay == null ? "the machine was not found" : !pay.active ? "the machine is off" : null;
            if (refused == null)
            {
                // Fire first and answer with what happened: a machine that throws must not keep the guest's money.
                try
                {
                    Fire(pay.onPurchase);
                    try { if (pay.purchaseSound != null) pay.purchaseSound.PlayMisc(pay.gameObject, false); }
                    catch (Exception e) { CoopLog.Once("MachineSync.purchaseSound", e); }
                }
                catch (Exception e)
                {
                    refused = "the machine failed: " + e.Message;
                    CoopLog.Once("MachineSync.FireMoney", e);
                }
            }
            if (m.Index > 0) Session.Send(from, MachineWire.Channel, MachineWire.Paid(m.Area, m.Key, m.Index, refused == null), true);
            if (refused != null)
            {
                CoopLog.Log.Info("coop: machine: refused guest " + from + "'s payment at " + m.Key + ": " + refused);
                return;
            }
            CoopLog.Log.Info("coop: machine: guest " + from + " paid at " + m.Key + ", fired its outputs");
            return;
        }
        InteractableItemRemover remover = target as InteractableItemRemover;
        if (remover == null || m.Names == null) return;
        Dictionary<string, FieldInfo> fields = RelayFields(remover.GetType());
        for (int i = 0; i < m.Names.Length; i++)
        {
            FieldInfo field;
            if (!fields.TryGetValue(m.Names[i], out field)) continue;
            Relay relay = field.GetValue(remover) as Relay;
            if (relay != null) relay.triggerOutputs();
        }
        CoopLog.Log.Info("coop: machine: guest " + from + " removed items at " + m.Key + ", fired " + string.Join(",", m.Names));
    }

    private static void ServeTrap(ulong from, MachineMsg m)
    {
        GameObject found = WorldItems.Find(m.Key);
        RatTrap trap = found == null ? null : found.GetComponentInParent<RatTrap>();
        if (trap == null && found != null) trap = found.GetComponentInChildren<RatTrap>();
        if (trap == null)
        {
            CoopLog.Log.Info("coop: machine: the rat trap " + m.Key + " for guest " + from + " was not found");
            return;
        }
        RatTrap run = trap;
        int given = GuestServe.Run(from, -1, 0f, delegate { run.Interact(); });
        CoopLog.Log.Info("coop: machine: emptied the rat trap " + m.Key + " for guest " + from + " (" + given + " stacks)");
    }

    // ---- machines by key

    private static Interactable Find(string key)
    {
        int handle = SceneManager.GetActiveScene().handle;
        Interactable target;
        if (handle == sceneHandle && cache.TryGetValue(key, out target) && target != null) return target;
        if (handle == sceneHandle && Time.unscaledTime < nextIndex) return null;
        sceneHandle = handle;
        nextIndex = Time.unscaledTime + IndexEvery;
        cache.Clear();
        Interactable[] all = UnityEngine.Object.FindObjectsByType<Interactable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            Interactable item = all[i];
            if (item == null || !IsMachine(item)) continue;
            string k = KeyOf(item);
            if (k == null) continue;
            if (cache.ContainsKey(k))
            {
                CoopLog.Once("MachineSync.clash." + k, "coop: two machines of this scene share the key " + k + ", both are left out");
                cache[k] = null;
            }
            else cache[k] = item;
        }
        return cache.TryGetValue(key, out target) ? target : null;
    }

    private static bool IsMachine(Interactable item)
    {
        Type type = item.GetType();
        int depth = 0;
        while (type != null && type != typeof(Interactable) && depth < 16)
        {
            if (Array.IndexOf(Machines, type.Name) >= 0) return true;
            type = type.BaseType;
            depth++;
        }
        return false;
    }

    // ---- minitrain fuel tanks

    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (now < nextTick) return;
            nextTick = now + TickEvery;
            PayTick(now);
            if (!Session.IsInLobby) return;
            string here = GameRefs.AreaId;
            if (here == null || here.Length > MachineWire.MaxArea) return;
            RefreshTanks(now);
            if (tanks.Count == 0) return;
            if (FreeRoam.IAmAuthority) AuthorityTanks(here, now);
            else if (InHostWorld) GuestTanks(here);
        }
        catch (Exception e)
        {
            CoopLog.Once("MachineSync.Tick", e);
        }
    }

    private static void RefreshTanks(float now)
    {
        int handle = SceneManager.GetActiveScene().handle;
        if (handle == tankScene && now < nextTankList) return;
        if (handle != tankScene)
        {
            tankSent.Clear();
            tankSentAt.Clear();
            tankKnown.Clear();
        }
        tankScene = handle;
        nextTankList = now + TankListEvery;
        tanks.Clear();
        tanks.AddRange(UnityEngine.Object.FindObjectsByType<MinitrainFuelTank>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
    }

    private static void AuthorityTanks(string here, float now)
    {
        bool full = now >= nextTankFull;
        if (full) nextTankFull = now + TankFullEvery;
        List<ulong> peers = null;
        for (int i = 0; i < tanks.Count; i++)
        {
            MinitrainFuelTank tank = tanks[i];
            string key = TankKey(tank);
            if (key == null) continue;
            float level = tank.currentFuelAmount;
            float sent, at;
            bool known = tankSent.TryGetValue(key, out sent);
            tankSentAt.TryGetValue(key, out at);
            bool changed = !known || Mathf.Abs(level - sent) > TankStep;
            if (!full && !(changed && now - at >= TankMinGap)) continue;
            if (peers == null) peers = Session.PeersInArea(here);
            if (peers.Count == 0) return;
            SendTank(peers, here, key, level);
            tankSent[key] = level;
            tankSentAt[key] = now;
        }
    }

    private static void SendTank(List<ulong> peers, string here, string key, float level)
    {
        string text = MachineWire.Tank(here, key, Mathf.Clamp(level, 0f, MachineWire.MaxFuel));
        for (int i = 0; i < peers.Count; i++) Session.Send(peers[i], MachineWire.Channel, text, true);
    }

    private static void GuestTanks(string here)
    {
        for (int i = 0; i < tanks.Count; i++)
        {
            MinitrainFuelTank tank = tanks[i];
            string key = TankKey(tank);
            if (key == null) continue;
            float level = tank.currentFuelAmount;
            float known;
            if (!tankKnown.TryGetValue(key, out known))
            {
                tankKnown[key] = level;
                continue;
            }
            float added = level - known;
            if (added <= TankStep) continue;
            tankKnown[key] = level;
            string at;
            ulong authority = AuthorityHere(out at);
            if (authority == 0UL) continue;
            Session.Send(authority, MachineWire.Channel, MachineWire.Fuel(here, key, Mathf.Min(added, MachineWire.MaxFuel)), true);
            CoopLog.Log.Info("coop: machine: filled the tank " + key + " with " + added);
        }
    }

    private static void ServeFuel(ulong from, MachineMsg m)
    {
        MinitrainFuelTank tank = FindTank(m.Key);
        if (tank == null) return;
        float before = tank.currentFuelAmount;
        tank.currentFuelAmount = Mathf.Clamp(before + m.Amount, 0f, Mathf.Max(tank.maxFuelAmount, before));
        CoopLog.Log.Info("coop: machine: guest " + from + " filled the tank " + m.Key + " from " + before + " to " + tank.currentFuelAmount);
        string here = GameRefs.AreaId;
        List<ulong> peers = Session.PeersInArea(here);
        if (!peers.Contains(from)) peers.Add(from);
        SendTank(peers, here, m.Key, tank.currentFuelAmount);
        tankSent[m.Key] = tank.currentFuelAmount;
        tankSentAt[m.Key] = Time.unscaledTime;
    }

    private static void ApplyTank(string key, float level)
    {
        MinitrainFuelTank tank = FindTank(key);
        if (tank == null) return;
        tank.currentFuelAmount = Mathf.Clamp(level, 0f, Mathf.Max(tank.maxFuelAmount, 0f));
        tankKnown[key] = tank.currentFuelAmount;
    }

    private static string TankKey(MinitrainFuelTank tank)
    {
        if (tank == null) return null;
        try
        {
            string guid = SaveController.GetObjectGUID(tank);
            return string.IsNullOrEmpty(guid) || guid.IndexOf('|') >= 0 || guid.Length > MachineWire.MaxKey ? null : guid;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static MinitrainFuelTank FindTank(string key)
    {
        try
        {
            MinitrainFuelTank tank = SaveController.GetObjectByGUID(key, typeof(MinitrainFuelTank)) as MinitrainFuelTank;
            if (tank != null) return tank;
        }
        catch (Exception)
        {
        }
        for (int i = 0; i < tanks.Count; i++)
        {
            if (tanks[i] != null && TankKey(tanks[i]) == key) return tanks[i];
        }
        return null;
    }
}
