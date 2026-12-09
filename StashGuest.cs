using System;
using System.Collections.Generic;
using UnityEngine;

// A guest's side of the shared furniture stash. In the host's world the guest's stash is a copy: every change the
// guest makes is sent to the host, and the host's snapshots set the copy right. Furniture kept with its contents
// (stored entries) shows as a placeholder; placing one asks the host to place its real object.
internal static class StashGuest
{
    private const float QuietSeconds = 1.5f;
    private const float PlaceTimeout = 25f;
    private const string PlaceholderName = "ObenseuerCoop stash placeholder";
    private static readonly Dictionary<BuildingSystem.FurnitureInfo, string> placeholders = new Dictionary<BuildingSystem.FurnitureInfo, string>();
    private static bool applying;
    private static bool helloSent;
    private static bool skipped;
    private static float quietUntil;
    private static int lastRev;
    private static int lastReqId;
    private static PendingPlace pending;

    private sealed class PendingPlace
    {
        public int ReqId;
        public string Key;
        public float SentAt;
    }

    // Changes to the local stash are sent to the host only while this is true.
    public static bool Sharing
    {
        get { return Session.IsGuest && GuestSession.InHostWorld && !applying; }
    }

    public static bool IsPlaceholder(BuildingSystem.FurnitureInfo info)
    {
        return info != null && placeholders.ContainsKey(info);
    }

    public static void Reset()
    {
        DropPlaceholders();
        helloSent = false;
        skipped = false;
        quietUntil = 0f;
        lastRev = 0;
        pending = null;
    }

    public static void OnSceneLoaded()
    {
        helloSent = false;
    }

