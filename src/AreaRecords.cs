using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using FullSerializer;

// One saved object's record of an area save file (<area>.tnmt: a header and Data:[{GUID, Data}]), its canonical
// hash, and patching records in place. The game's serializer numbers $id/$ref across the WHOLE file and writes an
// object it meets twice in full once and as {"$ref":id} after that, so a record can point into another record. The
// canonical form of a record is self-contained: every object it refers to outside itself is copied in, and its ids
// are renumbered from 1 in order of appearance, so the same object hashes the same in any file.
internal static class AreaRecords
{
    private const string DataKey = "Data";
    private const string GuidKey = "GUID";
    private const string Source = "the area file";
    // An id a lone record refers to but does not define (CanonicalOf of a record cut out of its file).
    private const string Outside = "outside";
    private const int MaxCopies = 4096;
    public const int MaxGuid = 128;

    public static bool SafeGuid(string guid)
    {
        if (string.IsNullOrEmpty(guid) || guid.Length > MaxGuid || guid.Contains("..")) return false;
        for (int i = 0; i < guid.Length; i++)
        {
            char c = guid[i];
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '/' || c == '-';
            if (!ok) return false;
        }
        return true;
    }

    public static bool Read(byte[] file, out List<KeyValuePair<string, string>> records, out string error)
    {
        records = null;
        fsData root;
        List<fsData> entries;
        if (!Parse(file, out root, out entries, out error)) return false;
        List<KeyValuePair<string, string>> found = new List<KeyValuePair<string, string>>(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            string guid = EntryGuid(entries[i]);
            fsData data = EntryData(entries[i]);
            if (guid == null || data == null) continue;
            found.Add(new KeyValuePair<string, string>(guid, fsJsonPrinter.CompressedJson(data)));
        }
        records = found;
        return true;
    }

