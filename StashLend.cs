using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

// Placing a piece with contents from the shared stash while the host is in another area. The host lends a copy of
// the piece to the player running that area, whose game places it and loads its contents. Only when that player
// says it is placed does the host take the piece out of its stash, so a failure anywhere leaves it in the stash.
internal static class StashLend
{
    private const float LendTimeout = 20f;
    private const float LateKeep = 120f;

    private sealed class Lend
    {
        public int Id;
        public string Key;
        public ulong Requester;
        public int RequesterReq;
        public ulong Holder;
        public float SentAt;
    }

    private static readonly Dictionary<int, Lend> lends = new Dictionary<int, Lend>();
    private static readonly Dictionary<int, Lend> late = new Dictionary<int, Lend>();
    private static int lastId;

    public static bool IsLent(string key)
    {
        if (key == null) return false;
        foreach (Lend lend in lends.Values)
        {
            if (lend.Key == key) return true;
        }
        return false;
    }

    public static void Reset()
    {
        lends.Clear();
        late.Clear();
    }

    // Host: sends the piece to whoever runs the requester's area. Returns why not, or null when the answer comes later.
    public static string Begin(ulong from, StashMsg m, BuildingSystem.FurnitureInfo info, string area)
    {
        if (string.IsNullOrEmpty(area)) return "unknown area";
        ulong holder = FreeRoam.AuthorityOf(area);
        if (holder == 0UL || holder == Session.Me || !Session.Peers.Contains(holder)) return "nobody is running that area yet, try again in a moment";
        if (IsLent(m.Key)) return "someone is placing that piece right now";
        FurniturePlaceable placeable = info.gameObject == null ? null : info.gameObject.GetComponent<FurniturePlaceable>();
        if (placeable == null) return "that piece cannot be placed";
        string reason;
        StorePackage package = StashStore.Capture(placeable, out reason);
        if (package == null) return reason;
        package.Id = info.furniture.Id;
        package.Skin = StashGame.Skin(info);
        package.Alt = StashGame.Alt(info);
        LendOrder order = new LendOrder();
        order.LendId = ++lastId;
        order.Key = m.Key;
        order.Manager = m.Manager;
        order.Pos = m.Pos;
        order.Rot = m.Rot;
        order.Child = m.Child;
        order.Package = package;
        if (NetBlob.Send(holder, ContainerWire.ModId, LendWire.BlobName(order.LendId), ContainerWire.Bytes(LendWire.Encode(order))) < 0) return "it could not be sent to the player running that area";
        Lend lend = new Lend();
        lend.Id = order.LendId;
        lend.Key = m.Key;
        lend.Requester = from;
        lend.RequesterReq = m.ReqId;
        lend.Holder = holder;
        lend.SentAt = Time.unscaledTime;
        lends[lend.Id] = lend;
        CoopLog.Log.Info("coop: stash: lent " + package.Id + " to " + Session.DisplayName(holder) + " to place for " + Session.DisplayName(from));
        return null;
    }

    // Host: the holder's answer. A yes that comes after the timeout still takes the piece out, so it is never in the
    // world and the stash at once.
    public static void OnAnswer(ulong from, string text)
    {
        int id;
        bool ok;
        string reason;
        if (!LendWire.TryAnswer(text, out id, out ok, out reason)) return;
        Lend lend;
        if (lends.TryGetValue(id, out lend) && lend.Holder == from)
        {
            lends.Remove(id);
            if (ok) Consume(lend.Key);
            Session.Send(lend.Requester, StashWire.Channel, StashWire.Ack(lend.RequesterReq, ok, ok ? "" : reason), true);
            CoopLog.Log.Info("coop: stash: " + Session.DisplayName(from) + (ok ? " placed the lent piece" : " could not place the lent piece: " + reason));
            return;
        }
        if (late.TryGetValue(id, out lend) && lend.Holder == from)
        {
            late.Remove(id);
            if (ok && !IsLent(lend.Key)) Consume(lend.Key);
            CoopLog.Log.Info("coop: stash: a late answer for a lent piece from " + Session.DisplayName(from) + ": " + (ok ? "placed" : reason));
        }
    }

    public static void Tick()
    {
        if (lends.Count == 0 && late.Count == 0) return;
        float now = Time.unscaledTime;
        List<int> done = new List<int>();
        foreach (Lend lend in lends.Values)
        {
            if (now - lend.SentAt > LendTimeout) done.Add(lend.Id);
        }
        for (int i = 0; i < done.Count; i++)
        {
            Lend lend = lends[done[i]];
            lends.Remove(lend.Id);
            late[lend.Id] = lend;
            Session.Send(lend.Requester, StashWire.Channel, StashWire.Ack(lend.RequesterReq, false, "the player running that area did not answer, try again"), true);
        }
        done.Clear();
        foreach (Lend lend in late.Values)
        {
            if (now - lend.SentAt > LateKeep) done.Add(lend.Id);
        }
        for (int i = 0; i < done.Count; i++) late.Remove(done[i]);
    }

    private static void Consume(string key)
    {
        BuildingSystem.FurnitureInfo info = StashHost.FindStored(key);
        BuildingSystem system = StashGame.System;
        if (info == null || system == null) return;
        GameObject go = info.gameObject;
        system.RemoveFurniture(info, 1, true);
        if (go != null) UnityEngine.Object.Destroy(go);
    }

    // Holder: the host lent a piece. Place it where the guest chose and load its contents, then answer.
    public static void OnBlob(ulong from, string modId, string name, byte[] data)
    {
        int id;
        if (modId != ContainerWire.ModId || !LendWire.TryLendId(name, out id)) return;
        string reason;
        try
        {
            reason = Place(from, data);
        }
        catch (Exception e)
        {
            CoopLog.Once("StashLend.Place", e);
            reason = "the piece could not be placed";
        }
        Session.Send(from, StashWire.Channel, LendWire.Answer(id, reason == null, reason ?? ""), true);
    }

    private static string Place(ulong from, byte[] data)
    {
        if (!Session.IsGuest || from != Session.HostId || !GuestSession.InHostWorld) return "not in the host's world";
        if (!FreeRoam.IAmAuthority) return "the area changed hands, try again";
        if (SaveData.Busy) return "the area is saving, try again";
        LendOrder order;
        string text = ContainerWire.Text(data);
        if (text == null || !LendWire.TryDecode(text, out order)) return "the copy was broken";
        if (StashGame.Manager(order.Manager) == null) return "that spot is not in this area anymore";
        StorePackage p = order.Package;
        FurnitureItem item = Building.Place(order.Manager, p.Id, new Vector3(order.Pos[0], order.Pos[1], order.Pos[2]),
            new Quaternion(order.Rot[0], order.Rot[1], order.Rot[2], order.Rot[3]), new Quaternion(order.Child[0], order.Child[1], order.Child[2], order.Child[3]), p.Skin, p.Alt, true);
        if (item == null || item.Object == null) return "the piece could not be placed there";
        string reason = StashStore.Load(item.Object, p);
        BuildingSystem system = StashGame.System;
        if (reason == null && system != null && !system.HasSaveableContent(item.Object)) reason = "its contents did not load";
        if (reason != null)
        {
            FurniturePlaceable placeable = item.Object.GetComponent<FurniturePlaceable>();
            if (placeable != null) StashStore.RemoveFromWorld(placeable);
            else UnityEngine.Object.Destroy(item.Object);
            return reason;
        }
        CoopLog.Log.Info("coop: stash: placed a lent " + p.Id + " with its contents");
        return null;
    }
}
