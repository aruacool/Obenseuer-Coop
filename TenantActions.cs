using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// The tenement is owned by the host even when another player holds the scene.
// Only the three player-facing buttons are intercepted; scripted tenant events remain game-owned.
internal static class TenantActions
{
    private static readonly FieldInfo ApartmentField = AccessTools.Field(typeof(ApartmentRentUI), "apartment");
    private static readonly FieldInfo ResidentField = AccessTools.Field(typeof(TenementController), "currentResident");
    private static readonly FieldInfo SceneResidentsField = AccessTools.Field(typeof(TenementController), "currentSceneResidents");
    private static readonly FieldInfo RentTaskField = AccessTools.Field(typeof(TenementController), "rentApartment");
    private static readonly Dictionary<ulong, int> seen = new Dictionary<ulong, int>();
    private static int sequence;
    private static bool installed;
    private static bool registered;
    private static int pendingSequence;
    private static string pendingAction;
    private static TenementController pendingController;
    private static TenementResident pendingResident;
    private static ApartmentRentUI pendingUi;
    private static float pendingAt;
    public static bool Ready { get { return installed && registered; } }

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".tenantactions");
        try
        {
            if (ApartmentField == null || ResidentField == null || SceneResidentsField == null || RentTaskField == null) throw new MissingFieldException("tenant UI fields missing");
            Patch(harmony, "OnRentButtonPressed", "RentPrefix");
            Patch(harmony, "OnEvictButtonPressed", "EvictPrefix");
            Patch(harmony, "OnCancelEvictButtonPressed", "CancelPrefix");
            MethodInfo fade = AccessTools.Method(typeof(TenementController), "RentFade", new[] { typeof(TenementResident) });
            if (fade == null) throw new MissingMethodException("TenementController", "RentFade");
            harmony.Patch(fade, prefix: new HarmonyMethod(typeof(TenantActions), "RentFadePrefix"));
            Lobby.MemberLeft += OnMemberLeft;
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            CoopLog.Once("TenantActions.Install", e);
            return false;
        }
    }

    private static void Patch(Harmony harmony, string method, string prefix)
    {
        MethodInfo original = AccessTools.Method(typeof(ApartmentRentUI), method, Type.EmptyTypes);
        if (original == null) throw new MissingMethodException("ApartmentRentUI", method);
        harmony.Patch(original, prefix: new HarmonyMethod(typeof(TenantActions), prefix));
    }

    public static bool Register()
    {
        if (registered) return true;
        registered = Session.Register(TenantActionWire.Channel, Handle);
        return registered;
    }

    public static void Reset() { seen.Clear(); ClearPending(); }

    private static void OnMemberLeft(ulong peer) { seen.Remove(peer); }

    public static bool RentPrefix(ApartmentRentUI __instance) { return OnButton(__instance, "R"); }
    public static bool EvictPrefix(ApartmentRentUI __instance) { return OnButton(__instance, "E"); }
    public static bool CancelPrefix(ApartmentRentUI __instance) { return OnButton(__instance, "C"); }

    public static bool RentFadePrefix(TenementController __instance, TenementResident resident, ref IEnumerator __result)
    {
        if (!TenantRemoteScope.Active) return true;
        __result = RemoteRentEffects(__instance, resident);
        return false;
    }

    // The game's RentFade closes and disables the local player's controls for five seconds.
    // A guest's request runs on the host, so keep its world/NPC and quest effects but not that UI.
    private static IEnumerator RemoteRentEffects(TenementController controller, TenementResident resident)
    {
        yield return null;
        if (controller == null || resident == null || resident.resident == null) yield break;
        try
        {
            Dictionary<TenementResident, NPCInfo> scene = SceneResidentsField.GetValue(controller) as Dictionary<TenementResident, NPCInfo>;
            NPCInfo local;
            if (scene != null && scene.TryGetValue(resident, out local))
            {
                if (local != null) local.HideRentedResident();
                scene.Remove(resident);
            }
            HideResidentProperty.UpdateForCharacter(resident.resident.ID);
            if (resident.otherResidents != null && NPCManager.instance != null)
            {
                foreach (NPC.NPCReference other in resident.otherResidents)
                {
                    if (other == null) continue;
                    NPCInfo npc = NPCManager.instance.FindNpcById(other.ID);
                    if (npc != null) npc.HideRentedResident();
                }
            }
            EditTask task = RentTaskField.GetValue(controller) as EditTask;
            if (task != null && task.ObjectiveIsActive()) task.MarkObjectiveAsFinished();
        }
        catch (Exception e) { CoopLog.Once("TenantActions.RemoteRentEffects", e); }
    }

    private static bool OnButton(ApartmentRentUI ui, string action)
    {
        if (!GuestSession.InHostWorld) return true;
        if (!Session.IsGuest)
        {
            GuestGate.Notice("tenant", "Waiting for the host");
            return false;
        }
        try
        {
            if (pendingSequence != 0 && Time.unscaledTime - pendingAt < 20f)
            {
                GuestGate.Notice("tenant", "Waiting for the host to answer");
                return false;
            }
            ClearPending();
            TenementController controller = TenementController.instance;
            TenementApartment apartment = ui == null ? null : ApartmentField.GetValue(ui) as TenementApartment;
            TenementResident resident = action == "R" && controller != null ? ResidentField.GetValue(controller) as TenementResident : (apartment == null ? null : apartment.resident);
            if (!registered || !TenementState.Healthy || controller == null || apartment == null || apartment.apartmentNumber < 2 || resident == null || resident.resident == null || resident.resident.ID <= 0 || Session.HostId == 0UL)
            {
                GuestGate.Notice("tenant", "Tenant action is unavailable right now");
                return false;
            }
            if (sequence == int.MaxValue) sequence = 0;
            sequence++;
            pendingSequence = sequence;
            pendingAction = action;
            pendingController = controller;
            pendingResident = resident;
            pendingUi = ui;
            pendingAt = Time.unscaledTime;
            if (!Session.Send(Session.HostId, TenantActionWire.Channel, TenantActionWire.Request(action, sequence, apartment.apartmentNumber, resident.resident.ID), true))
            {
                ClearPending();
                GuestGate.Notice("tenant", "Could not reach the host; try again");
                return false;
            }
            GuestGate.Notice("tenant", "Asking the host to update the tenant");
        }
        catch (Exception e)
        {
            CoopLog.Once("TenantActions.OnButton", e);
            GuestGate.Notice("tenant", "Tenant action is unavailable right now");
        }
        return false;
    }

    public static void Handle(ulong peer, string text)
    {
        try
        {
            if (!Session.IsInLobby || !Session.Peers.Contains(peer)) return;
            if (Session.IsGuest)
            {
                int answer;
                bool accepted;
                if (peer != Session.HostId || !TenantActionWire.TryResponse(text, out answer, out accepted) || pendingSequence != answer) return;
                if (accepted && pendingAction == "R") ClosePendingRent();
                ClearPending();
                GuestGate.Notice("tenant", accepted ? "Tenant updated" : "Tenant change refused; the tenement may have changed");
                return;
            }
            TenantActionMessage message;
            if (!Session.IsHost || !TenantActionWire.TryParse(text, out message)) return;
            int last;
            if (seen.TryGetValue(peer, out last) && message.Sequence <= last) return;
            seen[peer] = message.Sequence;
            bool ok = Apply(message);
            Session.Send(peer, TenantActionWire.Channel, TenantActionWire.Response(message.Sequence, ok), true);
            if (ok) TenementState.Touch();
        }
        catch (Exception e) { CoopLog.Once("TenantActions.Handle", e); }
    }

    private static void ClosePendingRent()
    {
        TenementController controller = TenementController.instance;
        if (controller == null || controller != pendingController || pendingUi == null || !pendingUi.gameObject.activeInHierarchy) return;
        if (ResidentField.GetValue(controller) as TenementResident != pendingResident) return;
        controller.RemoveResident();
        if (GameUIController.instance != null) GameUIController.instance.HideGameMenu(true);
    }

    private static void ClearPending()
    {
        pendingSequence = 0;
        pendingAction = null;
        pendingController = null;
        pendingResident = null;
        pendingUi = null;
        pendingAt = 0f;
    }

    private static bool Apply(TenantActionMessage message)
    {
        TenementController controller = TenementController.instance;
        if (controller == null || SaveData.Busy || controller.blueprintManager == null) return false;
        TenementApartment apartment = controller.GetApartmentFromNumber(message.Apartment);
        if (apartment == null || apartment.apartmentNumber == 1) return false;
        if (message.Action == "R") return TenantRemoteScope.Run(delegate { return Tenants.Rent(Plugin.PluginGuid, message.Resident, message.Apartment, 18f, false); });
        if (apartment.resident == null || apartment.resident.resident == null || apartment.resident.resident.ID != message.Resident) return false;
        if (message.Action == "E")
        {
            if (apartment.evictionStarted || apartment.resident.disableEvictButton) return false;
            controller.StartEviction(apartment, 18f);
            return apartment.evictionStarted;
        }
        if (message.Action == "C")
        {
            if (!apartment.evictionStarted) return false;
            controller.CancelEviction(apartment);
            return !apartment.evictionStarted;
        }
        return false;
    }
}
