using System;
using System.Collections.Generic;
using System.Text;
using ObenseuerCore;
using UnityEngine;

internal static partial class ContainerHost
{
    private const float DigestInterval = 20f;
    private const float DigestGrace = 10f;
    private const float SyncRefusedEvery = 30f;
    private const int MaxDigestPacket = 880;
    private static readonly HashSet<ulong> digestPresent = new HashSet<ulong>();
    private static readonly HashSet<ulong> digestPrevious = new HashSet<ulong>();
    private static readonly List<string> digestEntries = new List<string>();
    private static readonly List<string> relockKeys = new List<string>();
    private static readonly List<string> digestPackets = new List<string>();
    private static readonly StringBuilder digestBody = new StringBuilder(900);
    private static string digestScene;
    private static bool digestWasAuthority;
    private static float nextDigest;
    private static float digestNoSendBefore;
    private static float syncRefusedAt = -60f;
    // Host digest scan, spread over frames: each step refreshes slots and hashes one container.
    private const int ScanPerFrame = 16;
    private const double ScanMilliseconds = 1.5;
    private static UnityEngine.Object[] scanFound;
    private static int scanAt;
    private static string scanScene;
    private static float scanStartedAt;
    private static int scanFrames;
    // Background repairs may use only this many of the blob layer's 16 transfers per peer, so a container open
    // (which also needs a blob) always finds room.
    private const int RepairCap = 6;
    private const float RepairGiveUp = 90f;
    private static readonly RepairSlots repairs = new RepairSlots(RepairCap);
    private static bool repairsHooked;
    private static float repairsFullAt = -60f;

    public static void ScanTick()
    {
        try
        {
            if (!Session.IsInLobby)
            {
                digestPresent.Clear();
                digestPrevious.Clear();
                digestScene = null;
                digestWasAuthority = false;
                AbortScan();
                repairs.Clear();
                return;
            }
            bool authority = FreeRoam.IAmAuthority;
            if (digestWasAuthority != authority)
            {
                digestWasAuthority = authority;
                digestScene = null;
                AbortScan();
                digestPresent.Clear();
                digestPrevious.Clear();
                nextDigest = 0f;
                digestNoSendBefore = Time.unscaledTime + DigestGrace;
            }
            if (!authority) return;
            string scene = GameRefs.AreaId;
            if (scene == null) return;
            float now = Time.unscaledTime;
            if (digestScene != scene)
            {
                digestScene = scene;
                digestPresent.Clear();
                digestPrevious.Clear();
                AbortScan();
                nextDigest = now;
            }
            if (Session.PeersInArea(scene).Count == 0)
            {
                digestPresent.Clear();
                digestPrevious.Clear();
                AbortScan();
                return;
            }
            bool arrived = Arrivals(scene);
            if (arrived) nextDigest = now;
            if (now < digestNoSendBefore) return;
            if (SaveController.Loading || SaveData.Busy)
            {
                if (scanFound != null) nextDigest = now; // restart the cut scan once the load is over
                AbortScan();
                return;
            }
            if (scanFound != null && !arrived)
            {
                ContinueDigest();
                return;
            }
            if (!arrived && now < nextDigest) return;
            nextDigest = now + DigestInterval;
            BeginDigest();
        }
        catch (Exception e)
        {
            CoopLog.Once("ContainerHost.ScanTick", e);
        }
    }

    private static bool Arrivals(string scene)
    {
        digestPrevious.Clear();
        foreach (ulong peer in digestPresent) digestPrevious.Add(peer);
        digestPresent.Clear();
        bool arrived = false;
        foreach (PresenceRecord record in Session.Remotes())
        {
            if (record.Area != scene || !Session.Peers.Contains(record.Peer)) continue;
            digestPresent.Add(record.Peer);
            if (!digestPrevious.Contains(record.Peer)) arrived = true;
        }
        return arrived;
    }

    private static void BeginDigest()
    {
        string scene = digestScene;
        if (scene == null) return;
        digestEntries.Clear();
        relockKeys.Clear();
        scanFound = UnityEngine.Object.FindObjectsByType(typeof(Storage), FindObjectsSortMode.None);
        scanAt = 0;
        scanScene = scene;
        scanStartedAt = Time.unscaledTime;
        scanFrames = 0;
        ContinueDigest();
    }

    private static void AbortScan()
    {
        scanFound = null;
        scanAt = 0;
        scanScene = null;
    }

