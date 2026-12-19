using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

internal sealed class RenovationMessage
{
    public string Kind;
    public string Id;
    public ulong Actor;
    public string Target;
    public string Contractor;
    public bool Final;
    public long Oc;
    public long RmTenths;
    public List<KeyValuePair<int, int>> Items;
    public string ProfileHash;
    public bool Accepted;
    // Why the host refused, in words, or empty.
    public string Reason = "";
}

internal static class RenovationCost
{
    public static bool MatchesStage(RenovationMessage request, RenovationMessage quote)
    {
        if (request == null || quote == null || request.Kind != "REQ" || quote.Kind != "QUOTE" || request.Id != quote.Id || request.Actor != quote.Actor || quote.Items == null) return false;
        return request.Final ? quote.Oc == 0 && quote.Items.Count == 0 : quote.RmTenths == 0;
    }

    public static bool TryMerge(List<KeyValuePair<int, int>> source, out List<KeyValuePair<int, int>> merged)
    {
        merged = null;
        if (source == null || source.Count > 128) return false;
        SortedDictionary<int, int> counts = new SortedDictionary<int, int>();
        foreach (KeyValuePair<int, int> entry in source)
        {
            if (entry.Key <= 1 || entry.Value <= 0 || entry.Value > 1000000000) return false;
            int old;
            counts.TryGetValue(entry.Key, out old);
            if (old > 1000000000 - entry.Value) return false;
            counts[entry.Key] = old + entry.Value;
        }
        if (counts.Count > 32) return false;
        merged = new List<KeyValuePair<int, int>>(counts);
        return true;
    }
}

internal static class RenovationWire
{
    public const string Channel = "renovation";
    private const int MaxMessage = 4096;
    private const int MaxText = 200;
    private const int MaxItems = 32;
    private const int MaxAmount = 1000000000;
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Request(string id, ulong actor, string target, string contractor, bool final)
    {
        return string.Format(Inv, "REN1|REQ|{0}|{1}|{2}|{3}|{4}", id, actor, Encode(target), Encode(contractor), final ? 1 : 0);
    }

    public static string Quote(string id, ulong actor, long oc, long rmTenths, List<KeyValuePair<int, int>> items)
    {
        StringBuilder list = new StringBuilder();
        if (items != null) foreach (KeyValuePair<int, int> item in items)
        {
            if (list.Length != 0) list.Append(',');
            list.Append(item.Key.ToString(Inv)).Append(':').Append(item.Value.ToString(Inv));
        }
        return string.Format(Inv, "REN1|QUOTE|{0}|{1}|{2}|{3}|{4}", id, actor, oc, rmTenths, list);
    }

    public static string Paid(string id, ulong actor, string profileHash)
    {
        return string.Format(Inv, "REN1|PAID|{0}|{1}|{2}", id, actor, profileHash);
    }

    public static string Result(string id, ulong actor, bool accepted)
    {
        return Result(id, actor, accepted, "");
    }

    public static string Result(string id, ulong actor, bool accepted, string reason)
    {
        string text = string.Format(Inv, "REN1|RESULT|{0}|{1}|{2}", id, actor, accepted ? 1 : 0);
        if (string.IsNullOrEmpty(reason)) return text;
        if (reason.Length > MaxText) reason = reason.Substring(0, MaxText);
        return text + "|" + Encode(reason);
    }

    public static string Verified(string id, ulong actor) { return string.Format(Inv, "REN1|VERIFIED|{0}|{1}", id, actor); }
    public static string Cancel(string id, ulong actor) { return string.Format(Inv, "REN1|CANCEL|{0}|{1}", id, actor); }

    public static bool TryParse(string text, out RenovationMessage message)
    {
        message = null;
        if (string.IsNullOrEmpty(text) || text.Length > MaxMessage) return false;
        string[] fields = text.Split('|');
        if (fields.Length < 4 || fields[0] != "REN1") return false;
        Guid id;
        ulong actor;
        if (!Guid.TryParseExact(fields[2], "N", out id) || id == Guid.Empty) return false;
        if (!ulong.TryParse(fields[3], NumberStyles.None, Inv, out actor) || actor == 0UL) return false;
        RenovationMessage found = new RenovationMessage { Kind = fields[1], Id = fields[2], Actor = actor };
        if (found.Kind == "REQ")
        {
            if (fields.Length != 7 || (fields[6] != "0" && fields[6] != "1")) return false;
            try { found.Target = Decode(fields[4]); found.Contractor = Decode(fields[5]); }
            catch (FormatException) { return false; }
            catch (DecoderFallbackException) { return false; }
            if (string.IsNullOrEmpty(found.Target) || found.Target.Length > MaxText || string.IsNullOrEmpty(found.Contractor) || found.Contractor.Length > MaxText) return false;
            found.Final = fields[6] == "1";
        }
        else if (found.Kind == "QUOTE")
        {
            if (fields.Length != 7 || !Amount(fields[4], out found.Oc) || !Amount(fields[5], out found.RmTenths)) return false;
            found.Items = new List<KeyValuePair<int, int>>();
            HashSet<int> seen = new HashSet<int>();
            if (fields[6].Length != 0)
            {
                string[] items = fields[6].Split(',');
                if (items.Length > MaxItems) return false;
                foreach (string item in items)
                {
                    string[] pair = item.Split(':');
                    int key, count;
                    if (pair.Length != 2 || !int.TryParse(pair[0], NumberStyles.None, Inv, out key) || key <= 1 ||
                        !int.TryParse(pair[1], NumberStyles.None, Inv, out count) || count <= 0 || count > MaxAmount || !seen.Add(key)) return false;
                    found.Items.Add(new KeyValuePair<int, int>(key, count));
                }
            }
        }
        else if (found.Kind == "PAID")
        {
            if (fields.Length != 5 || !Hash(fields[4])) return false;
            found.ProfileHash = fields[4];
        }
        else if (found.Kind == "VERIFIED" || found.Kind == "CANCEL")
        {
            if (fields.Length != 4) return false;
        }
        else if (found.Kind == "RESULT")
        {
            if ((fields.Length != 5 && fields.Length != 6) || (fields[4] != "0" && fields[4] != "1")) return false;
            found.Accepted = fields[4] == "1";
            if (fields.Length == 6)
            {
                try { found.Reason = Decode(fields[5]); }
                catch (FormatException) { return false; }
                catch (DecoderFallbackException) { return false; }
                if (found.Reason.Length > MaxText) return false;
            }
        }
        else return false;
        message = found;
        return true;
    }

    private static bool Amount(string text, out long amount)
    {
        return long.TryParse(text, NumberStyles.None, Inv, out amount) && amount >= 0 && amount <= MaxAmount;
    }

    private static bool Hash(string text)
    {
        if (text == null || text.Length != 64) return false;
        foreach (char c in text) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        return true;
    }

    private static string Encode(string text) { return Convert.ToBase64String(Utf8.GetBytes(text ?? "")); }
    private static string Decode(string text) { return Utf8.GetString(Convert.FromBase64String(text)); }
}
