using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// Host-owned snapshot of the game's tenement controller. The framework's generic Apply invokes
// OnLoadingGame, while the controller implements OnLoadingGamePrimary; redirect only our scoped
// apply to that game's own primary loader so that its apartment and general prefabs refresh.
internal static class TenementState
{
    public const string Channel = "tenement-state";
    private const float SnapshotInterval = 10f;
    private const string BlobName = TenementWire.Blob;
    private static readonly MethodInfo Primary = AccessTools.Method(typeof(TenementController), "OnLoadingGamePrimary", Type.EmptyTypes);
    private static readonly FieldInfo ResidentEvents = AccessTools.Field(typeof(TenementEventController), "tenementEvents");
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly TenementDelivery delivery = new TenementDelivery();
    private static readonly TenementInbox inbox = new TenementInbox();
    private static bool applying;
    private static bool installed;
    private static float nextSend;
    private static string lastWorld;
    private static string lastSignature;
    private static bool faulted;
    private static bool registered;
    private static float nextRequest;

    public static bool Ready { get { return registered && installed; } }
    public static bool Applying { get { return applying; } }
    public static bool Healthy { get { return !GuestSession.InHostWorld || (Session.IsGuest && Session.IsInLobby && GuestSession.Loaded && Ready && !faulted && inbox.Received >= 0); } }