    private static void ContinueDigest()
    {
        if (scanFound == null) return;
        if (scanScene != digestScene)
        {
            AbortScan();
            return;
        }
        scanFrames++;
        FrameBudget budget = new FrameBudget(ScanPerFrame, ScanMilliseconds);
        while (scanAt < scanFound.Length && budget.Next())
        {
            Storage storage = scanFound[scanAt++] as Storage;
            if (storage == null) continue;
            string key = ContainerWire.KeyOf(storage);
            if (key == null) continue;
            if (locks.ContainsKey(key) || key == hostOpenKey) continue;
            CraftingBase craft = storage.GetComponent<CraftingBase>();
            if (craft == null) craft = storage.GetComponentInParent<CraftingBase>();
            if (craft != null && craft.InputOutputStorage == storage) continue;
            if (craft != null && craft.OutputStorage == storage) continue;
            if (storage._Lock != null && storage._Lock.Locked)
            {
                relockKeys.Add(key);
                continue;
            }
            Refresh(storage);
            digestEntries.Add(key + ":" + ContainerWire.ContentHash(storage, key));
        }
        if (scanAt < scanFound.Length) return;
        int scanned = scanFound.Length;
        AbortScan();
        SendDigest(scanned);
    }

    private static void SendDigest(int scanned)
    {
        string scene = digestScene;
        if (scene == null) return;
        List<ulong> peers = Session.PeersInArea(scene);
        if (peers.Count == 0) return;
        for (int i = 0; i < relockKeys.Count; i++)
        {
            string text = ContainerWire.Relock(scene, relockKeys[i]);
            for (int p = 0; p < peers.Count; p++) Send(peers[p], text);
        }
        if (digestEntries.Count == 0) return;
        string head = "DIGEST|" + scene + "|";
        int headBytes = Encoding.UTF8.GetByteCount(head);
        digestPackets.Clear();
        digestBody.Length = 0;
        bool any = false;
        int bytes = headBytes;
        for (int i = 0; i < digestEntries.Count; i++)
        {
            string entry = digestEntries[i];
            int size = Encoding.UTF8.GetByteCount(entry) + 1;
            if (any && bytes + size > MaxDigestPacket)
            {
                digestPackets.Add(digestBody.ToString());
                digestBody.Length = 0;
                any = false;
                bytes = headBytes;
            }
            if (any) digestBody.Append(',');
            digestBody.Append(entry);
            bytes += size;
            any = true;
        }
        digestPackets.Add(digestBody.ToString());
        for (int i = 0; i < digestPackets.Count; i++)
        {
            string text = ContainerWire.Digest(scene, digestPackets[i]);
            for (int p = 0; p < peers.Count; p++) Send(peers[p], text);
        }
        if (CoopDebug.On("cont")) CoopDebug.Event("cont", "digest", digestEntries.Count + " containers in " + digestPackets.Count + " packets, " + peers.Count + " peers in " + scene
            + string.Format(System.Globalization.CultureInfo.InvariantCulture, " (scanned {0} over {1} frames, {2:F2}s)", scanned, scanFrames, Time.unscaledTime - scanStartedAt));
    }

    private static void HookRepairs()
    {
        if (repairsHooked) return;
        repairsHooked = true;
        NetBlob.Finished += OnRepairFinished;
    }

    private static void OnRepairFinished(int id, bool ok)
    {
        repairs.Finish(id);
    }

    private static void SyncRequest(ulong from, ContainerMsg m)
    {
        try
        {
            if (!Active || !Session.Peers.Contains(from)) return;
            string scene = GameRefs.AreaId;
            if (scene == null || m.Scene != scene || Session.AreaOf(from) != scene) return;
            if (locks.ContainsKey(m.Key) || m.Key == hostOpenKey) return;
            if (SaveData.Busy || SaveController.Loading) return;
            Storage storage = Resolve(m.Key);
            if (storage == null) return;
            if (PrisonLocal.IsCellStorage(storage)) return;
            if (storage._Lock != null && storage._Lock.Locked) return;
            if (StationState.StationOf(storage) != null) return;
            // The guest asks again on its next round.
            if (!BlobBudget.Room) return;
            HookRepairs();
            repairs.Expire(Time.unscaledTime, RepairGiveUp);
            if (!repairs.CanSend(from))
            {
                float at = Time.unscaledTime;
                if (at - repairsFullAt >= SyncRefusedEvery)
                {
                    repairsFullAt = at;
                    CoopLog.Log.Info("coop: container repairs for " + from + " wait, " + repairs.InFlight(from) + " are already on the way (room is kept for container opens)");
                }
                return;
            }
            string json = ContainerWire.Capture(storage, m.Key);
            if (json == null) return;
            int blob = NetBlob.Send(from, ContainerWire.ModId, ContainerWire.BlobNameOf(m.Key), ContainerWire.Bytes(json));
            repairs.Add(from, blob, Time.unscaledTime);
            if (blob < 0)
            {
                float now = Time.unscaledTime;
                if (now - syncRefusedAt >= SyncRefusedEvery)
                {
                    syncRefusedAt = now;
                    CoopLog.Log.Debug("ContainerHost.SyncRequest.blob", "coop: the state of container " + m.Key + " could not be sent to " + from + ", too many blobs are in flight");
                }
                return;
            }
            if (CoopDebug.On("cont")) CoopDebug.Event("cont", m.Key, "current state sent to " + from);
        }
        catch (Exception e)
        {
            CoopLog.Once("ContainerHost.SyncRequest", e);
        }
    }
}

