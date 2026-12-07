using System;
using System.Collections.Generic;

internal sealed class RentShare
{
    public ulong Peer;
    public long Oc;
    public long RmTenths;
}

internal static class RentBatch
{
    public static List<RentShare> Plan(long oc, long rmTenths, ulong[] players)
    {
        if (oc < 0 || rmTenths < 0 || players == null || players.Length == 0) return null;
        ulong[] sorted = (ulong[])players.Clone();
        Array.Sort(sorted);
        List<RentShare> shares = new List<RentShare>();
        for (int i = 0; i < sorted.Length; i++)
        {
            if (sorted[i] == 0 || (i > 0 && sorted[i] == sorted[i - 1])) return null;
            RentShare share = new RentShare();
            share.Peer = sorted[i];
            share.Oc = RentSplit.Share(oc, sorted.Length, i);
            share.RmTenths = RentSplit.Share(rmTenths, sorted.Length, i);
            shares.Add(share);
        }
        return shares;
    }
}