    public static bool Register()
    {
        if (registered) return true;
        registered = Session.Register(Channel, Handle);
        return registered;
    }

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".tenement-state");
        try
        {
            MethodInfo load = AccessTools.Method(typeof(SavableScript), "OnLoadingGame", Type.EmptyTypes);
            MethodInfo progress = AccessTools.Method(typeof(TenementController), "UpdateProgesses", new[] { typeof(int) });
            MethodInfo evictions = AccessTools.Method(typeof(TenementController), "UpdateEvictions", new[] { typeof(int) });
            if (load == null || Primary == null || progress == null || evictions == null || ResidentEvents == null) throw new MissingMethodException("tenement save/load or timer methods");
            harmony.Patch(load, prefix: new HarmonyMethod(typeof(TenementState), "LoadPrefix"));
            harmony.Patch(progress, prefix: new HarmonyMethod(typeof(TenementState), "ProgressPrefix"));
            harmony.Patch(evictions, prefix: new HarmonyMethod(typeof(TenementState), "EvictionPrefix"));
            TenementParts.Install(harmony);
            Watch(harmony, typeof(TenementController), "StartUpgrade", new[] { typeof(TenementUpgradeProgress), typeof(bool) });
            Watch(harmony, typeof(TenementController), "OnUpgradeDone", new[] { typeof(TenementUpgradeProgress) });
            Watch(harmony, typeof(TenementController), "RentApartment", new[] { typeof(TenementResident), typeof(TenementApartment), typeof(float), typeof(bool) });
            Watch(harmony, typeof(TenementController), "StartEviction", new[] { typeof(TenementApartment), typeof(float) });
            Watch(harmony, typeof(TenementController), "CancelEviction", new[] { typeof(TenementApartment) });
            Watch(harmony, typeof(TenementController), "EvictResident", new[] { typeof(TenementApartment), typeof(bool), typeof(bool), typeof(bool) });
            Watch(harmony, typeof(TenementController), "MoveResident", new[] { typeof(TenementApartment) });
            Watch(harmony, typeof(TenementUpgradeProgress), "FinishUpgrade", new[] { typeof(bool) });
            NetBlob.Received += OnBlob;
            Lobby.MemberLeft += OnMemberLeft;
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            CoopLog.Once("TenementState.Install", e);
            return false;
        }
    }

    public static bool LoadPrefix(SavableScript __instance, ref bool __result)
    {
        if (!applying || __instance != TenementController.instance) return true;
        TenementController controller = TenementController.instance;
        List<TenementUpgradeProgress> oldProgress = controller.currentUpgradeProgresses;
        List<TenementEvents> events = TenementEventController.instance == null ? null : ResidentEvents.GetValue(TenementEventController.instance) as List<TenementEvents>;
        List<TenementEvents> removed = new List<TenementEvents>();
        if (events != null && controller.apartments != null)
        {
            foreach (TenementApartment apartment in controller.apartments)
            {
                if (apartment == null || apartment.resident == null || apartment.resident.tenementEvents == null) continue;
                TenementEvents entry = apartment.resident.tenementEvents;
                if (events.Remove(entry)) removed.Add(entry);
            }
        }
        // The game's primary loader appends reconstructed progress to this non-serialized list.
        // On an ordinary game load it starts empty; repeated in-session loads must do the same.
        controller.currentUpgradeProgresses = new List<TenementUpgradeProgress>();
        try
        {
            __result = (bool)Primary.Invoke(__instance, null);
            if (!__result)
            {
                controller.currentUpgradeProgresses = oldProgress;
                if (events != null) foreach (TenementEvents entry in removed) if (!events.Contains(entry)) events.Add(entry);
            }
        }
        catch
        {
            controller.currentUpgradeProgresses = oldProgress;
            if (events != null) foreach (TenementEvents entry in removed) if (!events.Contains(entry)) events.Add(entry);
            throw;
        }
        return false;
    }

    public static bool ProgressPrefix(TenementController __instance, int sec)
    {
        if (!GuestSession.InHostWorld) return true;
        if (sec <= 0 || __instance == null || __instance.currentUpgradeProgresses == null) return false;
        try
        {
            foreach (TenementUpgradeProgress progress in __instance.currentUpgradeProgresses)
            {
                if (progress == null) continue;
                int left = progress.TimeSecondsLeft;
                if (left > 0) progress.TimeSecondsLeft = TenementWire.Remaining(left, sec);
            }
        }
        catch (Exception e) { CoopLog.Once("TenementState.ProgressPrefix", e); }
        return false;
    }

    public static bool EvictionPrefix(TenementController __instance, int sec)
    {
        if (!GuestSession.InHostWorld) return true;
        if (sec <= 0 || __instance == null || __instance.apartments == null) return false;
        foreach (TenementApartment apartment in __instance.apartments)
        {
            if (apartment == null) continue;
            if (apartment.moveStarted) apartment.moveSecondsLeft = TenementWire.Remaining(apartment.moveSecondsLeft, sec);
            if (apartment.evictionStarted) apartment.evictionSecondsLeft = TenementWire.Remaining(apartment.evictionSecondsLeft, sec);
        }
        return false;
    }

    private static void Watch(Harmony harmony, Type type, string name, Type[] args)
    {
        MethodInfo method = AccessTools.Method(type, name, args);
        if (method == null) throw new MissingMethodException(type.Name, name);
        harmony.Patch(method, postfix: new HarmonyMethod(typeof(TenementState), "Touch"));
    }

    public static void Reset()
    {
        nextSend = 0f;
        delivery.Reset();
        inbox.Reset();
        lastWorld = null;
        lastSignature = null;
        faulted = false;
        nextRequest = 0f;
        applying = false;
    }

    // A scene/world reload replaces the guest controller even when the lobby remains open.
    public static void Resync()
    {
        inbox.Reset();
        nextRequest = 0f;
    }

    public static void Touch()
    {
        if (Session.IsHost) nextSend = 0f;
    }

    public static void Tick()
    {
        try
        {
            if (!installed || !registered || !Session.IsInLobby) return;
            TenementController controller = TenementController.instance;
            if (controller == null || controller.general == null || controller.apartments == null || TenementEventController.instance == null || SaveData.Busy || SaveController.Loading || !Session.LocalInWorld) return;
            if (Session.IsHost)
            {
                if (Time.unscaledTime < nextSend || Session.Peers.Count == 0) return;
                nextSend = Time.unscaledTime + SnapshotInterval;
                Broadcast(controller);
            }
            else if (!faulted && GuestSession.InHostWorld && GuestSession.Loaded)
            {
                if (inbox.Received < 0 && Time.unscaledTime >= nextRequest)
                {
                    nextRequest = Time.unscaledTime + SnapshotInterval;
                    Session.Send(Session.HostId, Channel, "REQ|" + GuestSession.WorldId, true);
                }
                if (inbox.PendingJson != null && !controller.contractorOpen && !controller.residentOpen) Apply(controller);
            }
        }
        catch (Exception e) { CoopLog.Once("TenementState.Tick", e); }
    }

    private static void Broadcast(TenementController controller)
    {
        string world = Session.WorldIdFor(Session.WorldSlot);
        if (string.IsNullOrEmpty(world)) return;
        if (world != lastWorld) { lastWorld = world; lastSignature = null; delivery.Reset(); }
        string guid = SaveController.GetObjectGUID(controller);
        if (string.IsNullOrEmpty(guid)) return;
        string signature = Signature(controller);
        if (signature == null) return;
        signature = guid + "\n" + signature;
        bool changed = signature != lastSignature;
        if (!changed) SendTimers(controller, world);
        bool owes = changed;
        if (!owes) foreach (ulong peer in Session.Peers) if (delivery.Owes(peer)) { owes = true; break; }
        if (!owes) return;
        string json = SaveData.Capture(controller);
        int revision = changed ? delivery.Revision + 1 : delivery.Revision;
        string payload = TenementWire.Snapshot(revision, world, guid, json);
        if (payload == null) { CoopLog.Once("TenementState.capture", "coop: tenement snapshot could not be captured"); return; }
        if (changed)
        {
            if (!delivery.Update(signature)) return;
            lastSignature = signature;
        }
        byte[] data = Utf8.GetBytes(payload);
        foreach (ulong peer in Session.Peers)
        {
            if (!delivery.Owes(peer)) continue;
            if (NetBlob.Send(peer, Plugin.PluginGuid, BlobName, data) < 0)
                CoopLog.Once("TenementState.send", "coop: tenement state could not be sent");
        }
    }

    private static string ProgressKey(TenementUpgradeProgress progress)
    {
        if (progress == null || progress.upgrade == null || string.IsNullOrEmpty(progress.upgrade.Id)) return null;
        int apartment = progress.generalUpgrade ? 0 : progress.apartmentNumber;
        return "upgrade/" + apartment.ToString(CultureInfo.InvariantCulture) + "/" + progress.upgrade.Id;
    }

    private static void SendTimers(TenementController controller, string world)
    {
        if (controller.currentUpgradeProgresses != null)
            foreach (TenementUpgradeProgress progress in controller.currentUpgradeProgresses)
                if (progress != null && !progress.upgradeReady)
                    SendTimer(world, ProgressKey(progress), progress.TimeSecondsLeft);
        foreach (TenementApartment apartment in controller.apartments)
        {
            if (apartment == null) continue;
            string number = apartment.apartmentNumber.ToString(CultureInfo.InvariantCulture);
            if (apartment.evictionStarted) SendTimer(world, "eviction/" + number, apartment.evictionSecondsLeft);
            if (apartment.moveStarted) SendTimer(world, "move/" + number, apartment.moveSecondsLeft);
        }
    }

    private static void SendTimer(string world, string key, int seconds)
    {
        string text = TenementWire.Timer(world, delivery.Revision, key, seconds);
        if (text != null) Session.SendAll(Channel, text, true);
    }

    private static void CorrectTimer(string text)
    {
        string key;
        int seconds;
        if (!Healthy || inbox.PendingJson != null || SaveData.Busy || SaveController.Loading ||
            !TenementWire.TryReadTimer(text, GuestSession.WorldId, inbox.Received, out key, out seconds)) return;
        TenementController controller = TenementController.instance;
        if (controller == null) return;
        if (key.StartsWith("upgrade/", StringComparison.Ordinal))
        {
            if (controller.currentUpgradeProgresses == null) return;
            foreach (TenementUpgradeProgress progress in controller.currentUpgradeProgresses)
                if (progress != null && !progress.upgradeReady && ProgressKey(progress) == key)
                {
                    progress.TimeSecondsLeft = seconds;
                    return;
                }
            return;
        }
        if (controller.apartments == null) return;
        foreach (TenementApartment apartment in controller.apartments)
        {
            if (apartment == null) continue;
            string number = apartment.apartmentNumber.ToString(CultureInfo.InvariantCulture);
            if (apartment.evictionStarted && key == "eviction/" + number) { apartment.evictionSecondsLeft = seconds; return; }
            if (apartment.moveStarted && key == "move/" + number) { apartment.moveSecondsLeft = seconds; return; }
        }
    }

    private static string Signature(TenementController controller)
    {
        List<string> parts = new List<string>();
        List<RenovationInfo> renovations = Renovations.All();
        if (renovations == null || renovations.Count == 0) return null;
        foreach (RenovationInfo info in renovations)
            if (info != null) parts.Add("upgrade:" + info.Id + ":" + ((int)info.State).ToString(CultureInfo.InvariantCulture));
        AppendFields(parts, "general", controller.general);
        foreach (TenementApartment apartment in controller.apartments)
        {
            if (apartment == null) continue;
            string prefix = "apartment:" + apartment.apartmentNumber.ToString(CultureInfo.InvariantCulture);
            AppendFields(parts, prefix, apartment);
            if (apartment.resident != null && apartment.resident.resident != null)
                parts.Add(prefix + ":resident:" + apartment.resident.resident.ID.ToString(CultureInfo.InvariantCulture));
            if (apartment.type != null)
            {
                parts.Add(prefix + ":type:" + apartment.type.name);
                AppendFields(parts, prefix + ":type", apartment.type);
            }
            parts.Add(prefix + ":deposit:" + apartment.deposit.OC.ToString(CultureInfo.InvariantCulture) + ":" + apartment.deposit.RM.ToString("R", CultureInfo.InvariantCulture));
        }
        parts.Sort(StringComparer.Ordinal);
        return string.Join("\n", parts.ToArray());
    }

    private static void AppendFields(List<string> parts, string prefix, object target)
    {
        if (target == null) return;
        foreach (FieldInfo field in target.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (field.Name == "moveSecondsLeft" || field.Name == "evictionSecondsLeft") continue;
            Type type = field.FieldType;
            if (type != typeof(int) && type != typeof(bool) && !type.IsEnum) continue;
            object value = field.GetValue(target);
            parts.Add(prefix + ":" + field.Name + ":" + Convert.ToString(value, CultureInfo.InvariantCulture));
        }
    }

    private static void OnMemberLeft(ulong peer) { delivery.Forget(peer); }

    public static void Handle(ulong peer, string text)
    {
        try
        {
            if (Session.IsGuest && Session.IsInLobby && peer == Session.HostId && GuestSession.Loaded)
            {
                CorrectTimer(text);
                return;
            }
            if (!Session.IsHost || !Session.IsInLobby || !Session.Peers.Contains(peer) || string.IsNullOrEmpty(text) || text.Length > 180) return;
            bool request, ok;
            string world;
            int revision;
            if (!TenementWire.TryControl(text, out request, out world, out revision, out ok) || world != lastWorld) return;
            if (request)
            {
                delivery.Forget(peer);
                Touch();
                return;
            }
            if (revision != delivery.Revision) return;
            delivery.Acknowledge(peer, revision);
            if (!ok) CoopLog.Log.Error("coop: guest " + peer + " could not safely load tenement state " + revision);
        }
        catch (Exception e) { CoopLog.Once("TenementState.Handle", e); }
    }

    private static void Ack(int revision, bool ok)
    {
        if (!Session.IsGuest || Session.HostId == 0) return;
        Session.Send(Session.HostId, Channel, "ACK|" + GuestSession.WorldId + "|" + revision.ToString(CultureInfo.InvariantCulture) + "|" + (ok ? "1" : "0"), true);
    }

    private static void OnBlob(ulong peer, string modId, string name, byte[] data)
    {
        try
        {
            if (modId != Plugin.PluginGuid || name != BlobName || Session.IsHost || peer != Session.HostId || !GuestSession.InHostWorld || data == null || data.Length > 4000000) return;
            int rev;
            string world, guid, json;
            if (!TenementWire.TrySnapshot(Utf8.GetString(data), out rev, out world, out guid, out json)) return;
            if (world != GuestSession.WorldId) return;
            if (faulted) { Ack(rev, false); return; }
            TenementInboxResult result = inbox.Receive(rev, guid, json);
            if (result == TenementInboxResult.Acknowledge) Ack(rev, true);
            else if (result == TenementInboxResult.Conflict) Fail("the controller id changed within a snapshot revision");
        }
        catch (Exception e) { CoopLog.Once("TenementState.OnBlob", e); }
    }

    private static void Apply(TenementController controller)
    {
        if (SaveController.GetObjectGUID(controller) != inbox.PendingGuid)
        {
            Fail("the controller id differs");
            return;
        }
        applying = true;
        TenementParts.Begin();
        bool ok;
        try { ok = SaveData.Apply(controller, inbox.PendingJson); }
        finally { applying = false; }
        if (!ok) { Fail("the game could not safely load the received state"); return; }
        int received = inbox.Applied();
        Ack(received, true);
        CoopLog.Log.Info("coop: applied host tenement state " + received + ", " + TenementParts.Summary());
    }

    private static void Fail(string reason)
    {
        int failedRevision = inbox.PendingRevision;
        faulted = true;
        inbox.ClearPending();
        CoopLog.Log.Error("coop: tenement sync stopped: " + reason + "; the game's rollback may be incomplete");
        CoopNotice.Show("tenement-failed", "Tenement sync stopped. Rejoin the host before changing the tenement.", 10f);
        Ack(failedRevision, false);
    }
}