internal static partial class ContainerGuest
{
    private const float SyncRetry = 60f;
    private const float SyncTimeout = 10f;
    private const float RequestRound = 5f;
    private const float MarkSweepEvery = 1f;
    private const int MaxSync = 256;
    private const int MaxRequests = 8;
    // Digest comparisons per frame (each refreshes slots and hashes one container).
    private const int ComparesPerFrame = 6;
    private const double CompareMilliseconds = 1.0;
    private const int MaxQueuedCompares = 1024;
    private static readonly Dictionary<string, float> syncAt = new Dictionary<string, float>();
    private static readonly Dictionary<string, float> syncPending = new Dictionary<string, float>();
    private static readonly List<string> syncStale = new List<string>();
    private static readonly DigestQueue compareQueue = new DigestQueue(MaxQueuedCompares);
    private static string compareScene;
    private static ulong compareAuthority;
    private static int comparedRun;
    private static int askedRun;
    private static int droppedRun;
    private static float marksSweptAt = -1f;
    private static float askedRoundAt = -1f;
    private static int askedRound;

    private static void SyncTick()
    {
        try
        {
            if (!Session.IsInLobby)
            {
                syncAt.Clear();
                syncPending.Clear();
                ClearCompares();
                ContainerIndex.Invalidate();
                return;
            }
            CompareTick();
            if (syncPending.Count == 0 && syncAt.Count == 0) return;
            float now = Time.unscaledTime;
            if (now - marksSweptAt < MarkSweepEvery) return;
            marksSweptAt = now;
            SyncMarks.Expire(syncPending, now, SyncTimeout, syncStale);
            SyncMarks.Expire(syncAt, now, SyncRetry, syncStale);
        }
        catch (Exception e)
        {
            CoopLog.Once("ContainerGuest.SyncTick", e);
        }
    }

    // A digest only queues its comparisons; CompareTick works through them a few per frame.
    private static void OnDigest(ContainerMsg m)
    {
        try
        {
            if (FreeRoam.IAmAuthority || !GuestSession.InHostWorld) return;
            if (m == null || m.Keys == null || m.Hashes == null) return;
            if (m.Scene != GameRefs.AreaId) return;
            if (SaveController.Loading || SaveData.Busy) return;
            if (compareScene != m.Scene || compareAuthority != FreeRoam.Authority) ClearCompares();
            compareScene = m.Scene;
            compareAuthority = FreeRoam.Authority;
            int count = Math.Min(m.Keys.Count, m.Hashes.Count);
            for (int i = 0; i < count; i++)
            {
                if (!compareQueue.Add(m.Keys[i], m.Hashes[i])) droppedRun++;
            }
            if (CoopDebug.On("cont")) CoopDebug.Event("cont", "digest", count + " containers queued for comparison in " + m.Scene + ", " + compareQueue.Count + " waiting");
        }
        catch (Exception e)
        {
            CoopLog.Once("ContainerGuest.OnDigest", e);
        }
    }

