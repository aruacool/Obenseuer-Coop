using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// Rent shares are journalled before the host credit changes and delivered only once a game save
// contains that credit. A guest acknowledges only after its profile containing the receipt is saved.
internal static class RentSync
{
    public const string Channel = "rent";
    public static bool Ready { get; set; }
    private const float RetrySeconds = 5f;
    private static readonly FieldInfo LastPayment = AccessTools.Field(typeof(TenementController), "lastPayment");
    private static RentJournal journal;
    private static string journalWorld;
    private static string journalPath;
    private static bool faulted;
    private static bool initialized;
    private static ulong[] players;
    private static int creditCalls;
    private static float nextRetry;
    private static bool saveArmed;
    private static bool inRent;
    private static ulong saveAnchor;
    private static string saveWorld;

    internal sealed class Credit
    {
        public string World;
        public string[] Ids;
    }

    public static void Init()
    {
        if (initialized) return;
        initialized = true;
        SaveController.SavingStarted += SavingStarted;
        SaveController.SavingDone += SavingDone;
        SaveController.PlayerWillLoadGame += Reset;
    }

    private static void Reset()
    {
        journal = null;
        journalWorld = null;
        journalPath = null;
        faulted = false;
        players = null;
        inRent = false;
        saveArmed = false;
    }

    public static void Begin()
    {
        inRent = true;
        players = null;
        creditCalls = 0;
        if (!Ready || !Session.IsHost || !Session.IsInLobby || Session.Me == 0 || SaveData.Busy || SaveController.Loading) return;
        if (!EnsureJournal()) return;
        ulong anchor;
        if (!TryAnchor(out anchor)) return;
        if (anchor < journal.Watermark)
        {
            // An older save was loaded: these payment times were shared once already, the host keeps them.
            CoopLog.Once("rent.replay." + journalWorld, "coop: rent paid again after loading an older save stays with the host until the game passes the last shared payment");
            return;
        }
        List<ulong> list = new List<ulong>();
        list.Add(Session.Me);
        foreach (ulong peer in Session.Peers) if (peer != 0 && !list.Contains(peer)) list.Add(peer);
        if (list.Count > 1) players = list.ToArray();
    }

    public static void End() { players = null; inRent = false; }

    public static Credit Split(ref float amount, bool real)
    {
        if (players == null) return null;
        if (SaveData.Busy || SaveController.Loading) { players = null; return null; }
        if (!RentSplit.IsRentCredit(creditCalls++, real)) return null;
        if (amount <= 0f || float.IsNaN(amount) || float.IsInfinity(amount)) return null;
        double scaled = real ? amount * 10d : amount;
        if (scaled > int.MaxValue) return null;
        long units = real ? Mathf.RoundToInt(amount * 10f) : (long)amount;
        if (units <= 0) return null;
        ulong anchor;
        if (!TryAnchor(out anchor) || anchor == 0 || journal == null || faulted || anchor <= journal.Watermark) return null;
        List<RentShare> shares = RentBatch.Plan(real ? 0 : units, real ? units : 0, players);
        if (shares == null) return null;
        List<RentMessage> remote = new List<RentMessage>();
        // What the whole units leave over (RM finer than tenths) stays with the host, so nothing is made or lost.
        float leftover = amount - (real ? units / 10f : (float)units);
        float hostAmount = amount;
        foreach (RentShare share in shares)
        {
            if (share.Peer == Session.Me) hostAmount = (real ? (float)share.RmTenths / 10f : (float)share.Oc) + leftover;
            else if (share.Oc != 0 || share.RmTenths != 0)
            {
                remote.Add(new RentMessage { Id = PaymentId(journalWorld, anchor, share.Peer, real), Peer = share.Peer, Oc = share.Oc, RmTenths = share.RmTenths });
            }
        }
        if (remote.Count == 0) return null;
        RentJournal next = Clone();
        if (next == null || !next.Stage(anchor, remote.ToArray()) || !Persist(next))
        {
            Fault("rent shares could not be reserved; this credit stayed with the host");
            return null;
        }
        Credit credit = new Credit();
        credit.World = journalWorld;
        credit.Ids = new string[remote.Count];
        for (int i = 0; i < remote.Count; i++) credit.Ids[i] = remote[i].Id;
        amount = hostAmount;
        return credit;
    }

    public static void Paid(Credit credit)
    {
        if (credit == null) return;
        if (journal == null || journalWorld != credit.World) { Fault("the host world changed during rent payment"); return; }
        RentJournal next = Clone();
        if (next == null || !next.Applied(credit.Ids) || !Persist(next))
        {
            Fault("the rent credit could not be confirmed; check the coop log before saving again");
            return;
        }
        CoopLog.Log.Info("coop: rent shares reserved; guests receive them after the host saves");
    }

    private static void SavingStarted()
    {
        saveArmed = false;
        if (!Ready || !Session.IsHost || journal == null || faulted) return;
        if (inRent)
        {
            RentJournal uncertain = Clone();
            if (uncertain != null)
            {
                uncertain.MarkUncertain();
                if (!Persist(uncertain)) CoopLog.Log.Error("coop: could not persist ambiguous rent save marker");
            }
            Fault("a save started during rent payment; the saved result needs review");
            return;
        }
        if (!TryAnchor(out saveAnchor)) return;
        saveWorld = journalWorld;
        saveArmed = true;
    }

