using System;
using System.Collections.Generic;
using System.IO;
using ObenseuerCore;
using UnityEngine;

// Host half of the reserved/paid/executing/applied renovation protocol. The guest's messages move a
// transaction forward, and the host's own tick finishes what a guest cannot: a guest who left (its
// newest stored profile decides whether it paid), a paid transaction whose apply was blocked for a
// moment, and an execution from before a reload (the loaded world decides whether it ran).
internal static class RenovationHostFlow
{
    private const float TickEvery = 2f;
    private static RenovationLedger ledger = new RenovationLedger();
    private static string ledgerPath;
    private static string applyingId;
    private static readonly HashSet<string> executedThisLoad = new HashSet<string>(StringComparer.Ordinal);
    private static bool installed;
    private static bool faulted;
    private static float nextTick;

    public static void Install()
    {
        if (installed) return;
        SaveController.SavingDone += OnSavingDone;
        SaveController.PlayerWillLoadGame += OnWillLoad;
        installed = true;
    }

    private static void OnWillLoad()
    {
        applyingId = null;
        executedThisLoad.Clear();
        ledgerPath = null;
    }

    public static void Reset()
    {
        nextTick = 0f;
    }

    // A guest's transaction is open: the host's own renovation presses wait so they cannot take the
    // upgrade the guest is paying for.
    public static bool Holding
    {
        get
        {
            if (!Session.IsHost || !Session.IsInLobby || !EnsureLoaded()) return false;
            return ledger.Pending().Count != 0;
        }
    }

