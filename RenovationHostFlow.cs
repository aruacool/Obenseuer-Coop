using System;
using System.Collections.Generic;
using System.IO;
using ObenseuerCore;

// Host half of the reserved/charged/applied protocol. Not registered until the caller has
// installed the matching guest flow and reviewed save-boundary and reconnect behavior.
internal static class RenovationHostFlow
{
    private static RenovationLedger ledger = new RenovationLedger();
    private static string ledgerPath;
    private static string applyingId;
    private static bool installed;
    private static bool faulted;

    public static void Install()
    {
        if (installed) return;
        SaveController.SavingDone += OnSavingDone;
        installed = true;
    }

    public static bool Busy
    {
        get
        {
            if (!Session.IsHost || !Session.IsInLobby) return false;
            return !EnsureLoaded() || ledger.Pending().Count != 0;
        }
    }

    public static void Handle(ulong peer, RenovationMessage message)
    {
        try
        {
            if (!Session.IsHost || !Session.IsInLobby || !Session.Peers.Contains(peer) || message == null || message.Actor != peer || !EnsureLoaded()) return;
            if (message.Kind == "REQ") Request(peer, message);
            else if (message.Kind == "CANCEL") Cancel(peer, message);
            else if (message.Kind == "PAID") Paid(peer, message);
        }
        catch (Exception e) { CoopLog.Once("RenovationHostFlow.Handle", e); }
    }

    private static void Request(ulong peer, RenovationMessage message)
    {
        RenovationRecord old;
        if (ledger.TryGet(message.Id, out old))
        {
            if (old.Guest == peer && old.Target == message.Target && old.Contractor == message.Contractor && old.Final == message.Final && old.Stage == RenovationStage.Reserved)
                Session.Send(peer, RenovationWire.Channel, old.Quote, true);
            else if (old.Guest == peer && old.Stage == RenovationStage.Cancelled)
                Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false), true);
            return;
        }
        string quote;
        if (!RenovationQuoteGame.TryQuote(message.Id, peer, message.Target, message.Contractor, message.Final, out quote))
        {
            Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false), true);
            return;
        }
        string before = ledger.Serialize();
        if (!ledger.Reserve(message.Id, peer, message.Target, message.Contractor, message.Final, quote))
        {
            Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false), true);
            return;
        }
        if (!Persist(before)) return;
        Session.Send(peer, RenovationWire.Channel, quote, true);
    }

    private static void Cancel(ulong peer, RenovationMessage message)
    {
        RenovationRecord record;
        if (!ledger.TryGet(message.Id, out record) || record.Guest != peer) return;
        if (record.Stage == RenovationStage.Cancelled)
        {
            Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false), true);
            return;
        }
        if (record.Stage != RenovationStage.Reserved) return;
        string before = ledger.Serialize();
        if (ledger.Cancel(message.Id) && Persist(before)) Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false), true);
    }

    private static void Paid(ulong peer, RenovationMessage message)
    {
        RenovationRecord record;
        if (!ledger.TryGet(message.Id, out record) || record.Guest != peer) return;
        if (record.Stage == RenovationStage.Applied)
        {
            if (record.ProfileHash == message.ProfileHash && AppliedInCurrentWorld(record)) Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, true), true);
            return;
        }
        if (record.Stage == RenovationStage.Executing)
        {
            if (record.ProfileHash == message.ProfileHash) Session.Send(peer, RenovationWire.Channel, RenovationWire.Verified(message.Id, peer), true);
            return;
        }
        if (record.Stage == RenovationStage.Reserved)
        {
            if (!RenovationProfileGame.Stored(peer, message.ProfileHash, message.Id)) return;
            string beforePaid = ledger.Serialize();
            if (!ledger.Paid(message.Id, message.ProfileHash) || !Persist(beforePaid)) return;
            ledger.TryGet(message.Id, out record);
        }
        if (record.Stage != RenovationStage.Paid || record.ProfileHash != message.ProfileHash) return;
        Session.Send(peer, RenovationWire.Channel, RenovationWire.Verified(message.Id, peer), true);
        string current;
        if (!RenovationQuoteGame.TryQuote(record.Id, peer, record.Target, record.Contractor, record.Final, out current) || current != record.Quote) return;
        string beforeExecuting = ledger.Serialize();
        if (!ledger.BeginApply(message.Id) || !Persist(beforeExecuting)) return;
        RenovationApplyOutcome outcome = RenovationApplyGame.Apply(record.Id, peer, record.Target, record.Contractor, record.Final, record.Quote);
        if (outcome == RenovationApplyOutcome.Applied)
        {
            applyingId = message.Id;
            GuestGate.Notice("renovation", "A guest started a renovation. Save the game to finish the transaction.");
        }
        else CoopLog.Log.Error("coop: renovation " + message.Id + " is unresolved after entering the host game action (" + outcome + ")");
    }

    private static void OnSavingDone()
    {
        try
        {
            if (!Session.IsHost || string.IsNullOrEmpty(applyingId) || !EnsureLoaded()) return;
            RenovationRecord record;
            if (!ledger.TryGet(applyingId, out record) || record.Stage != RenovationStage.Executing || !AppliedInCurrentWorld(record)) return;
            string before = ledger.Serialize();
            if (!ledger.Apply(record.Id) || !Persist(before)) return;
            applyingId = null;
            if (Session.Peers.Contains(record.Guest)) Session.Send(record.Guest, RenovationWire.Channel, RenovationWire.Result(record.Id, record.Guest, true), true);
        }
        catch (Exception e) { CoopLog.Once("RenovationHostFlow.OnSavingDone", e); }
    }

    private static bool AppliedInCurrentWorld(RenovationRecord record)
    {
        RenovationInfo info = Renovations.Get(record.Target);
        if (info == null) return false;
        if (record.Final) return info.State == RenovationState.Installed;
        return info.State == RenovationState.InProgress || info.State == RenovationState.AwaitingFinalPayment || info.State == RenovationState.Installed;
    }

    private static bool EnsureLoaded()
    {
        if (faulted) return false;
        string world = Session.WorldIdFor(Session.WorldSlot);
        string save = SaveController.LastSaveFolderPath;
        string error;
        string path;
        if (string.IsNullOrEmpty(world) || ProfileStore.LocalFolders(out error) == null || !RenovationHostPath.TryMake(save, world, out path)) return false;
        if (path == ledgerPath) return true;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            RenovationLedger fresh = new RenovationLedger();
            if (File.Exists(path) && !RenovationLedgerStore.Load(path, fresh))
            {
                faulted = true;
                CoopLog.Log.Error("coop: renovation ledger is invalid; purchases are disabled");
                return false;
            }
            ledger = fresh;
            ledgerPath = path;
            applyingId = null;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationHostFlow.EnsureLoaded", e);
            return false;
        }
    }

    private static bool Persist(string previous)
    {
        if (RenovationLedgerStore.Save(ledgerPath, ledger)) return true;
        if (!ledger.TryLoad(previous)) faulted = true;
        CoopLog.Log.Error("coop: renovation ledger could not be saved; transaction remains unresolved");
        return false;
    }
}
