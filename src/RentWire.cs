using System;
using System.Collections.Generic;
using System.Globalization;

internal sealed class RentMessage
{
    public bool Ack;
    public string Id;
    public ulong Peer;
    public long Oc;
    public long RmTenths;
}

internal static class RentWire
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Payment(string id, ulong peer, long oc, long rmTenths)
    {
        return "RENT|" + id + "|" + peer.ToString(Inv) + "|" + oc.ToString(Inv) + "|" + rmTenths.ToString(Inv);
    }

    public static string Ack(string id, ulong peer)
    {
        return "ACK|" + id + "|" + peer.ToString(Inv);
    }

    public static bool TryParse(string text, out RentMessage message)
    {
        message = null;
        if (string.IsNullOrEmpty(text) || text.Length > 160) return false;
        string[] f = text.Split('|');
        bool ack = f.Length == 3 && f[0] == "ACK";
        if (!ack && (f.Length != 5 || f[0] != "RENT")) return false;
        if (!ValidId(f[1])) return false;
        ulong peer;
        if (!ulong.TryParse(f[2], NumberStyles.None, Inv, out peer) || peer == 0) return false;
        long oc = 0;
        long rm = 0;
        if (!ack && (!long.TryParse(f[3], NumberStyles.None, Inv, out oc) || !long.TryParse(f[4], NumberStyles.None, Inv, out rm) || oc > int.MaxValue || rm > int.MaxValue || (oc == 0 && rm == 0))) return false;
        message = new RentMessage { Ack = ack, Id = f[1], Peer = peer, Oc = oc, RmTenths = rm };
        return true;
    }

    private static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 32) return false;
        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
        }
        return true;
    }
}

internal sealed class RentLedger
{
    private readonly Dictionary<string, RentMessage> pending = new Dictionary<string, RentMessage>();
    private readonly HashSet<string> seen = new HashSet<string>();

    public int PendingCount { get { return pending.Count; } }

    public bool Add(string id, ulong peer, long oc, long rmTenths)
    {
        RentMessage msg;
        if (!RentWire.TryParse(RentWire.Payment(id, peer, oc, rmTenths), out msg) || pending.ContainsKey(id)) return false;
        pending.Add(id, msg);
        return true;
    }

    public bool Acknowledge(string id, ulong peer)
    {
        RentMessage msg;
        if (id == null || !pending.TryGetValue(id, out msg) || msg.Peer != peer) return false;
        return pending.Remove(id);
    }

    public bool FirstDelivery(string id)
    {
        return id != null && seen.Add(id);
    }

    public List<RentMessage> Pending()
    {
        return new List<RentMessage>(pending.Values);
    }
}
