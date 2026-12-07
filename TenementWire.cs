using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

internal static class TenementWire
{
    public const string Blob = "tenement-state-v1";
    private const int MaxText = 4000000;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    public static int Remaining(int current, int elapsed)
    {
        if (elapsed <= 0) return current;
        return current <= elapsed ? 1 : current - elapsed;
    }

    public static string Snapshot(int revision, string world, string guid, string json)
    {
        if (revision <= 0 || string.IsNullOrEmpty(world) || string.IsNullOrEmpty(guid) || string.IsNullOrEmpty(json)) return null;
        string result = "TS1|" + revision.ToString(CultureInfo.InvariantCulture) + "|" + Encode(world) + "|" + Encode(guid) + "|" + Encode(json);
        return result.Length <= MaxText ? result : null;
    }

    public static bool TrySnapshot(string text, out int revision, out string world, out string guid, out string json)
    {
        revision = -1;
        world = null;
        guid = null;
        json = null;
        if (string.IsNullOrEmpty(text) || text.Length > MaxText) return false;
        string[] p = text.Split('|');
        if (p.Length != 5 || p[0] != "TS1" || !int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out revision) || revision <= 0) return false;
        try
        {
            world = Decode(p[2]);
            guid = Decode(p[3]);
            json = Decode(p[4]);
            return !string.IsNullOrEmpty(world) && world.Length <= 128 && !string.IsNullOrEmpty(guid) && guid.Length <= 128 && !string.IsNullOrEmpty(json);
        }
        catch (FormatException) { return false; }
        catch (DecoderFallbackException) { return false; }
    }

    public static string Timer(string world, int revision, string key, int seconds)
    {
        if (string.IsNullOrEmpty(world) || revision <= 0 || string.IsNullOrEmpty(key) || key.Length > 200 || seconds <= 0) return null;
        return "TIME|" + world + "|" + revision.ToString(CultureInfo.InvariantCulture) + "|" + Encode(key) + "|" + seconds.ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryReadTimer(string text, string world, int revision, out string key, out int seconds)
    {
        key = null;
        seconds = 0;
        if (string.IsNullOrEmpty(text) || text.Length > 1400 || string.IsNullOrEmpty(world) || revision <= 0) return false;
        string[] p = text.Split('|');
        int stamp;
        if (p.Length != 5 || p[0] != "TIME" || p[1] != world ||
            !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out stamp) || stamp != revision ||
            !int.TryParse(p[4], NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || seconds <= 0) return false;
        try { key = Decode(p[3]); }
        catch (FormatException) { return false; }
        catch (DecoderFallbackException) { return false; }
        return key.Length > 0 && key.Length <= 200;
    }

    public static bool TryControl(string text, out bool request, out string world, out int revision, out bool success)
    {
        request = false;
        world = null;
        revision = -1;
        success = false;
        if (string.IsNullOrEmpty(text) || text.Length > 180) return false;
        string[] p = text.Split('|');
        if ((p.Length != 2 || p[0] != "REQ") && (p.Length != 4 || p[0] != "ACK")) return false;
        if (string.IsNullOrEmpty(p[1]) || p[1].Length > 128) return false;
        foreach (char c in p[1])
            if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))) return false;
        world = p[1];
        request = p[0] == "REQ";
        if (request) return true;
        if (!int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out revision) || revision <= 0 || (p[3] != "0" && p[3] != "1")) return false;
        success = p[3] == "1";
        return true;
    }

    private static string Encode(string text) { return Convert.ToBase64String(Utf8.GetBytes(text)); }
    private static string Decode(string text) { return Utf8.GetString(Convert.FromBase64String(text)); }
}

// Tracks which connected guests have acknowledged the current structural state.
internal sealed class TenementDelivery
{
    private readonly Dictionary<ulong, int> acknowledged = new Dictionary<ulong, int>();
    private string signature;
    public int Revision { get; private set; }

    public bool Update(string value)
    {
        if (value == null || value == signature || Revision == int.MaxValue) return false;
        signature = value;
        Revision++;
        return true;
    }

    public bool Owes(ulong peer)
    {
        int value;
        return peer != 0 && Revision > 0 && (!acknowledged.TryGetValue(peer, out value) || value != Revision);
    }

    public void Acknowledge(ulong peer, int revision)
    {
        if (peer != 0 && revision == Revision && revision > 0) acknowledged[peer] = revision;
    }

    public void Forget(ulong peer) { acknowledged.Remove(peer); }
    public void Reset() { acknowledged.Clear(); signature = null; Revision = 0; }
}

internal enum TenementInboxResult { Ignore, Pending, Acknowledge, Conflict }

// A newer return to the already-applied state must discard any older queued update.
internal sealed class TenementInbox
{
    private string appliedJson;
    private string appliedGuid;
    public int Received { get; private set; }
    public int PendingRevision { get; private set; }
    public string PendingJson { get; private set; }
    public string PendingGuid { get; private set; }

    public TenementInbox() { Reset(); }

    public TenementInboxResult Receive(int revision, string guid, string json)
    {
        if (revision <= 0 || string.IsNullOrEmpty(guid) || string.IsNullOrEmpty(json)) return TenementInboxResult.Ignore;
        if (revision == Received)
        {
            if (guid == appliedGuid) return TenementInboxResult.Acknowledge;
            PendingRevision = revision;
            PendingGuid = guid;
            PendingJson = json;
            return TenementInboxResult.Conflict;
        }
        if (revision < Received || revision <= PendingRevision) return TenementInboxResult.Ignore;
        if (Received >= 0 && json == appliedJson && guid == appliedGuid)
        {
            Received = revision;
            ClearPending();
            return TenementInboxResult.Acknowledge;
        }
        PendingRevision = revision;
        PendingGuid = guid;
        PendingJson = json;
        return TenementInboxResult.Pending;
    }

    public int Applied()
    {
        if (PendingRevision <= 0) return -1;
        Received = PendingRevision;
        appliedJson = PendingJson;
        appliedGuid = PendingGuid;
        ClearPending();
        return Received;
    }

    public void ClearPending()
    {
        PendingRevision = -1;
        PendingJson = null;
        PendingGuid = null;
    }

    public void Reset()
    {
        Received = -1;
        appliedJson = null;
        appliedGuid = null;
        ClearPending();
    }
}