    public static void Handle(ulong peer, RenovationMessage message)
    {
        try
        {
            if (!installed || !Session.IsHost || !Session.IsInLobby || !Session.Peers.Contains(peer) || message == null || message.Actor != peer) return;
            if (!EnsureLoaded())
            {
                if (message.Kind == "REQ") Refuse(peer, message, faulted ? "the host's renovation record is damaged, see the host's co-op log" : "the host's world is not ready for renovations (no save folder yet)");
                return;
            }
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
        string quote, why;
        bool wait;
        if (!RenovationQuoteGame.TryQuote(message.Id, peer, message.Target, message.Contractor, message.Final, out quote, out why, out wait))
        {
            // A save or an open menu passes by itself: the guest asks again every few seconds.
            if (wait)
            {
                CoopLog.Once("renovation.wait." + message.Id, "coop: renovation request from " + Session.DisplayName(peer) + " waits: " + why);
                return;
            }
            Refuse(peer, message, why);
            return;
        }
        string before = ledger.Serialize();
        if (!ledger.Reserve(message.Id, peer, message.Target, message.Contractor, message.Final, quote))
        {
            Refuse(peer, message, Busy());
            return;
        }
        if (!Persist(before)) return;
        CoopLog.Log.Info("coop: renovation " + message.Id + " reserved for guest " + peer + " (" + message.Target + (message.Final ? ", final payment" : "") + ")");
        Session.Send(peer, RenovationWire.Channel, quote, true);
    }

    // Renovations go one at a time: say which one is still open and what it waits for.
    private static string Busy()
    {
        List<RenovationRecord> open = ledger.Pending();
        if (open.Count == 0) return "the host's renovation record is full";
        RenovationRecord first = open[0];
        string who = first.Guest == Session.Me ? "the host" : Session.DisplayName(first.Guest);
        string what = first.Target == null ? "another renovation" : "another renovation (" + Short(first.Target) + ", for " + who + ")";
        if (first.Stage == RenovationStage.Reserved) return what + " is waiting for its payment; it is dropped after " + (int)StaleReserve + " s unpaid";
        if (first.Stage == RenovationStage.Paid) return what + " is paid and starts once the host is in the tenement";
        return what + " is under way and waits for the host to save";
    }

    private static string Short(string target)
    {
        int slash = target.LastIndexOf('/');
        string name = slash >= 0 ? target.Substring(slash + 1) : target;
        return name.EndsWith(".asset", StringComparison.Ordinal) ? name.Substring(0, name.Length - 6) : name;
    }

    private static void Refuse(ulong peer, RenovationMessage message, string why)
    {
        CoopLog.Log.Info("coop: renovation request " + message.Id + " from " + Session.DisplayName(peer) + " (" + message.Target + ") refused: " + why);
        GuestGate.Notice("renovation-refused", Session.DisplayName(peer) + "'s renovation was refused: " + why);
        Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false, why), true);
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
        if (ledger.Cancel(message.Id) && Persist(before))
        {
            CoopLog.Log.Info("coop: renovation " + message.Id + " cancelled by guest " + peer);
            Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false), true);
        }
    }

    private static void Paid(ulong peer, RenovationMessage message)
    {
        RenovationRecord record;
        if (!ledger.TryGet(message.Id, out record) || record.Guest != peer) return;
        if (record.Stage == RenovationStage.Applied)
        {
            if (AppliedInCurrentWorld(record) && (record.ProfileHash == message.ProfileHash || StoredPaid(peer, record.Id)))
                Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, true), true);
            return;
        }
        if (record.Stage == RenovationStage.Cancelled)
        {
            Session.Send(peer, RenovationWire.Channel, RenovationWire.Result(message.Id, peer, false), true);
            return;
        }
        if (record.Stage == RenovationStage.Reserved)
        {
            if (!RenovationProfileGame.Stored(peer, message.ProfileHash, message.Id)) return;
            string beforePaid = ledger.Serialize();
            if (!ledger.Paid(message.Id, message.ProfileHash) || !Persist(beforePaid)) return;
            CoopLog.Log.Info("coop: renovation " + message.Id + " paid by guest " + peer);
            ledger.TryGet(message.Id, out record);
        }
        if (record.ProfileHash != message.ProfileHash && !StoredPaid(peer, record.Id)) return;
        Session.Send(peer, RenovationWire.Channel, RenovationWire.Verified(message.Id, peer), true);
        if (record.Stage == RenovationStage.Paid) Execute(record);
    }

    private static bool StoredPaid(ulong guest, string id)
    {
        string hash;
        return RenovationProfileGame.StoredReceipt(guest, id, out hash);
    }

    // Runs a paid transaction in the host's game. The ledger says Executing before the game changes, so
    // a crash in between is never run again blindly (see Settle for the reload case).
    private static void Execute(RenovationRecord record)
    {
        if (record == null || record.Stage != RenovationStage.Paid || !string.IsNullOrEmpty(applyingId)) return;
        string current;
        if (!RenovationQuoteGame.TryQuote(record.Id, record.Guest, record.Target, record.Contractor, record.Final, out current)) return;
        if (current != record.Quote)
        {
            CoopLog.Once("renovation.requote." + record.Id, "coop: renovation " + record.Id + " is paid but its price changed; it waits for the host's game to match the paid quote");
            return;
        }
        string beforeExecuting = ledger.Serialize();
        if (!ledger.BeginApply(record.Id) || !Persist(beforeExecuting)) return;
        executedThisLoad.Add(record.Id);
        RenovationApplyOutcome outcome = RenovationApplyGame.Apply(record.Id, record.Guest, record.Target, record.Contractor, record.Final, record.Quote);
        if (outcome == RenovationApplyOutcome.Applied)
        {
            applyingId = record.Id;
            CoopLog.Log.Info("coop: renovation " + record.Id + " applied for guest " + record.Guest + ", confirmed at the next save");
            GuestGate.Notice("renovation", "A guest's renovation started. Save the game to finish the guest's payment.");
        }
        else CoopLog.Log.Error("coop: renovation " + record.Id + " is unresolved after entering the host game action (" + outcome + "); it is not retried");
    }

    public static void Tick()
    {
        try
        {
            if (!installed || !Session.IsHost || !Session.IsInLobby || !Session.LocalInWorld || SaveData.Busy || SaveController.Loading) return;
            if (Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + TickEvery;
            if (TenementController.instance == null || !EnsureLoaded()) return;
            foreach (RenovationRecord record in ledger.Pending())
            {
                if (record.Stage == RenovationStage.Reserved && (!Session.Peers.Contains(record.Guest) || Stale(record))) SettleAbsent(record);
                else if (record.Stage == RenovationStage.Paid) Execute(record);
                else if (record.Stage == RenovationStage.Executing && !executedThisLoad.Contains(record.Id)) SettleReloaded(record);
            }
        }
        catch (Exception e) { CoopLog.Once("RenovationHostFlow.Tick", e); }
    }

    // A reservation its guest stopped answering (the menu closed, the game restarted) would hold every other renovation
    // back while that guest stays in the lobby. After a few minutes the guest's stored profile settles it, as for a guest
    // who left: a receipt in it means paid, none means cancelled.
    private const float StaleReserve = 180f;
    private static readonly Dictionary<string, float> reservedAt = new Dictionary<string, float>();

    private static bool Stale(RenovationRecord record)
    {
        float at;
        if (!reservedAt.TryGetValue(record.Id, out at))
        {
            reservedAt[record.Id] = Time.unscaledTime;
            return false;
        }
        if (Time.unscaledTime - at < StaleReserve) return false;
        reservedAt.Remove(record.Id);
        CoopLog.Log.Info("coop: renovation " + record.Id + " stayed unpaid for " + (int)StaleReserve + " s, its guest's stored profile settles it");
        return true;
    }

    // The guest left with the transaction reserved. When it rejoins it gets its newest stored profile
    // back, so that profile decides: it carries the payment receipt (paid) or it does not (cancelled).
    private static void SettleAbsent(RenovationRecord record)
    {
        string hash;
        string before = ledger.Serialize();
        if (RenovationProfileGame.StoredReceipt(record.Guest, record.Id, out hash))
        {
            if (ledger.Paid(record.Id, hash) && Persist(before))
                CoopLog.Log.Info("coop: renovation " + record.Id + ": guest " + record.Guest + " left after paying, the host finishes it");
        }
        else if (ledger.Cancel(record.Id) && Persist(before))
            CoopLog.Log.Info("coop: renovation " + record.Id + ": guest " + record.Guest + " left before paying, cancelled");
    }

    // An execution recorded before this game load. The loaded world is a save: if it has the
    // renovation the save confirmed it; if not the save never had it and it runs again.
    private static void SettleReloaded(RenovationRecord record)
    {
        string before = ledger.Serialize();
        if (AppliedInCurrentWorld(record))
        {
            if (!ledger.Apply(record.Id) || !Persist(before)) return;
            CoopLog.Log.Info("coop: renovation " + record.Id + " found in the loaded save, confirmed");
            if (Session.Peers.Contains(record.Guest)) Session.Send(record.Guest, RenovationWire.Channel, RenovationWire.Result(record.Id, record.Guest, true), true);
            return;
        }
        if (ledger.Retry(record.Id) && Persist(before))
            CoopLog.Log.Info("coop: renovation " + record.Id + " was not in the loaded save, it runs again");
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
            CoopLog.Log.Info("coop: renovation " + record.Id + " saved, guest " + record.Guest + "'s payment is final");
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
                CoopLog.Log.Error("coop: renovation ledger " + path + " is invalid; guest renovation purchases are off");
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
