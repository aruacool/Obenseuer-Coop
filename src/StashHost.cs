using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// The host's side of the shared furniture stash: applies the guests' stash changes, sends snapshots, and places
// stored entries (furniture with contents) for guests.
internal static class StashHost
{
    private const float SnapInterval = 1f;
    private static readonly MethodInfo ReconnectPower = AccessTools.Method(typeof(BuildingSystem), "ReconnectPower");
    private static readonly HashSet<ulong> sentTo = new HashSet<ulong>();
    private static readonly HashSet<ulong> wantSnap = new HashSet<ulong>();
    private static string lastHash;
    private static int rev;
    private static float nextSnap;

    public static void Reset()
    {
        sentTo.Clear();
        wantSnap.Clear();
        lastHash = null;
        nextSnap = 0f;
    }

    public static void Handle(ulong from, StashMsg m)
    {
        try
        {
            if (!Session.IsHost || !Session.Peers.Contains(from)) return;
            switch (m.Kind)
            {
                case "SADD":
                    Add(from, m.Entry);
                    break;
                case "SREM":
                    Remove(from, m.Entry);
                    break;
                case "SHELLO":
                    wantSnap.Add(from);
                    break;
                case "SPLACE":
                    bool later;
                    string reason = PlaceStored(from, m, out later);
                    if (later) break;
                    Session.Send(from, StashWire.Channel, StashWire.Ack(m.ReqId, reason == null, reason ?? ""), true);
                    if (reason != null) CoopLog.Log.Info("coop: stash: refused to place " + m.Key + " for " + Session.DisplayName(from) + ": " + reason);
                    break;
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("StashHost.Handle", e);
        }
    }

    public static void Tick()
    {
        try
        {
            if (!Session.IsHost || Session.Peers.Count == 0)
            {
                if (sentTo.Count > 0 || lastHash != null) Reset();
                return;
            }
            float now = Time.unscaledTime;
            if (now < nextSnap) return;
            nextSnap = now + SnapInterval;
            if (StashGame.System == null || SaveData.Busy) return;
            List<StashEntry> entries = Entries();
            string hash = StashWire.Hash(entries);
            sentTo.RemoveWhere(id => !Session.Peers.Contains(id));
            bool changed = hash != lastHash;
            List<ulong> to = new List<ulong>();
            foreach (ulong peer in Session.Peers)
            {
                if (changed || !sentTo.Contains(peer) || wantSnap.Contains(peer)) to.Add(peer);
            }
            if (to.Count == 0) return;
            lastHash = hash;
            rev++;
            string payload = StashWire.Snap(rev, entries);
            for (int i = 0; i < to.Count; i++)
            {
                Session.Send(to[i], StashWire.Channel, payload, true);
                sentTo.Add(to[i]);
            }
            wantSnap.Clear();
            if (changed) CoopLog.Log.Debug("stash", "stash snapshot " + rev + " sent: " + hash);
        }
        catch (Exception e)
        {
            CoopLog.Once("StashHost.Tick", e);
        }
    }

    // A guest holding an area sent a piece with contents to keep: rebuild it in the stash and answer.
    public static void OnBlob(ulong from, string modId, string name, byte[] data)
    {
        int reqId;
        if (modId != ContainerWire.ModId || !StoreWire.TryReqId(name, out reqId)) return;
        try
        {
            if (!Session.IsHost || !Session.Peers.Contains(from)) return;
            string reason;
            StorePackage package = null;
            string text = ContainerWire.Text(data);
            if (text == null || !StoreWire.TryDecode(text, out package)) reason = "the copy was broken";
            else reason = StashStore.Rebuild(package);
            Session.Send(from, StashWire.Channel, StashWire.Stored(reqId, reason == null, reason ?? ""), true);
            CoopLog.Log.Info("coop: stash: " + (reason == null && package != null ? "kept " + package.Id + " with its contents" : "could not keep a piece: " + reason) + " for " + Session.DisplayName(from));
        }
        catch (Exception e)
        {
            CoopLog.Once("StashHost.OnBlob", e);
            Session.Send(from, StashWire.Channel, StashWire.Stored(reqId, false, "the host failed to rebuild it"), true);
        }
    }

    private static List<StashEntry> Entries()
    {
        List<StashEntry> entries = new List<StashEntry>();
        List<BuildingSystem.FurnitureInfo> list = StashGame.System.availableFurnitures;
        if (list == null) return entries;
        for (int i = 0; i < list.Count && entries.Count < StashWire.MaxEntries; i++)
        {
            BuildingSystem.FurnitureInfo info = list[i];
            if (!StashGame.Shareable(info)) continue;
            if (!StashGame.IsStored(info) && info.amount < 1) continue;
            entries.Add(StashGame.EntryOf(info, StashGame.KeyOf(info)));
        }
        return entries;
    }

    private static void Add(ulong from, StashEntry e)
    {
        Furniture furniture = StashGame.Resolve(e.Id);
        if (furniture == null || StashGame.System == null) return;
        StashGame.System.AddFurniture(furniture, e.Amount, StashGame.Meta(e.Skin, e.Alt));
        StashGame.RefreshMenu();
        CoopLog.Log.Info("coop: stash: " + Session.DisplayName(from) + " added " + e.Amount + " x " + e.Id);
    }

    private static void Remove(ulong from, StashEntry e)
    {
        int left = e.Amount;
        while (left > 0)
        {
            BuildingSystem.FurnitureInfo info = StashGame.FindPlain(e.Id, e.Skin, e.Alt);
            if (info == null)
            {
                CoopLog.Log.Info("coop: stash: " + Session.DisplayName(from) + " used " + left + " x " + e.Id + " the stash no longer has, the next snapshot corrects them");
                return;
            }
            int take = Math.Min(left, info.amount);
            if (!StashGame.System.RemoveFurniture(info, take, true)) return;
            left -= take;
        }
        CoopLog.Log.Info("coop: stash: " + Session.DisplayName(from) + " used " + e.Amount + " x " + e.Id);
    }

    // Places the host's own stored object where the guest chose, the way BuildingSystem.Place does for a stored
    // entry. FurniturePlaceable.SetFurnitureInfo makes the framework raise FurniturePlaced, so base sync shows it.
    private static string PlaceStored(ulong from, StashMsg m, out bool later)
    {
        later = false;
        if (SaveData.Busy) return "the game is saving, try again";
        BuildingSystem.FurnitureInfo info = FindStored(m.Key);
        if (info == null) return "it is no longer in the stash";
        if (StashLend.IsLent(m.Key)) return "someone is placing that piece right now";
        string area = GameRefs.AreaId;
        string theirs = Session.AreaOf(from);
        if (area == null || theirs != area)
        {
            // The host is elsewhere: the player running the guest's area places it.
            string lendReason = StashLend.Begin(from, m, info, theirs);
            later = lendReason == null;
            return lendReason;
        }
        FurnitureManager manager = StashGame.Manager(m.Manager);
        if (manager == null) return "unknown area";
        GameObject go = info.gameObject;
        FurniturePlaceable placeable = go.GetComponent<FurniturePlaceable>();
        if (placeable == null) return "that piece cannot be placed";
        go.SetActive(true);
        go.transform.SetParent(manager.transform);
        go.transform.position = new Vector3(m.Pos[0], m.Pos[1], m.Pos[2]);
        go.transform.rotation = manager.transform.rotation * new Quaternion(m.Rot[0], m.Rot[1], m.Rot[2], m.Rot[3]);
        if (go.transform.childCount > 0) go.transform.GetChild(0).localRotation = new Quaternion(m.Child[0], m.Child[1], m.Child[2], m.Child[3]);
        try
        {
            if (ReconnectPower != null) ReconnectPower.Invoke(StashGame.System, new object[] { go, manager.powerGrid });
        }
        catch (Exception e)
        {
            CoopLog.Once("StashHost.ReconnectPower", e);
        }
        NaturalLightSourceChecker light = go.GetComponentInChildren<NaturalLightSourceChecker>();
        if (light != null) light.RefreshModifiers();
        placeable.SetFurnitureInfo(info, manager);
        StashGame.System.RemoveFurniture(info, 1, true);
        CoopLog.Log.Info("coop: stash: placed the stored " + info.furniture.Id + " for " + Session.DisplayName(from));
        return null;
    }

    public static BuildingSystem.FurnitureInfo FindStored(string key)
    {
        List<BuildingSystem.FurnitureInfo> list = StashGame.System == null ? null : StashGame.System.availableFurnitures;
        if (list == null) return null;
        for (int i = 0; i < list.Count; i++)
        {
            if (StashGame.IsStored(list[i]) && StashGame.KeyOf(list[i]) == key) return list[i];
        }
        return null;
    }
}