    private static void SavingDone()
    {
        if (!saveArmed) return;
        saveArmed = false;
        if (!Session.IsHost || journal == null || faulted || saveWorld != journalWorld) return;
        RentJournal next = Clone();
        if (next == null || !next.ConfirmSaved(saveAnchor) || !Persist(next))
        {
            Fault("the saved rent record is ambiguous; guest rent was not sent");
            return;
        }
        nextRetry = 0f;
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Ready || !Session.IsInLobby || !Session.Peers.Contains(from)) return;
            RentMessage msg;
            if (!RentWire.TryParse(text, out msg)) return;
            if (Session.IsHost)
            {
                if (!msg.Ack || msg.Peer != from || !EnsureJournal()) return;
                RentJournal next = Clone();
                if (next == null || !next.Ack(msg.Id, from)) return;
                if (!Persist(next)) CoopLog.Log.Error("coop: rent acknowledgement could not be saved; it will be retried");
                return;
            }
            if (!Session.IsGuest || from != Session.HostId || msg.Ack || msg.Peer != Session.Me) return;
            if (!GuestSession.Loaded || !Session.LocalInWorld || SaveController.Loading || SaveData.Busy || Money.instance == null) return;
            ProfileReceipts receipts = GuestProfile.Receipts;
            if (!receipts.Contains(msg.Id))
            {
                if (!receipts.CanAdd(msg.Id)) { CoopLog.Log.Error("coop: rent share " + msg.Id + " cannot be recorded in the profile"); return; }
                try
                {
                    if (msg.Oc > 0) Money.instance.AddMoney((float)msg.Oc, false);
                    if (msg.RmTenths > 0) Money.instance.AddMoney((float)msg.RmTenths / 10f, true);
                    receipts.Add(msg.Id);
                    GuestProfile.FlushNow("received rent");
                    CoopLog.Log.Info("coop: received rent share " + msg.Id + "; waiting for the profile checkpoint");
                }
                catch (Exception e)
                {
                    receipts.Add(msg.Id);
                    GuestProfile.FlushNow("interrupted rent");
                    CoopLog.Log.Error("coop: rent share " + msg.Id + " may be incomplete; check wallet: " + e.Message);
                    CoopNotice.Show("rent-recovery", "A rent payment may be incomplete. Check your wallet and coop log.", 10f);
                    return;
                }
            }
            if (!receipts.Confirmed(msg.Id)) { GuestProfile.FlushNow("rent waiting for profile checkpoint"); return; }
            Session.Send(from, Channel, RentWire.Ack(msg.Id, Session.Me), true);
        }
        catch (Exception e) { CoopLog.Once("RentSync.Handle", e); }
    }

    public static void Tick()
    {
        try
        {
            if (!Ready || !Session.IsHost || !Session.IsInLobby || !Session.LocalInWorld || SaveController.Loading || SaveData.Busy) return;
            if (!EnsureJournal() || Time.unscaledTime < nextRetry) return;
            nextRetry = Time.unscaledTime + RetrySeconds;
            foreach (RentJournalEntry entry in journal.Deliverable())
            {
                if (Session.Peers.Contains(entry.Peer)) Session.Send(entry.Peer, Channel, RentWire.Payment(entry.Id, entry.Peer, entry.Oc, entry.RmTenths), true);
            }
        }
        catch (Exception e) { CoopLog.Once("RentSync.Tick", e); }
    }

    private static bool EnsureJournal()
    {
        string world = Session.WorldIdFor(Session.WorldSlot);
        if (string.IsNullOrEmpty(world)) return false;
        if (journal != null && world == journalWorld) return !faulted;
        if (faulted && world == journalWorld) return false;
        for (int i = 0; i < world.Length; i++)
        {
            char c = world[i];
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
        }
        string path;
        if (!GuestWorld.PathOk(Path.Combine(GuestWorld.CoopRoot(), "rent-host-" + world + ".json"), out path)) return false;
        ulong loaded;
        if (!TryAnchor(out loaded)) return false;
        journalWorld = world;
        journalPath = path;
        RentJournal loadedJournal;
        if (!RentJournalFile.Load(path, out loadedJournal) || !loadedJournal.Reconcile(loaded) || !RentJournalFile.Save(path, loadedJournal))
        {
            Fault("the rent journal is unreadable or the loaded save predates a shared payment");
            return false;
        }
        journal = loadedJournal;
        faulted = false;
        return true;
    }

    private static bool TryAnchor(out ulong anchor)
    {
        anchor = 0;
        if (LastPayment == null || TenementController.instance == null) return false;
        TimeAndDay value = LastPayment.GetValue(TenementController.instance) as TimeAndDay;
        if (value == null) return true;
        if (value.currentDay < 0) return false;
        anchor = value.TotalSeconds;
        return true;
    }

    private static RentJournal Clone() { return journal == null ? null : RentJournal.Parse(journal.Serialize()); }

    private static bool Persist(RentJournal next)
    {
        if (!RentJournalFile.Save(journalPath, next)) return false;
        journal = next;
        return true;
    }

    private static string PaymentId(string world, ulong anchor, ulong peer, bool real)
    {
        string input = world + "|" + anchor.ToString(CultureInfo.InvariantCulture) + "|" + peer.ToString(CultureInfo.InvariantCulture) + "|" + (real ? "R" : "O");
        using (SHA256 hash = SHA256.Create())
        {
            byte[] bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(input));
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < 16; i++) text.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    private static void Fault(string reason)
    {
        faulted = true;
        players = null;
        CoopLog.Once("rent.fault." + reason, "coop: rent sharing paused: " + reason);
        CoopNotice.Show("rent-fault", "Rent sharing paused; check the coop log.", 10f);
    }
}
