using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

internal enum RenovationStage { Unknown, Reserved, Paid, Applied, Cancelled, Executing }

internal sealed class RenovationRecord
{
    public string Id;
    public ulong Guest;
    public string Target;
    public string Contractor;
    public string Quote;
    public string ProfileHash;
    public bool Final;
    public RenovationStage Stage;
}

// Caller supplies the already-vetted world-specific file path. Never acknowledge a transition
// until Save succeeds. Failed or malformed reads leave the in-memory ledger untouched.
internal static class RenovationLedgerStore
{
    private const int MaxBytes = 1000000;

    public static bool Save(string path, RenovationLedger ledger)
    {
        if (string.IsNullOrEmpty(path) || ledger == null) return false;
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(ledger.Serialize());
            if (bytes.Length > MaxBytes) return false;
            using (FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
            return true;
        }
        catch (Exception) { return false; }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { } }
    }

    public static bool Load(string path, RenovationLedger ledger)
    {
        if (string.IsNullOrEmpty(path) || ledger == null) return false;
        try
        {
            FileInfo info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0 || info.Length > MaxBytes) return false;
            string text = File.ReadAllText(path, new UTF8Encoding(false, true));
            return ledger.TryLoad(text);
        }
        catch (Exception) { return false; }
    }
}

// Host-side reservation and replay ledger. Persist every successful state change before
// acknowledging it; this class deliberately does not perform game or disk operations.
internal sealed class RenovationLedger
{
    private sealed class Entry
    {
        public string Id;
        public ulong Guest;
        public string Target;
        public string Contractor;
        public string Quote;
        public string ProfileHash;
        public bool Final;
        public RenovationStage Stage;
    }

    private const int Limit = 1024;
    private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    public bool Reserve(string id, ulong guest, string target, string contractor, bool final)
    {
        return Reserve(id, guest, target, contractor, final, "");
    }

    public bool Reserve(string id, ulong guest, string target, string contractor, bool final, string quote)
    {
        if (!Valid(id, 80) || guest == 0 || !Valid(target, 200) || !Valid(contractor, 200) || quote == null || quote.Length > 2048) return false;
        Entry old;
        if (entries.TryGetValue(id, out old))
            return old.Guest == guest && old.Target == target && old.Contractor == contractor && old.Final == final && old.Quote == quote && old.Stage != RenovationStage.Cancelled;
        if (entries.Count >= Limit) return false;
        // Game upgrades can share a category and prerequisites, even with different ids.
        // Serialize all outstanding purchases until their final state is known.
        foreach (Entry held in entries.Values)
            if (held.Stage == RenovationStage.Reserved || held.Stage == RenovationStage.Paid || held.Stage == RenovationStage.Executing) return false;
        entries.Add(id, new Entry { Id = id, Guest = guest, Target = target, Contractor = contractor, Final = final, Quote = quote, ProfileHash = "", Stage = RenovationStage.Reserved });
        return true;
    }

    public RenovationStage StateOf(string id)
    {
        Entry entry;
        return id != null && entries.TryGetValue(id, out entry) ? entry.Stage : RenovationStage.Unknown;
    }

    public bool TryGet(string id, out RenovationRecord record)
    {
        record = null;
        Entry entry;
        if (id == null || !entries.TryGetValue(id, out entry)) return false;
        record = new RenovationRecord { Id = entry.Id, Guest = entry.Guest, Target = entry.Target,
            Contractor = entry.Contractor, Final = entry.Final, Quote = entry.Quote, ProfileHash = entry.ProfileHash, Stage = entry.Stage };
        return true;
    }

    public List<RenovationRecord> Pending()
    {
        List<RenovationRecord> found = new List<RenovationRecord>();
        foreach (Entry entry in entries.Values)
        {
            if (entry.Stage != RenovationStage.Reserved && entry.Stage != RenovationStage.Paid && entry.Stage != RenovationStage.Executing) continue;
            RenovationRecord record;
            if (TryGet(entry.Id, out record)) found.Add(record);
        }
        return found;
    }

    public bool Paid(string id, string profileHash)
    {
        Entry entry;
        if (id == null || !ValidHash(profileHash) || !entries.TryGetValue(id, out entry)) return false;
        if (entry.Stage == RenovationStage.Paid || entry.Stage == RenovationStage.Executing || entry.Stage == RenovationStage.Applied) return entry.ProfileHash == profileHash;
        if (entry.Stage != RenovationStage.Reserved) return false;
        entry.ProfileHash = profileHash;
        entry.Stage = RenovationStage.Paid;
        return true;
    }

