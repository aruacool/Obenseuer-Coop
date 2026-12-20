using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Guest half of the renovation protocol. Wired through RenovationGuard (the button), RenovationSync
// (the channel) and Plugin (tick and reset).
internal static class RenovationGuestFlow
{
    private static readonly FieldInfo UpgradeField = AccessTools.Field(typeof(UpgradeUI), "upgrade");
    private static readonly FieldInfo ApartmentField = AccessTools.Field(typeof(UpgradeUI), "apartment");
    private static readonly FieldInfo FinalField = AccessTools.Field(typeof(UpgradeUI), "finalPayment");
    private static readonly FieldInfo GeneralField = AccessTools.Field(typeof(UpgradeUI), "tenementUpgrade");
    private static readonly FieldInfo CantField = AccessTools.Field(typeof(UpgradeUI), "cantUpgrade");
    private static readonly FieldInfo CurrentField = AccessTools.Field(typeof(UpgradeUI), "current");
    private static readonly FieldInfo LockedField = AccessTools.Field(typeof(UpgradeUI), "locked");
    private static bool installed;
    private static bool pin;
    private static bool staging;
    private static bool checkedJournal;
    private static bool paidSent;
    private static bool cancelling;
    private static bool uncertain;
    private static string world;
    private static string requestText;
    private static RenovationMessage request;
    private static RenovationGuestRecord charged;
    private static UpgradeUI pendingUi;
    private static TenementContractor pendingContractor;
    private static float nextSend;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".renovationguest");
        try
        {
            if (UpgradeField == null || ApartmentField == null || FinalField == null || GeneralField == null || CantField == null || CurrentField == null || LockedField == null) return false;
            MethodInfo capture = AccessTools.Method(typeof(GuestProfile), "Capture", new[] { typeof(string) });
            MethodInfo stage = AccessTools.Method(typeof(GuestProfile), "Stage", new[] { typeof(byte[]), typeof(string) });
            if (capture == null || stage == null) return false;
            harmony.Patch(capture, prefix: new HarmonyMethod(typeof(RenovationGuestFlow), "CapturePrefix"));
            harmony.Patch(stage, prefix: new HarmonyMethod(typeof(RenovationGuestFlow), "StagePrefix"));
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            CoopLog.Once("RenovationGuestFlow.Install", e);
            return false;
        }
    }

    public static bool CapturePrefix() { return !pin; }
    public static bool StagePrefix() { return !pin || staging; }

    // The guard owns the actual UpgradeUI prefix. It can delegate here only after the whole
    // protocol is wired and reviewed; false always stops the guest's local game action.
    public static bool OnButton(UpgradeUI ui)
    {
        if (!GuestSession.InHostWorld) return true;
        try
        {
            if (!installed || !Session.IsGuest || !GuestSession.Loaded || !TenementState.Healthy || request != null || ExistingJournal())
            {
                GuestGate.Notice("renovation", "A renovation is unavailable or still awaiting the host");
                return false;
            }
            TenementController controller = TenementController.instance;
            TenementUpgrade upgrade = ui == null ? null : UpgradeField.GetValue(ui) as TenementUpgrade;
            TenementApartment apartment = ui == null ? null : ApartmentField.GetValue(ui) as TenementApartment;
            bool final = ui != null && (bool)FinalField.GetValue(ui);
            bool general = ui != null && (bool)GeneralField.GetValue(ui);
            bool cant = ui == null || (bool)CantField.GetValue(ui);
            bool current = ui != null && (bool)CurrentField.GetValue(ui);
            GameObject locked = ui == null ? null : LockedField.GetValue(ui) as GameObject;
            TenementContractor contractor = controller == null ? null : controller.currentContractor;
            if (controller == null || !controller.contractorOpen || contractor == null || string.IsNullOrEmpty(contractor.addressableAssetPath) || upgrade == null || string.IsNullOrEmpty(upgrade.Id) || (!general && apartment == null) || locked == null || locked.activeInHierarchy || cant || (current && !final))
            {
                GuestGate.Notice("renovation", "This renovation cannot be started here");
                return false;
            }
            int apartmentId = general ? 0 : apartment.apartmentNumber;
            string id = Guid.NewGuid().ToString("N");
            string target = apartmentId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + upgrade.Id;
            string text = RenovationWire.Request(id, Session.Me, target, contractor.addressableAssetPath, final);
            RenovationMessage parsed;
            if (!RenovationWire.TryParse(text, out parsed)) return false;
            request = parsed;
            requestText = text;
            pendingUi = ui;
            pendingContractor = contractor;
            world = GuestSession.WorldId;
            nextSend = Time.unscaledTime + 3f;
            if (!Session.Send(Session.HostId, RenovationWire.Channel, text, true))
            {
                Clear();
                GuestGate.Notice("renovation", "Could not reach the host; try again");
            }
            else GuestGate.Notice("renovation", "Asking the host about this renovation");
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationGuestFlow.OnButton", e);
            Clear();
        }
        return false;
    }

    public static void Handle(ulong peer, RenovationMessage message, string text)
    {
        try
        {
            if (!Session.IsGuest || peer != Session.HostId || message == null || message.Actor != Session.Me || request == null || message.Id != request.Id) return;
            if (message.Kind == "QUOTE" && charged == null && !cancelling && !uncertain)
            {
                if (!RenovationCost.MatchesStage(request, message)) return;
                RenovationGuestRecord record;
                RenovationChargeOutcome outcome = RenovationChargeGame.Charge(requestText, text, out record);
                if (outcome == RenovationChargeOutcome.Refused)
                {
                    cancelling = true;
                    Session.Send(Session.HostId, RenovationWire.Channel, RenovationWire.Cancel(request.Id, Session.Me), true);
                    string cause = string.IsNullOrEmpty(RenovationChargeGame.Why) ? "" : ": " + RenovationChargeGame.Why;
                    CoopLog.Log.Info("coop: the renovation payment was refused" + cause);
                    GuestGate.Notice("renovation-refused", "You could not pay for this renovation" + cause);
                    return;
                }
                if (outcome != RenovationChargeOutcome.Charged || record == null)
                {
                    uncertain = true;
                    GuestGate.Notice("renovation", "The payment is unresolved; do not retry");
                    return;
                }
                charged = record;
                pin = true;
                staging = true;
                try { GuestProfile.Stage(charged.ChargedProfile, "renovation payment"); }
                finally { staging = false; }
                GuestProfile.Send("renovation payment");
                nextSend = Time.unscaledTime + 3f;
                GuestGate.Notice("renovation", "Sending your paid profile to the host");
            }
            else if (message.Kind == "VERIFIED" && charged != null)
            {
                if (charged.Stage == RenovationGuestStage.Charged)
                {
                    charged.Stage = RenovationGuestStage.HostStored;
                    if (!SaveJournal(charged))
                    {
                        charged.Stage = RenovationGuestStage.Charged;
                        GuestGate.Notice("renovation", "Payment verification could not be recorded; do not retry");
                        return;
                    }
                }
                pin = false;
                GuestProfile.FlushNow("renovation payment verified");
                CloseMenu();
                paidSent = true;
                GuestGate.Notice("renovation", "Payment received; the host must save to finish");
            }
            else if (message.Kind == "RESULT")
            {
                if (!message.Accepted)
                {
                    if (charged != null) return;
                    // The answer to this game's own cancel after a refused payment: that reason was already shown.
                    if (cancelling)
                    {
                        Clear();
                        CoopLog.Log.Info("coop: the host confirmed the cancelled renovation");
                        return;
                    }
                    Clear();
                    // Its own kind: an answer right after "Asking the host" must not be held back with it.
                    string why = string.IsNullOrEmpty(message.Reason) ? "" : ": " + message.Reason;
                    CoopLog.Log.Info("coop: the host refused the renovation" + why);
                    GuestGate.Notice("renovation-refused", "The host refused the renovation" + why);
                }
                else if (charged != null && RemoveJournal(charged))
                {
                    CloseMenu();
                    Clear();
                    GuestGate.Notice("renovation", "Renovation saved by the host");
                }
            }
        }
        catch (Exception e) { CoopLog.Once("RenovationGuestFlow.Handle", e); }
    }

    public static void Tick()
    {
        try
        {
            if (!Session.IsGuest || !GuestSession.Loaded || !GuestSession.InHostWorld)
            {
                Clear();
                checkedJournal = false;
                return;
            }
            if (!checkedJournal)
            {
                checkedJournal = true;
                ResumeJournal();
            }
            if (request == null || GuestSession.WorldId != world || Time.unscaledTime < nextSend) return;
            nextSend = Time.unscaledTime + 3f;
            if (uncertain) return;
            if (cancelling) Session.Send(Session.HostId, RenovationWire.Channel, RenovationWire.Cancel(request.Id, Session.Me), true);
            else if (charged == null) Session.Send(Session.HostId, RenovationWire.Channel, requestText, true);
            else if (pin)
            {
                if (GuestProfile.Receipts.Confirmed(request.Id) && GuestProfile.LastAck == GuestProfile.Sha256(charged.ChargedProfile))
                    Session.Send(Session.HostId, RenovationWire.Channel, RenovationWire.Paid(request.Id, Session.Me, RenovationGuestJournal.Hash(charged.ChargedProfile)), true);
                else GuestProfile.Send("renovation retry");
            }
            else if (paidSent)
                Session.Send(Session.HostId, RenovationWire.Channel, RenovationWire.Paid(request.Id, Session.Me, RenovationGuestJournal.Hash(charged.ChargedProfile)), true);
        }
        catch (Exception e) { CoopLog.Once("RenovationGuestFlow.Tick", e); }
    }

    public static void Reset()
    {
        pin = false;
        checkedJournal = false;
        Clear();
    }

    private static void ResumeJournal()
    {
        string path;
        RenovationGuestRecord record;
        if (!JournalPath(out path) || !File.Exists(path)) return;
        RenovationMessage saved;
        if (RenovationGuestJournal.Load(path, out record) && RenovationWire.TryParse(record.Request, out saved) && saved.Actor == Session.Me &&
            record.Stage == RenovationGuestStage.Charged && !GuestProfile.Receipts.Contains(saved.Id))
        {
            // The profile this guest got back has no receipt: the paid profile never reached the host,
            // so the wallet and items are as they were before paying. Nothing was spent.
            try
            {
                File.Delete(path);
                Session.Send(Session.HostId, RenovationWire.Channel, RenovationWire.Cancel(saved.Id, Session.Me), true);
                CoopLog.Log.Info("coop: renovation " + saved.Id + " was paid while disconnected and never reached the host; dropped, nothing was spent");
                GuestGate.Notice("renovation", "Your unfinished renovation was not paid, nothing was spent");
            }
            catch (Exception e) { CoopLog.Once("RenovationGuestFlow.DropUnsent", e); }
            return;
        }
        if (!RenovationGuestJournal.Load(path, out record) || !RenovationWire.TryParse(record.Request, out saved) || saved.Actor != Session.Me || !GuestProfile.Receipts.Contains(saved.Id))
        {
            GuestGate.Notice("renovation", "An unfinished renovation needs recovery; do not retry it");
            return;
        }
        request = saved;
        requestText = record.Request;
        charged = record;
        world = GuestSession.WorldId;
        paidSent = true;
        nextSend = 0f;
        // Never upload the journal's older profile after reconnect: it could overwrite later play.
        GuestGate.Notice("renovation", "Checking an unfinished renovation with the host");
    }

    private static bool ExistingJournal() { string path; return JournalPath(out path) && File.Exists(path); }
    private static bool JournalPath(out string path)
    {
        path = null;
        string folder;
        if (!GuestWorld.PathOk(GuestSession.Folder, out folder)) return false;
        path = Path.Combine(folder, "renovation-guest.pending");
        return true;
    }
    private static bool SaveJournal(RenovationGuestRecord record) { string path; return JournalPath(out path) && RenovationGuestJournal.Save(path, record); }
    private static bool RemoveJournal(RenovationGuestRecord record)
    {
        try
        {
            string path;
            RenovationGuestRecord existing;
            if (!JournalPath(out path) || !RenovationGuestJournal.Load(path, out existing) || existing.Request != record.Request || RenovationGuestJournal.Hash(existing.ChargedProfile) != RenovationGuestJournal.Hash(record.ChargedProfile)) return false;
            File.Delete(path);
            return !File.Exists(path);
        }
        catch (Exception e) { CoopLog.Once("RenovationGuestFlow.RemoveJournal", e); return false; }
    }
    private static void CloseMenu()
    {
        TenementController controller = TenementController.instance;
        if (controller == null || pendingUi == null || !pendingUi.gameObject.activeInHierarchy || controller.currentContractor != pendingContractor) return;
        controller.RemoveContractor();
        if (GameUIController.instance != null) GameUIController.instance.HideGameMenu(true);
    }
    private static void Clear()
    {
        pin = false;
        staging = false;
        paidSent = false;
        cancelling = false;
        uncertain = false;
        request = null;
        requestText = null;
        charged = null;
        pendingUi = null;
        pendingContractor = null;
        world = null;
        nextSend = 0f;
    }
}