    private static void CompareTick()
    {
        if (compareQueue.Count == 0) return;
        if (FreeRoam.IAmAuthority || !GuestSession.InHostWorld || GameRefs.AreaId != compareScene || FreeRoam.Authority != compareAuthority)
        {
            ClearCompares();
            return;
        }
        if (SaveController.Loading || SaveData.Busy) return;
        float now = Time.unscaledTime;
        if (now - askedRoundAt >= RequestRound)
        {
            askedRoundAt = now;
            askedRound = 0;
        }
        // Capped for this round: leave the queue for the next round (a newer digest refreshes its hashes).
        if (askedRound >= MaxRequests) return;
        FrameBudget budget = new FrameBudget(ComparesPerFrame, CompareMilliseconds);
        string key, hash;
        while (askedRound < MaxRequests && budget.Next() && compareQueue.TryTake(out key, out hash))
        {
            comparedRun++;
            if (HeldHere(key)) continue;
            float sent;
            if (syncAt.TryGetValue(key, out sent) && now - sent < SyncRetry) continue;
            if (syncPending.ContainsKey(key)) continue;
            if (syncAt.Count >= MaxSync) continue;
            Storage storage = ContainerIndex.Get(key, false);
            if (storage == null) continue;
            Refresh(storage);
            if (ContainerWire.ContentHash(storage, key) == hash) continue;
            int reqId = ++lastReqId;
            if (!Session.Send(FreeRoam.Authority, ContainerWire.Channel, ContainerWire.ReqSync(reqId, compareScene, key), true)) continue;
            syncAt[key] = now;
            syncPending[key] = now;
            askedRun++;
            askedRound++;
        }
        if (compareQueue.Count > 0) return;
        if (askedRun > 0 || droppedRun > 0)
            CoopLog.Log.Info("coop: " + askedRun + " container states were asked for after the authority digest (" + comparedRun + " compared" + (droppedRun > 0 ? ", " + droppedRun + " dropped, queue full" : "") + ")");
        comparedRun = askedRun = droppedRun = 0;
    }

    private static void ClearCompares()
    {
        compareQueue.Clear();
        comparedRun = askedRun = droppedRun = 0;
    }

    private static void OnRelock(ContainerMsg m)
    {
        if (SaveController.Loading || SaveData.Busy) return;
        if (m.Scene != GameRefs.AreaId || HeldHere(m.Key)) return;
        Storage storage = ResolveGuest(m.Key);
        if (storage == null || storage._Lock == null || storage._Lock.Locked) return;
        storage._Lock._Lock();
        CoopLog.Log.Info("coop: container " + m.Key + " was locked by the authority");
        if (CoopDebug.On("cont")) CoopDebug.Event("cont", m.Key, "locked by the authority");
    }

    internal static bool HeldHere(string key)
    {
        return HeldLocally(key) || (key != null && holders.ContainsKey(key));
    }

    internal static bool HeldLocally(string key)
    {
        if (key == null) return true;
        if (key == openKey || key == pendingKey || key == exitingKey) return true;
        if (awaiting.Contains(key)) return true;
        for (int i = 0; i < closing.Count; i++)
        {
            if (closing[i].Key == key) return true;
        }
        return false;
    }

    internal static bool TrySyncState(string name, string json)
    {
        if (name == null || json == null || syncPending.Count == 0) return false;
        string key = null;
        foreach (string candidate in syncPending.Keys)
        {
            if (name != ContainerWire.BlobNameOf(candidate)) continue;
            key = candidate;
            break;
        }
        if (key == null) return false;
        syncPending.Remove(key);
        Storage storage = ResolveGuest(key);
        if (storage == null)
        {
            CoopLog.Log.Info("coop: the state of container " + key + " arrived but the container is not here");
            if (CoopDebug.On("cont")) CoopDebug.Event("cont", key, "a digest state arrived for a container that is not here");
            return true;
        }
        if (HeldHere(key))
        {
            if (CoopDebug.On("cont")) CoopDebug.Event("cont", key, "a digest state arrived while the container is held here");
            return true;
        }
        if (ContainerWire.Picking(storage))
        {
            syncAt.Remove(key);
            CoopLog.Log.Info("coop: the state of container " + key + " arrived while its lock is being picked, it is asked for again with the next digest");
            if (CoopDebug.On("cont")) CoopDebug.Event("cont", key, "a digest state was dropped while its lock is being picked");
            return true;
        }
        syncAt[key] = Time.unscaledTime;
        bool ok = ContainerWire.Apply(storage, key, json);
        if (ok) Refresh(storage);
        if (ok) CoopLog.Log.Info("coop: container " + key + " was brought back to the state of the authority");
        else CoopLog.Log.Error("coop: the state of container " + key + " could not be applied");
        if (CoopDebug.On("cont")) CoopDebug.Event("cont", key, ok ? "a digest mismatch was repaired" : "a digest state was refused");
        return true;
    }

    private static Storage ResolveGuest(string key)
    {
        return ContainerIndex.Get(key, true);
    }
}
