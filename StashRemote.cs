using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

// The guest who holds an area storing a piece with contents for the host's shared stash: it sends the host a copy,
// and removes the piece from the world only when the host says the copy is in the stash. The host's side rebuilds
// the copy (StashStore.Rebuild) and answers with SSTORED.
internal static class StashRemote
{
    // An ok take answer with this reason means the piece went into the shared stash with its contents.
    public const string StoredReason = "stored";
    private const float AnswerSeconds = 8f;
    private const float KeepSeconds = 60f;
    private static readonly List<Store> stores = new List<Store>();
    private static int lastReqId;

    private sealed class Store
    {
        public int ReqId;
        public FurniturePlaceable Placeable;
        public ulong Requester;
        public int RequesterReq;
        public float SentAt;
        public bool Answered;
    }

    public static void Reset()
    {
        stores.Clear();
    }

    // Starts storing a piece. requester is the player who asked for the take (0 for this player's own take).
    // Returns null when started, or why it cannot be.
    public static string Begin(FurniturePlaceable placeable, ulong requester, int requesterReq)
    {
        if (!Session.IsGuest || !GuestSession.InHostWorld || !FreeRoam.IAmAuthority) return "only the host or the player holding this area can store that";
        for (int i = 0; i < stores.Count; i++)
        {
            if (stores[i].Placeable == placeable) return "that piece is already being stored";
            if (!stores[i].Answered) return "another piece is being stored, try again";
        }
        string reason = StashStore.Refusal(placeable);
        if (reason != null) return reason;
        StorePackage package = StashStore.Capture(placeable, out reason);
        if (package == null) return reason;
        int id = ++lastReqId;
        if (NetBlob.Send(Session.HostId, ContainerWire.ModId, StoreWire.BlobName(id), ContainerWire.Bytes(StoreWire.Encode(package))) < 0) return "it could not be sent to the host";
        Store store = new Store();
        store.ReqId = id;
        store.Placeable = placeable;
        store.Requester = requester;
        store.RequesterReq = requesterReq;
        store.SentAt = Time.unscaledTime;
        stores.Add(store);
        CoopLog.Log.Info("coop: stash: sent " + package.Id + " with " + package.Parts.Count + " part(s) to the host to keep");
        return null;
    }

    public static void OnStored(StashMsg m)
    {
        for (int i = 0; i < stores.Count; i++)
        {
            Store store = stores[i];
            if (store.ReqId != m.ReqId) continue;
            stores.RemoveAt(i);
            bool late = store.Answered;
            if (!m.Ok)
            {
                CoopLog.Log.Info("coop: stash: the host could not keep the piece: " + m.Reason);
                if (!late) Answer(store, false, "the host could not keep it: " + m.Reason);
                return;
            }
            if (store.Placeable == null)
            {
                CoopLog.Log.Info("coop: stash: the host kept a piece that was already gone here, it may now exist twice");
                return;
            }
            StashStore.RemoveFromWorld(store.Placeable);
            CoopLog.Log.Info("coop: stash: the host keeps the piece, removed it from the world" + (late ? " (late answer)" : ""));
            if (!late) Answer(store, true, StoredReason);
            else if (store.Requester == 0) BuildGuest.Notice("Stored in the shared stash with its contents.");
            return;
        }
    }

    public static void Tick()
    {
        if (stores.Count == 0) return;
        if (!Session.IsGuest || !GuestSession.InHostWorld)
        {
            stores.Clear();
            return;
        }
        float now = Time.unscaledTime;
        for (int i = stores.Count - 1; i >= 0; i--)
        {
            Store store = stores[i];
            if (!store.Answered && now - store.SentAt > AnswerSeconds)
            {
                store.Answered = true;
                Answer(store, false, "the host did not answer, try again");
            }
            if (now - store.SentAt > KeepSeconds) stores.RemoveAt(i);
        }
    }

    private static void Answer(Store store, bool ok, string reason)
    {
        store.Answered = true;
        if (store.Requester != 0)
        {
            BuildHost.AckLater(store.Requester, store.RequesterReq, ok, reason);
            return;
        }
        if (ok) BuildGuest.Notice("Stored in the shared stash with its contents.");
        else
        {
            BuildGuest.Notice("Not stored: " + reason);
            BuildGuest.Warn();
        }
    }
}