    public bool BeginApply(string id)
    {
        Entry entry;
        if (id == null || !entries.TryGetValue(id, out entry) || entry.Stage != RenovationStage.Paid) return false;
        entry.Stage = RenovationStage.Executing;
        return true;
    }

    // Only for an execution recorded before the current game load whose effect the loaded world
    // does not contain: the save never had it, so running it again cannot apply it twice.
    public bool Retry(string id)
    {
        Entry entry;
        if (id == null || !entries.TryGetValue(id, out entry) || entry.Stage != RenovationStage.Executing) return false;
        entry.Stage = RenovationStage.Paid;
        return true;
    }

    public bool Apply(string id)
    {
        Entry entry;
        if (id == null || !entries.TryGetValue(id, out entry)) return false;
        if (entry.Stage == RenovationStage.Applied) return true;
        if (entry.Stage != RenovationStage.Executing) return false;
        entry.Stage = RenovationStage.Applied;
        return true;
    }

    public bool Cancel(string id)
    {
        Entry entry;
        if (id == null || !entries.TryGetValue(id, out entry)) return false;
        if (entry.Stage == RenovationStage.Cancelled) return true;
        if (entry.Stage != RenovationStage.Reserved) return false;
        entry.Stage = RenovationStage.Cancelled;
        return true;
    }

    public string Serialize()
    {
        List<string> keys = new List<string>(entries.Keys);
        keys.Sort(StringComparer.Ordinal);
        StringBuilder text = new StringBuilder("RL3");
        foreach (string key in keys)
        {
            Entry e = entries[key];
            text.Append(':').Append(Encode(e.Id)).Append(',').Append(e.Guest.ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(Encode(e.Target)).Append(',').Append(Encode(e.Contractor)).Append(',')
                .Append(e.Final ? '1' : '0').Append(',').Append(((int)e.Stage).ToString(CultureInfo.InvariantCulture)).Append(',').Append(Encode(e.Quote)).Append(',').Append(e.ProfileHash);
        }
        return text.ToString();
    }

    public bool TryLoad(string text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > 1000000) return false;
        string[] lines = text.Split(':');
        if (lines[0] != "RL3" || lines.Length > Limit + 1) return false;
        Dictionary<string, Entry> next = new Dictionary<string, Entry>();
        bool locked = false;
        try
        {
            for (int i = 1; i < lines.Length; i++)
            {
                string[] f = lines[i].Split(',');
                ulong guest;
                int stage;
                if (f.Length != 8 || !ulong.TryParse(f[1], NumberStyles.None, CultureInfo.InvariantCulture, out guest) || guest == 0 ||
                    (f[4] != "0" && f[4] != "1") || !int.TryParse(f[5], NumberStyles.None, CultureInfo.InvariantCulture, out stage) ||
                    stage < (int)RenovationStage.Reserved || stage > (int)RenovationStage.Executing) return false;
                Entry e = new Entry { Id = Decode(f[0]), Guest = guest, Target = Decode(f[2]), Contractor = Decode(f[3]), Final = f[4] == "1", Stage = (RenovationStage)stage, Quote = Decode(f[6]), ProfileHash = f[7] };
                if (!Valid(e.Id, 80) || !Valid(e.Target, 200) || !Valid(e.Contractor, 200) || e.Quote.Length > 2048 || next.ContainsKey(e.Id)) return false;
                if ((e.Stage == RenovationStage.Paid || e.Stage == RenovationStage.Executing || e.Stage == RenovationStage.Applied) ? !ValidHash(e.ProfileHash) : e.ProfileHash.Length != 0) return false;
                if (e.Stage == RenovationStage.Reserved || e.Stage == RenovationStage.Paid || e.Stage == RenovationStage.Executing)
                {
                    if (locked) return false;
                    locked = true;
                }
                next.Add(e.Id, e);
            }
        }
        catch (FormatException) { return false; }
        catch (DecoderFallbackException) { return false; }
        entries.Clear();
        foreach (KeyValuePair<string, Entry> pair in next) entries.Add(pair.Key, pair.Value);
        return true;
    }

    private static bool Valid(string value, int max) { return !string.IsNullOrEmpty(value) && value.Length <= max; }
    private static bool ValidHash(string value)
    {
        if (value == null || value.Length != 64) return false;
        foreach (char c in value) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }
    private static string Encode(string value) { return Convert.ToBase64String(Utf8.GetBytes(value)); }
    private static string Decode(string value) { return Utf8.GetString(Convert.FromBase64String(value)); }
}