    public static string CanonicalOf(string recordJson)
    {
        if (string.IsNullOrEmpty(recordJson)) return null;
        try
        {
            fsData node = fsJsonParser.Parse(recordJson);
            if (node == null) return null;
            Number(node);
            return fsJsonPrinter.CompressedJson(node);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static string Canonical(string guid, byte[] file)
    {
        fsData root;
        List<fsData> entries;
        string error;
        if (guid == null || !Parse(file, out root, out entries, out error)) return null;
        Dictionary<string, fsData> defs = Definitions(entries);
        for (int i = 0; i < entries.Count; i++)
        {
            if (EntryGuid(entries[i]) == guid) return CanonicalNode(EntryData(entries[i]), defs);
        }
        return null;
    }

    public static string Hash(string canonicalJson)
    {
        if (canonicalJson == null) return null;
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(canonicalJson));
            StringBuilder text = new StringBuilder(16);
            for (int i = 0; i < 8; i++) text.Append(digest[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    // GUID to canonical hash for every record of the file; null when the file does not parse. A record that cannot
    // be made canonical (a copy chain too long) is left out.
    public static Dictionary<string, string> Manifest(byte[] file)
    {
        fsData root;
        List<fsData> entries;
        string error;
        if (!Parse(file, out root, out entries, out error)) return null;
        Dictionary<string, fsData> defs = Definitions(entries);
        Dictionary<string, string> manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Count; i++)
        {
            string guid = EntryGuid(entries[i]);
            fsData data = EntryData(entries[i]);
            if (guid == null || data == null || manifest.ContainsKey(guid)) continue;
            string hash = Hash(CanonicalNode(data, defs));
            if (hash != null) manifest[guid] = hash;
        }
        return manifest;
    }

    // Replaces or appends the upserted records (canonical JSON, self-contained) and drops the removed ones. The header
    // and every other record stay as they were, except that a record which referred into a replaced or removed record
    // first gets its own copy of that object. Upserted ids go above the file's highest. A GUID both upserted and
    // removed is upserted.
    public static bool Patch(byte[] file, IList<KeyValuePair<string, string>> upserts, ICollection<string> removals, out byte[] result, out string error)
    {
        result = null;
        fsData root;
        List<fsData> entries;
        if (!Parse(file, out root, out entries, out error)) return false;
        Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Count; i++)
        {
            string guid = EntryGuid(entries[i]);
            if (guid != null && !index.ContainsKey(guid)) index[guid] = i;
        }
        List<KeyValuePair<string, fsData>> parsed = new List<KeyValuePair<string, fsData>>();
        HashSet<string> upserted = new HashSet<string>(StringComparer.Ordinal);
        HashSet<int> affected = new HashSet<int>();
        if (upserts != null)
        {
            foreach (KeyValuePair<string, string> pair in upserts)
            {
                if (!SafeGuid(pair.Key))
                {
                    error = "the GUID " + Clip(pair.Key) + " is not a safe record name";
                    return false;
                }
                fsData node;
                try { node = string.IsNullOrEmpty(pair.Value) ? null : fsJsonParser.Parse(pair.Value); }
                catch (Exception e)
                {
                    error = "the record " + pair.Key + " does not parse: " + e.Message;
                    return false;
                }
                if (node == null)
                {
                    error = "the record " + pair.Key + " is empty";
                    return false;
                }
                string outside = FirstOutsideRef(node);
                if (outside != null)
                {
                    error = "the record " + pair.Key + " refers to " + outside + " outside itself";
                    return false;
                }
                parsed.Add(new KeyValuePair<string, fsData>(pair.Key, node));
                upserted.Add(pair.Key);
                int at;
                if (index.TryGetValue(pair.Key, out at)) affected.Add(at);
            }
        }
        HashSet<int> removed = new HashSet<int>();
        if (removals != null)
        {
            foreach (string guid in removals)
            {
                int at;
                if (guid == null || upserted.Contains(guid) || !index.TryGetValue(guid, out at)) continue;
                removed.Add(at);
                affected.Add(at);
            }
        }
        if (!CopyOut(entries, affected, out error)) return false;
        List<long> ids = new List<long>();
        if (!SpliceIds.CollectIds(root, Source, "$", ids, out error)) return false;
        long ceiling = SpliceIds.MaxId(ids);
        for (int u = 0; u < parsed.Count; u++)
        {
            fsData node = parsed[u].Value;
            List<long> own = new List<long>();
            if (!SpliceIds.CollectIds(node, "the record " + parsed[u].Key, "$", own, out error)) return false;
            SpliceIds.Renumber(node, ceiling);
            ceiling += SpliceIds.MaxId(own);
            int at;
            if (index.TryGetValue(parsed[u].Key, out at)) entries[at].AsDictionary[DataKey] = node;
            else
            {
                Dictionary<string, fsData> entry = new Dictionary<string, fsData>(StringComparer.Ordinal);
                entry[GuidKey] = new fsData(parsed[u].Key);
                entry[DataKey] = node;
                index[parsed[u].Key] = entries.Count;
                entries.Add(new fsData(entry));
            }
        }
        if (removed.Count != 0)
        {
            List<fsData> kept = new List<fsData>(entries.Count - removed.Count);
            for (int i = 0; i < entries.Count; i++) if (!removed.Contains(i)) kept.Add(entries[i]);
            root.AsDictionary[DataKey] = new fsData(kept);
        }
        string json = fsJsonPrinter.CompressedJson(root);
        byte[] bytes = Encode(json, HasBom(file));
        if (!GuestSplice.IdPairs(bytes, out error))
        {
            error = "the patched area file does not hold together: " + error;
            return false;
        }
        result = bytes;
        return true;
    }

    private static string CanonicalNode(fsData data, Dictionary<string, fsData> defs)
    {
        if (data == null) return null;
        fsData copy = Copy(data);
        HashSet<string> inside = new HashSet<string>(StringComparer.Ordinal);
        Defined(copy, inside);
        int budget = MaxCopies;
        if (!Resolve(copy, defs, inside, ref budget)) return null;
        Number(copy);
        return fsJsonPrinter.CompressedJson(copy);
    }

    // Each {"$ref":id} whose object lies outside the record becomes a copy of that object (with its $id, so later
    // references to it inside the record still resolve), and the copy is resolved in turn.
    private static bool Resolve(fsData node, Dictionary<string, fsData> defs, HashSet<string> inside, ref int budget)
    {
        if (node == null) return true;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> dictionary = node.AsDictionary;
            string reference = ReferenceId(dictionary);
            if (reference != null)
            {
                fsData source;
                if (inside.Contains(reference) || !defs.TryGetValue(reference, out source)) return true;
                if (--budget < 0) return false;
                dictionary.Clear();
                foreach (KeyValuePair<string, fsData> pair in Copy(source).AsDictionary) dictionary[pair.Key] = pair.Value;
                Defined(node, inside);
            }
            foreach (fsData child in new List<fsData>(dictionary.Values))
            {
                if (!Resolve(child, defs, inside, ref budget)) return false;
            }
            return true;
        }
        if (node.IsList)
        {
            List<fsData> list = node.AsList;
            for (int i = 0; i < list.Count; i++)
            {
                if (!Resolve(list[i], defs, inside, ref budget)) return false;
            }
        }
        return true;
    }

    // Renumbers $id and $ref from 1 in order of appearance; a $ref to an id the node does not define becomes "outside".
    private static void Number(fsData node)
    {
        HashSet<string> defined = new HashSet<string>(StringComparer.Ordinal);
        Defined(node, defined);
        Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);
        NumberWalk(node, defined, map);
    }

