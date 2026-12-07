using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Transaction IDs travel in the same profile document as the guest's wallet and inventory.
// The selected profile, not a separate sidecar, decides which transactions have been applied.
internal sealed class ProfileReceipts
{
    private const string Key = "CoopTransactionReceipts";
    private const int MaxIds = 4096;
    private const int MaxTracked = 128;
    private readonly HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> confirmed = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<string, string> confirmationHashes = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly HashSet<string> everSent = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> sent = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
    private readonly Queue<string> sentOrder = new Queue<string>();

    public bool Restore(byte[] data)
    {
        HashSet<string> loaded = new HashSet<string>(StringComparer.Ordinal);
        if (data != null)
        {
            try
            {
                JObject root = JObject.Parse(Encoding.UTF8.GetString(data).TrimStart('\uFEFF'));
                JToken value;
                if (root.TryGetValue(Key, out value))
                {
                    JArray array = value as JArray;
                    if (array == null || array.Count > MaxIds) return false;
                    foreach (JToken token in array)
                    {
                        if (token.Type != JTokenType.String) return false;
                        string id = (string)token;
                        if (!ValidId(id) || !loaded.Add(id)) return false;
                    }
                }
            }
            catch (Exception) { return false; }
        }
        ids.Clear();
        foreach (string id in loaded) ids.Add(id);
        confirmed.Clear();
        confirmationHashes.Clear();
        everSent.Clear();
        everSent.UnionWith(loaded);
        sent.Clear();
        sentOrder.Clear();
        return true;
    }

    public bool Add(string id)
    {
        return CanAdd(id) && (ids.Contains(id) || ids.Add(id));
    }

    public bool CanAdd(string id) { return ValidId(id) && (ids.Contains(id) || ids.Count < MaxIds); }
    public bool Contains(string id) { return id != null && ids.Contains(id); }
    public bool Confirmed(string id) { return id != null && confirmed.Contains(id); }
    public string ConfirmedHash(string id)
    {
        string sha;
        return id != null && confirmationHashes.TryGetValue(id, out sha) ? sha : null;
    }

    public void ConfirmRestored(string sha)
    {
        if (string.IsNullOrEmpty(sha)) return;
        foreach (string id in ids) { confirmed.Add(id); confirmationHashes[id] = sha; }
    }

    public bool RemoveUnconfirmed(string id)
    {
        if (id == null || confirmed.Contains(id) || everSent.Contains(id)) return false;
        return ids.Remove(id);
    }

    public byte[] Embed(byte[] document)
    {
        if (document == null) return null;
        string json = Encoding.UTF8.GetString(document).TrimStart('\uFEFF');
        try
        {
            JObject root = JObject.Parse(json);
            if (root.Property(Key) != null) return null;
            int end = json.Length - 1;
            while (end >= 0 && char.IsWhiteSpace(json[end])) end--;
            if (end < 0 || json[end] != '}') return null;
            List<string> sorted = new List<string>(ids);
            sorted.Sort(StringComparer.Ordinal);
            string property = JsonConvert.SerializeObject(sorted);
            string prefix = root.Count == 0 ? "" : ",";
            return new UTF8Encoding(false).GetBytes(json.Substring(0, end) + prefix + "\"" + Key + "\":" + property + json.Substring(end));
        }
        catch (Exception) { return null; }
    }

    public void Track(string sha, byte[] document)
    {
        if (string.IsNullOrEmpty(sha)) return;
        ProfileReceipts snapshot = new ProfileReceipts();
        if (!snapshot.Restore(document)) return;
        everSent.UnionWith(snapshot.ids);
        if (!sent.ContainsKey(sha)) sentOrder.Enqueue(sha);
        sent[sha] = new HashSet<string>(snapshot.ids, StringComparer.Ordinal);
        while (sentOrder.Count > MaxTracked) sent.Remove(sentOrder.Dequeue());
    }

    public void Ack(string sha)
    {
        HashSet<string> snapshot;
        if (sha == null || !sent.TryGetValue(sha, out snapshot)) return;
        confirmed.UnionWith(snapshot);
        foreach (string id in snapshot) confirmationHashes[id] = sha;
        sent.Remove(sha);
    }

    private static bool ValidId(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
        }
        return true;
    }
}