    public static void Tick()
    {
        try
        {
            if (!Session.IsGuest || !GuestSession.InHostWorld)
            {
                if (helloSent || placeholders.Count > 0 || pending != null) Reset();
                return;
            }
            float now = Time.unscaledTime;
            if (!helloSent && GuestSession.Loaded && StashGame.System != null)
            {
                helloSent = Session.Send(Session.HostId, StashWire.Channel, StashWire.Hello(), true);
            }
            if (skipped && now >= quietUntil && !BuildGuest.HoldsPhantom)
            {
                skipped = false;
                Session.Send(Session.HostId, StashWire.Channel, StashWire.Hello(), true);
            }
            if (pending != null && now - pending.SentAt > PlaceTimeout)
            {
                pending = null;
                BuildGuest.Notice("The host did not answer, try again.");
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("StashGuest.Tick", e);
        }
    }

    public static void Handle(ulong from, StashMsg m)
    {
        try
        {
            if (from != Session.HostId || !Session.IsGuest || !GuestSession.InHostWorld) return;
            if (m.Kind == "SSNAP") ApplySnap(m);
            else if (m.Kind == "SACK") OnAck(m);
            else if (m.Kind == "SSTORED") StashRemote.OnStored(m);
        }
        catch (Exception e)
        {
            CoopLog.Once("StashGuest.Handle", e);
        }
    }

    // Called after the game added furniture to this guest's stash (bought, taken back, picked up).
    public static void Added(Furniture furniture, int amount, BuildingSystem.FurnitureInfo.Meta meta)
    {
        if (!Sharing || furniture == null || furniture.Id == null || amount < 1 || StashGame.IsMod(furniture.Id)) return;
        int skin = meta == null ? 0 : meta.currentSkin;
        int alt = meta == null ? 0 : meta.currentAlternativePrefab;
        Forward(StashWire.Add(StashEntry.Plain(furniture.Id, skin, alt, amount)));
    }

    // Called after the game took plain furniture out of this guest's stash (placed, sold, used).
    public static void Removed(BuildingSystem.FurnitureInfo info, int amount)
    {
        if (!Sharing || amount < 1 || StashGame.IsStored(info) || !StashGame.Shareable(info)) return;
        Forward(StashWire.Remove(StashEntry.Plain(info.furniture.Id, StashGame.Skin(info), StashGame.Alt(info), amount)));
    }

    // Asks the host to place a stored entry (furniture with contents) where this guest chose.
    public static void RequestPlace(BuildingSystem.FurnitureInfo info, Piece piece)
    {
        if (pending != null)
        {
            BuildGuest.Warn();
            return;
        }
        string key = KeyOf(info);
        if (key == null || piece == null)
        {
            BuildGuest.Warn();
            return;
        }
        int id = ++lastReqId;
        float[] pos = { piece.Position.x, piece.Position.y, piece.Position.z };
        float[] rot = { piece.Rotation.x, piece.Rotation.y, piece.Rotation.z, piece.Rotation.w };
        float[] child = { piece.ChildRotation.x, piece.ChildRotation.y, piece.ChildRotation.z, piece.ChildRotation.w };
        if (!Session.Send(Session.HostId, StashWire.Channel, StashWire.Place(id, key, piece.Manager, pos, rot, child), true))
        {
            BuildGuest.Warn();
            return;
        }
        pending = new PendingPlace();
        pending.ReqId = id;
        pending.Key = key;
        pending.SentAt = Time.unscaledTime;
    }

    private static void Forward(string payload)
    {
        Session.Send(Session.HostId, StashWire.Channel, payload, true);
        quietUntil = Time.unscaledTime + QuietSeconds;
    }

    private static void OnAck(StashMsg m)
    {
        if (pending == null || pending.ReqId != m.ReqId) return;
        string key = pending.Key;
        pending = null;
        if (!m.Ok)
        {
            BuildGuest.Notice("The host refused: " + m.Reason);
            BuildGuest.Warn();
            return;
        }
        BuildingSystem.FurnitureInfo info = FindByKey(key);
        if (info != null) Drop(info);
        StashGame.RefreshMenu();
    }

    // A snapshot that crosses a change this guest just sent would undo it for a moment, and one during a move would
    // take the move's phantom entry away, so it waits.
    private static void ApplySnap(StashMsg m)
    {
        if (m.Rev <= lastRev) return;
        if (Time.unscaledTime < quietUntil || BuildGuest.HoldsPhantom)
        {
            if (!skipped) CoopLog.Log.Info("coop: stash snapshot " + m.Rev + " from the host waits, " + (BuildGuest.HoldsPhantom ? "a piece is in hand" : "a stash change is still on its way"));
            skipped = true;
            return;
        }
        BuildingSystem system = StashGame.System;
        if (system == null || system.availableFurnitures == null) return;
        lastRev = m.Rev;
        applying = true;
        bool changed = false;
        try
        {
            List<StashEntry> local = new List<StashEntry>();
            List<string> localKeys = new List<string>();
            List<BuildingSystem.FurnitureInfo> list = system.availableFurnitures;
            for (int i = 0; i < list.Count; i++)
            {
                BuildingSystem.FurnitureInfo info = list[i];
                if (!StashGame.Shareable(info)) continue;
                string key = KeyOf(info);
                if (key != null) localKeys.Add(key);
                else if (info.amount > 0) local.Add(StashGame.EntryOf(info, null));
            }
            List<StashEntry> add;
            List<StashEntry> remove;
            StashDiff.Plain(local, m.Entries, out add, out remove);
            for (int i = 0; i < remove.Count; i++) changed |= RemovePlain(remove[i]);
            for (int i = 0; i < add.Count; i++)
            {
                Furniture furniture = StashGame.Resolve(add[i].Id);
                if (furniture == null) continue;
                system.AddFurniture(furniture, add[i].Amount, StashGame.Meta(add[i].Skin, add[i].Alt));
                changed = true;
            }
            List<string> drop;
            List<StashEntry> stored;
            StashDiff.Stored(localKeys, m.Entries, out drop, out stored);
            for (int i = 0; i < drop.Count; i++)
            {
                BuildingSystem.FurnitureInfo info = FindByKey(drop[i]);
                if (info == null) continue;
                Drop(info);
                changed = true;
            }
            for (int i = 0; i < stored.Count; i++) changed |= AddPlaceholder(stored[i]);
        }
        finally
        {
            applying = false;
        }
        if (changed)
        {
            StashGame.RefreshMenu();
            CoopLog.Log.Info("coop: stash snapshot " + m.Rev + " from the host applied, " + m.Entries.Count + " entries");
        }
    }

    private static bool RemovePlain(StashEntry e)
    {
        bool changed = false;
        int left = e.Amount;
        while (left > 0)
        {
            BuildingSystem.FurnitureInfo info = StashGame.FindPlain(e.Id, e.Skin, e.Alt);
            if (info == null) break;
            int take = Math.Min(left, info.amount);
            if (!StashGame.System.RemoveFurniture(info, take, false)) break;
            left -= take;
            changed = true;
        }
        return changed;
    }

    private static bool AddPlaceholder(StashEntry e)
    {
        Furniture furniture = StashGame.Resolve(e.Id);
        if (furniture == null) return false;
        GameObject stand = new GameObject(PlaceholderName);
        stand.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(stand);
        BuildingSystem.FurnitureInfo info = new BuildingSystem.FurnitureInfo(furniture, StashGame.Meta(e.Skin, e.Alt), null, stand, 1, null);
        placeholders[info] = e.Key;
        StashGame.System.availableFurnitures.Add(info);
        return true;
    }

    // Takes a stored entry out of the local stash without the game's own removal, and destroys its hidden object:
    // the host owns the real one.
    private static void Drop(BuildingSystem.FurnitureInfo info)
    {
        BuildingSystem system = StashGame.System;
        if (system != null && system.availableFurnitures != null) system.availableFurnitures.Remove(info);
        placeholders.Remove(info);
        if (info.gameObject != null) UnityEngine.Object.Destroy(info.gameObject);
    }

    private static void DropPlaceholders()
    {
        if (placeholders.Count == 0) return;
        List<BuildingSystem.FurnitureInfo> all = new List<BuildingSystem.FurnitureInfo>(placeholders.Keys);
        for (int i = 0; i < all.Count; i++) Drop(all[i]);
        placeholders.Clear();
        StashGame.RefreshMenu();
    }

    private static string KeyOf(BuildingSystem.FurnitureInfo info)
    {
        string key;
        if (info != null && placeholders.TryGetValue(info, out key)) return key;
        return StashGame.KeyOf(info);
    }

    private static BuildingSystem.FurnitureInfo FindByKey(string key)
    {
        List<BuildingSystem.FurnitureInfo> list = StashGame.System == null ? null : StashGame.System.availableFurnitures;
        if (list == null || key == null) return null;
        for (int i = 0; i < list.Count; i++)
        {
            if (StashGame.IsStored(list[i]) && KeyOf(list[i]) == key) return list[i];
        }
        return null;
    }
}