    private static void NumberWalk(fsData node, HashSet<string> defined, Dictionary<string, string> map)
    {
        if (node == null) return;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> dictionary = node.AsDictionary;
            fsData value;
            if (dictionary.TryGetValue(SpliceIds.IdKey, out value) && value != null && value.IsString)
            {
                dictionary[SpliceIds.IdKey] = new fsData(MapId(value.AsString, map));
            }
            string reference = ReferenceId(dictionary);
            if (reference != null)
            {
                dictionary[SpliceIds.RefKey] = new fsData(defined.Contains(reference) ? MapId(reference, map) : Outside);
                return;
            }
            foreach (KeyValuePair<string, fsData> pair in new List<KeyValuePair<string, fsData>>(dictionary))
            {
                if (pair.Key == SpliceIds.IdKey) continue;
                NumberWalk(pair.Value, defined, map);
            }
            return;
        }
        if (node.IsList)
        {
            List<fsData> list = node.AsList;
            for (int i = 0; i < list.Count; i++) NumberWalk(list[i], defined, map);
        }
    }

    private static string MapId(string old, Dictionary<string, string> map)
    {
        string mapped;
        if (!map.TryGetValue(old, out mapped))
        {
            mapped = (map.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            map[old] = mapped;
        }
        return mapped;
    }

    // Before a record is replaced or removed, every other record's reference into it gets its own copy of the object.
    private static bool CopyOut(List<fsData> entries, HashSet<int> affected, out string error)
    {
        error = null;
        if (affected.Count == 0) return true;
        Dictionary<string, int> owner = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, fsData> defs = new Dictionary<string, fsData>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Count; i++) Index(entries[i], i, owner, defs);
        for (int pass = 0; ; pass++)
        {
            fsData node = null;
            int at = -1;
            for (int i = 0; i < entries.Count && node == null; i++)
            {
                if (affected.Contains(i)) continue;
                node = FirstDangling(entries[i], owner, affected);
                at = i;
            }
            if (node == null) return true;
            if (pass >= MaxCopies)
            {
                error = "more than " + MaxCopies + " objects are shared with the records being changed";
                return false;
            }
            string id = ReferenceId(node.AsDictionary);
            fsData source;
            if (!defs.TryGetValue(id, out source))
            {
                error = "the shared object " + id + " was not found";
                return false;
            }
            Dictionary<string, fsData> target = node.AsDictionary;
            target.Clear();
            foreach (KeyValuePair<string, fsData> pair in Copy(source).AsDictionary) target[pair.Key] = pair.Value;
            Reown(node, at, owner);
        }
    }

    private static string FirstOutsideRef(fsData node)
    {
        HashSet<string> defined = new HashSet<string>(StringComparer.Ordinal);
        Defined(node, defined);
        return OutsideWalk(node, defined);
    }

    private static string OutsideWalk(fsData node, HashSet<string> defined)
    {
        if (node == null) return null;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> dictionary = node.AsDictionary;
            fsData value;
            if (dictionary.TryGetValue(SpliceIds.RefKey, out value))
            {
                string reference = value != null && value.IsString ? value.AsString : null;
                return reference != null && defined.Contains(reference) ? null : (reference ?? "a non-string $ref");
            }
            foreach (fsData child in dictionary.Values)
            {
                string found = OutsideWalk(child, defined);
                if (found != null) return found;
            }
            return null;
        }
        if (!node.IsList) return null;
        foreach (fsData child in node.AsList)
        {
            string found = OutsideWalk(child, defined);
            if (found != null) return found;
        }
        return null;
    }

    private static Dictionary<string, fsData> Definitions(List<fsData> entries)
    {
        Dictionary<string, int> owner = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, fsData> defs = new Dictionary<string, fsData>(StringComparer.Ordinal);
        for (int i = 0; i < entries.Count; i++) Index(entries[i], i, owner, defs);
        return defs;
    }

    private static void Index(fsData node, int entry, Dictionary<string, int> owner, Dictionary<string, fsData> defs)
    {
        if (node == null) return;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> dictionary = node.AsDictionary;
            fsData id;
            if (dictionary.TryGetValue(SpliceIds.IdKey, out id) && id != null && id.IsString && !string.IsNullOrEmpty(id.AsString) && !owner.ContainsKey(id.AsString))
            {
                owner.Add(id.AsString, entry);
                defs.Add(id.AsString, node);
            }
            if (ReferenceId(dictionary) != null) return;
            foreach (KeyValuePair<string, fsData> pair in dictionary) Index(pair.Value, entry, owner, defs);
            return;
        }
        if (node.IsList)
        {
            List<fsData> list = node.AsList;
            for (int i = 0; i < list.Count; i++) Index(list[i], entry, owner, defs);
        }
    }

    private static void Defined(fsData node, HashSet<string> ids)
    {
        if (node == null) return;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> dictionary = node.AsDictionary;
            fsData id;
            if (dictionary.TryGetValue(SpliceIds.IdKey, out id) && id != null && id.IsString) ids.Add(id.AsString);
            if (ReferenceId(dictionary) != null) return;
            foreach (fsData child in dictionary.Values) Defined(child, ids);
            return;
        }
        if (node.IsList)
        {
            List<fsData> list = node.AsList;
            for (int i = 0; i < list.Count; i++) Defined(list[i], ids);
        }
    }

    private static fsData FirstDangling(fsData node, Dictionary<string, int> owner, HashSet<int> affected)
    {
        if (node == null) return null;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> dictionary = node.AsDictionary;
            string reference = ReferenceId(dictionary);
            if (reference != null)
            {
                int target;
                return owner.TryGetValue(reference, out target) && affected.Contains(target) ? node : null;
            }
            foreach (KeyValuePair<string, fsData> pair in dictionary)
            {
                fsData found = FirstDangling(pair.Value, owner, affected);
                if (found != null) return found;
            }
            return null;
        }
        if (!node.IsList) return null;
        List<fsData> list = node.AsList;
        for (int i = 0; i < list.Count; i++)
        {
            fsData found = FirstDangling(list[i], owner, affected);
            if (found != null) return found;
        }
        return null;
    }

    private static void Reown(fsData node, int entry, Dictionary<string, int> owner)
    {
        if (node == null) return;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> dictionary = node.AsDictionary;
            fsData id;
            if (dictionary.TryGetValue(SpliceIds.IdKey, out id) && id != null && id.IsString && !string.IsNullOrEmpty(id.AsString)) owner[id.AsString] = entry;
            if (ReferenceId(dictionary) != null) return;
            foreach (KeyValuePair<string, fsData> pair in dictionary) Reown(pair.Value, entry, owner);
            return;
        }
        if (!node.IsList) return;
        List<fsData> list = node.AsList;
        for (int i = 0; i < list.Count; i++) Reown(list[i], entry, owner);
    }

    private static fsData Copy(fsData node)
    {
        if (node == null) return null;
        if (node.IsDictionary)
        {
            Dictionary<string, fsData> copy = new Dictionary<string, fsData>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, fsData> pair in node.AsDictionary) copy[pair.Key] = Copy(pair.Value);
            return new fsData(copy);
        }
        if (node.IsList)
        {
            List<fsData> list = node.AsList;
            List<fsData> copy = new List<fsData>(list.Count);
            for (int i = 0; i < list.Count; i++) copy.Add(Copy(list[i]));
            return new fsData(copy);
        }
        return node;
    }

    private static string ReferenceId(Dictionary<string, fsData> dictionary)
    {
        if (dictionary.Count != 1) return null;
        fsData value;
        if (!dictionary.TryGetValue(SpliceIds.RefKey, out value) || value == null || !value.IsString) return null;
        return value.AsString;
    }

    private static string EntryGuid(fsData entry)
    {
        if (entry == null || !entry.IsDictionary) return null;
        fsData guid;
        if (!entry.AsDictionary.TryGetValue(GuidKey, out guid) || guid == null || !guid.IsString) return null;
        return guid.AsString;
    }

    private static fsData EntryData(fsData entry)
    {
        if (entry == null || !entry.IsDictionary) return null;
        fsData data;
        return entry.AsDictionary.TryGetValue(DataKey, out data) ? data : null;
    }

    private static bool Parse(byte[] file, out fsData root, out List<fsData> entries, out string error)
    {
        root = null;
        entries = null;
        error = null;
        if (file == null || file.Length == 0)
        {
            error = Source + " is empty";
            return false;
        }
        try
        {
            root = fsJsonParser.Parse(Decode(file));
        }
        catch (Exception e)
        {
            error = Source + " does not parse: " + e.Message;
            return false;
        }
        fsData data;
        if (root == null || !root.IsDictionary || !root.AsDictionary.TryGetValue(DataKey, out data) || data == null || !data.IsList)
        {
            error = Source + " has no Data list";
            return false;
        }
        entries = data.AsList;
        return true;
    }

    private static bool HasBom(byte[] bytes)
    {
        return bytes != null && bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
    }

    private static string Decode(byte[] bytes)
    {
        int at = HasBom(bytes) ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, at, bytes.Length - at);
    }

    private static byte[] Encode(string text, bool bom)
    {
        byte[] body = Encoding.UTF8.GetBytes(text);
        if (!bom) return body;
        byte[] all = new byte[body.Length + 3];
        all[0] = 0xEF;
        all[1] = 0xBB;
        all[2] = 0xBF;
        Buffer.BlockCopy(body, 0, all, 3, body.Length);
        return all;
    }

    private static string Clip(string text)
    {
        if (text == null) return "(none)";
        return text.Length > 40 ? text.Substring(0, 40) + "..." : text;
    }
}
