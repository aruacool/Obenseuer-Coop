using System;
using System.Collections.Generic;
using Newtonsoft.Json;

internal sealed class RentJournalEntry
{
    public string Id;
    public ulong Peer;
    public long Oc;
    public long RmTenths;
    public ulong Anchor;
    public bool Applied;
    public bool Committed;
    public bool Acknowledged;
}

internal sealed class RentJournalData
{
    public int Version = 1;
    public ulong Watermark;
    public bool Uncertain;
    public List<RentJournalEntry> Entries = new List<RentJournalEntry>();
}

// Pure write-ahead ledger. The caller must persist every successful transition before acting on it.
internal sealed class RentJournal
{
    private const int MaxEntries = 8192;
    private const int MaxBytes = 2 * 1024 * 1024;
    private RentJournalData data = new RentJournalData();
    public int Count { get { return data.Entries.Count; } }
    public ulong Watermark { get { return data.Watermark; } }

    public bool Stage(ulong anchor, RentMessage[] messages)
    {
        if (anchor == 0 || anchor <= data.Watermark || messages == null || messages.Length == 0 || data.Entries.Count + messages.Length > MaxEntries) return false;
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (RentJournalEntry entry in data.Entries) ids.Add(entry.Id);
        foreach (RentMessage message in messages)
        {
            RentMessage parsed;
            if (message == null || !RentWire.TryParse(RentWire.Payment(message.Id, message.Peer, message.Oc, message.RmTenths), out parsed) || !ids.Add(message.Id)) return false;
        }
        foreach (RentMessage message in messages)
        {
            data.Entries.Add(new RentJournalEntry { Id = message.Id, Peer = message.Peer, Oc = message.Oc, RmTenths = message.RmTenths, Anchor = anchor });
        }
        return true;
    }

    public bool Applied(string[] ids)
    {
        if (ids == null || ids.Length == 0) return false;
        HashSet<string> wanted = new HashSet<string>(ids, StringComparer.Ordinal);
        if (wanted.Count != ids.Length) return false;
        foreach (RentJournalEntry entry in data.Entries) if (wanted.Contains(entry.Id) && entry.Applied) return false;
        int found = 0;
        foreach (RentJournalEntry entry in data.Entries) if (wanted.Contains(entry.Id)) found++;
        if (found != wanted.Count) return false;
        foreach (RentJournalEntry entry in data.Entries) if (wanted.Contains(entry.Id)) entry.Applied = true;
        return true;
    }

    public bool ConfirmSaved(ulong savedAnchor)
    {
        if (data.Uncertain) return false;
        if (savedAnchor < data.Watermark) return false;
        foreach (RentJournalEntry entry in data.Entries)
        {
            if (!entry.Committed && entry.Anchor <= savedAnchor && !entry.Applied) return false;
        }
        foreach (RentJournalEntry entry in data.Entries)
        {
            if (entry.Applied && entry.Anchor <= savedAnchor)
            {
                entry.Committed = true;
                if (entry.Anchor > data.Watermark) data.Watermark = entry.Anchor;
            }
        }
        return true;
    }

    // A load: shares the loaded save never contained are dropped. Loading a save older than a shared
    // payment is allowed; the watermark stays, so payment times shared once are never shared again.
    public bool Reconcile(ulong loadedAnchor)
    {
        if (data.Uncertain) return false;
        if (loadedAnchor >= data.Watermark && !ConfirmSaved(loadedAnchor)) return false;
        data.Entries.RemoveAll(delegate (RentJournalEntry entry) { return !entry.Committed && entry.Anchor > loadedAnchor; });
        return true;
    }

    public void MarkUncertain() { data.Uncertain = true; }

    public bool Ack(string id, ulong peer)
    {
        foreach (RentJournalEntry entry in data.Entries)
        {
            if (entry.Id != id || entry.Peer != peer || !entry.Committed) continue;
            entry.Acknowledged = true;
            return true;
        }
        return false;
    }

    public List<RentJournalEntry> Deliverable()
    {
        List<RentJournalEntry> result = new List<RentJournalEntry>();
        foreach (RentJournalEntry entry in data.Entries) if (entry.Committed && !entry.Acknowledged) result.Add(entry);
        return result;
    }

    public string Serialize() { return JsonConvert.SerializeObject(data); }

    public static RentJournal Parse(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > MaxBytes) return null;
        try
        {
            RentJournalData value = JsonConvert.DeserializeObject<RentJournalData>(text, new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None, MaxDepth = 16 });
            if (value == null || value.Version != 1 || value.Entries == null || value.Entries.Count > MaxEntries) return null;
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (RentJournalEntry entry in value.Entries)
            {
                RentMessage parsed;
                if (entry == null || entry.Anchor == 0 || !ids.Add(entry.Id) || !RentWire.TryParse(RentWire.Payment(entry.Id, entry.Peer, entry.Oc, entry.RmTenths), out parsed)) return null;
                if ((entry.Committed && (!entry.Applied || entry.Anchor > value.Watermark)) || (entry.Acknowledged && !entry.Committed)) return null;
            }
            RentJournal journal = new RentJournal();
            journal.data = value;
            return journal;
        }
        catch (Exception) { return null; }
    }
}
