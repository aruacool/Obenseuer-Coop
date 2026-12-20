using System.Collections.Generic;
using System.Diagnostics;

// Pure helpers that keep container sync work off single frames (no Unity references, unit tested).

// A bounded amount of work per frame: at most MaxItems items and MaxMilliseconds of wall time.
internal struct FrameBudget
{
    private readonly int maxItems;
    private readonly long maxTicks;
    private readonly long startTicks;
    private int used;

    public FrameBudget(int maxItems, double maxMilliseconds)
    {
        this.maxItems = maxItems;
        maxTicks = (long)(maxMilliseconds * Stopwatch.Frequency / 1000.0);
        startTicks = Stopwatch.GetTimestamp();
        used = 0;
    }

    public int Used
    {
        get { return used; }
    }

    // True when one more item may be processed this frame. The first item is always allowed.
    public bool Next()
    {
        if (used > 0 && (used >= maxItems || Stopwatch.GetTimestamp() - startTicks >= maxTicks)) return false;
        used++;
        return true;
    }
}

// Digest comparisons waiting for a frame with budget: one entry per container key, the newest hash wins,
// first come first served, bounded.
internal sealed class DigestQueue
{
    private readonly Dictionary<string, string> hashes = new Dictionary<string, string>();
    private readonly Queue<string> order = new Queue<string>();
    private readonly int capacity;

    public DigestQueue(int capacity)
    {
        this.capacity = capacity;
    }

    public int Count
    {
        get { return hashes.Count; }
    }

    // False when the queue is full and the key is not already waiting.
    public bool Add(string key, string hash)
    {
        if (key == null || hash == null) return false;
        if (hashes.ContainsKey(key))
        {
            hashes[key] = hash;
            return true;
        }
        if (hashes.Count >= capacity) return false;
        hashes[key] = hash;
        order.Enqueue(key);
        return true;
    }

    public bool TryTake(out string key, out string hash)
    {
        while (order.Count > 0)
        {
            key = order.Dequeue();
            if (hashes.TryGetValue(key, out hash))
            {
                hashes.Remove(key);
                return true;
            }
        }
        key = null;
        hash = null;
        return false;
    }

    public void Clear()
    {
        hashes.Clear();
        order.Clear();
    }
}

// Background repair blobs in flight per peer. The blob layer allows 16 transfers per peer; repairs may use only
// Cap of them so an interactive container open always finds room.
internal sealed class RepairSlots
{
    private readonly Dictionary<int, ulong> peerOf = new Dictionary<int, ulong>();
    private readonly Dictionary<int, float> sentAt = new Dictionary<int, float>();
    private readonly List<int> expired = new List<int>();
    private readonly Dictionary<ulong, int> count = new Dictionary<ulong, int>();
    public readonly int Cap;

    public RepairSlots(int cap)
    {
        Cap = cap;
    }

    public bool CanSend(ulong peer)
    {
        int n;
        return !count.TryGetValue(peer, out n) || n < Cap;
    }

    public int InFlight(ulong peer)
    {
        int n;
        return count.TryGetValue(peer, out n) ? n : 0;
    }

    public void Add(ulong peer, int id, float now)
    {
        if (id < 0 || peerOf.ContainsKey(id)) return;
        peerOf[id] = peer;
        sentAt[id] = now;
        int n;
        count.TryGetValue(peer, out n);
        count[peer] = n + 1;
    }

    // Returns true when the finished blob was a repair.
    public bool Finish(int id)
    {
        ulong peer;
        if (!peerOf.TryGetValue(id, out peer)) return false;
        peerOf.Remove(id);
        sentAt.Remove(id);
        int n;
        if (count.TryGetValue(peer, out n))
        {
            if (n <= 1) count.Remove(peer);
            else count[peer] = n - 1;
        }
        return true;
    }

    // Frees slots whose blob never reported back (the blob layer gives up after 60 s), so repairs cannot stop for good.
    public int Expire(float now, float maxAge)
    {
        expired.Clear();
        foreach (KeyValuePair<int, float> pair in sentAt)
        {
            if (now - pair.Value >= maxAge) expired.Add(pair.Key);
        }
        for (int i = 0; i < expired.Count; i++) Finish(expired[i]);
        return expired.Count;
    }

    public void Clear()
    {
        peerOf.Clear();
        sentAt.Clear();
        count.Clear();
    }
}

// Expiry of the guest's "already asked" marks. The old code only expired them once there were MORE than MaxSync,
// but stopped adding at MaxSync, so after 256 distinct asks no container was ever repaired again.
internal static class SyncMarks
{
    public static void Expire(Dictionary<string, float> marks, float now, float maxAge, List<string> scratch)
    {
        if (marks.Count == 0) return;
        scratch.Clear();
        foreach (KeyValuePair<string, float> pair in marks)
        {
            if (now - pair.Value >= maxAge) scratch.Add(pair.Key);
        }
        for (int i = 0; i < scratch.Count; i++) marks.Remove(scratch[i]);
    }
}
