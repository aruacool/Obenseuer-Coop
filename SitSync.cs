using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

internal static class SitSync
{
    public const string Channel = "sit";
    private const float CheckInterval = 0.1f;
    private const float ResendInterval = 1f;
    private const float StaleAfter = 3f;
    private static readonly Dictionary<ulong, SitWire.SitRecord> records = new Dictionary<ulong, SitWire.SitRecord>();
    private static float nextCheck;
    private static float nextSend;
    private static string last = "";
    // This player's own place in a bed, for their own figure (EmoteView.Self).
    private static SitWire.SitRecord mine;
    private static readonly List<ulong> row = new List<ulong>();

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (!Session.IsInLobby)
        {
            if (mine != null) BedSpot.ShowSelf(false);
            mine = null;
            return;
        }
        if (now < nextCheck) return;
        nextCheck = now + CheckInterval;
        Vector3 pos;
        float yaw;
        bool lying = BedSpot.Local(out pos, out yaw);
        mine = lying ? new SitWire.SitRecord { Lying = true, X = pos.x, Y = pos.y, Z = pos.z, Yaw = yaw } : null;
        BedSpot.ShowSelf(lying);
        string text = lying ? SitWire.Bed(pos.x, pos.y, pos.z, yaw) : LocalSeat(out pos, out yaw) ? SitWire.Seat(pos.x, pos.y, pos.z, yaw) : "";
        if (text.Length > 0)
        {
            if (text == last && now < nextSend) return;
            nextSend = now + ResendInterval;
            Session.SendAll(Channel, text, false);
        }
        else if (last.Length > 0) Session.SendAll(Channel, SitWire.Stand(), true);
        last = text;
    }

    public static void Handle(ulong sender, string text)
    {
        SitWire.SitRecord record;
        if (!SitWire.Parse(text, out record))
        {
            CoopLog.Log.Debug("sit.parse", "ignored malformed sit from " + sender);
            return;
        }
        record.LastSeen = Time.unscaledTime;
        records[sender] = record;
    }

    public static SitWire.SitRecord Get(ulong peer)
    {
        if (peer == EmoteView.Self) return mine;
        SitWire.SitRecord record;
        if (!records.TryGetValue(peer, out record) || (!record.Sitting && !record.Lying) || Time.unscaledTime - record.LastSeen > StaleAfter) return null;
        return record;
    }

    public static bool IsLying(ulong peer)
    {
        SitWire.SitRecord record = Get(peer);
        return record != null && record.Lying;
    }

    // This player's place among those in the same bed: the first is at the back of the row, the last at the front.
    public static void Row(ulong peer, SitWire.SitRecord bed, out int index, out int count)
    {
        row.Clear();
        if (mine != null && peer != EmoteView.Self && Same(mine, bed)) row.Add(Session.Me);
        foreach (KeyValuePair<ulong, SitWire.SitRecord> pair in records)
        {
            if (pair.Key == peer || Puppet.ShellOf(pair.Key) == null) continue;
            SitWire.SitRecord other = Get(pair.Key);
            if (other != null && other.Lying && Same(other, bed)) row.Add(pair.Key);
        }
        index = BedPlace.Index(peer == EmoteView.Self ? Session.Me : peer, row);
        count = row.Count + 1;
    }

    private static bool Same(SitWire.SitRecord a, SitWire.SitRecord b)
    {
        return new Vector3(a.X - b.X, a.Y - b.Y, a.Z - b.Z).sqrMagnitude < BedPlace.SameBed * BedPlace.SameBed;
    }

    private static bool LocalSeat(out Vector3 pos, out float yaw)
    {
        pos = Vector3.zero;
        yaw = 0f;
        if (!InteractableChair.PlayerIsSitting || PlayerLocator.instance == null) return false;
        Transform parent = PlayerLocator.instance.transform.parent;
        InteractableChair chair = parent != null ? parent.GetComponent<InteractableChair>() : null;
        if (chair == null) return false;
        Transform node = chair.animationNodes != null && chair.animationNodes.Count > 0 && chair.animationNodes[0] != null ? chair.animationNodes[0].transform : null;
        pos = node != null ? node.position : chair.transform.position;
        // Straight ahead is the middle of what the seated player can see. The game's camera hangs backwards on its base,
        // and the seat holds the direction of that base.
        yaw = chair.cameraPosition != null ? Mathf.Repeat(chair.cameraPosition.eulerAngles.y + 180f, 360f) : (node != null ? node : chair.transform).eulerAngles.y;
        return true;
    }
}
