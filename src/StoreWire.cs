using System.Collections.Generic;
using System.Globalization;
using System.Text;

// One saveable part of a piece that holds things, in the game's own save format.
internal sealed class StorePart
{
    public string Type;
    public string Guid;
    public string Json;
}

// A piece that holds things, sent by the guest who holds an area so the host can keep it in the shared stash.
internal sealed class StorePackage
{
    public string Id;
    public int Skin;
    public int Alt;
    public List<StorePart> Parts = new List<StorePart>();
}

// Encodes a StorePackage for a NetBlob. Part data is length-prefixed, so it may hold any text. Pure.
internal static class StoreWire
{
    public const string BlobPrefix = "stash.store.";
    public const int MaxParts = 64;
    private const string Version = "PKG1";
    private const int MaxText = 200;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string BlobName(int reqId)
    {
        return BlobPrefix + reqId.ToString(Inv);
    }

    public static bool TryReqId(string name, out int reqId)
    {
        reqId = 0;
        if (name == null || !name.StartsWith(BlobPrefix, System.StringComparison.Ordinal)) return false;
        return int.TryParse(name.Substring(BlobPrefix.Length), NumberStyles.None, Inv, out reqId);
    }

    public static string Encode(StorePackage p)
    {
        StringBuilder b = new StringBuilder();
        b.Append(Version).Append('|').Append(Clean(p.Id)).Append('|').Append(p.Skin.ToString(Inv)).Append('|').Append(p.Alt.ToString(Inv));
        b.Append('|').Append(p.Parts.Count.ToString(Inv)).Append('\n');
        for (int i = 0; i < p.Parts.Count; i++)
        {
            StorePart part = p.Parts[i];
            string json = part.Json ?? "";
            b.Append(Clean(part.Type)).Append('|').Append(Clean(part.Guid)).Append('|').Append(json.Length.ToString(Inv)).Append('\n');
            b.Append(json);
        }
        return b.ToString();
    }

    public static bool TryDecode(string text, out StorePackage package)
    {
        package = null;
        if (string.IsNullOrEmpty(text)) return false;
        int at = 0;
        string[] head = Line(text, ref at);
        int skin, alt, count;
        if (head == null || head.Length != 5 || head[0] != Version || head[1].Length == 0) return false;
        if (!Int(head[2], out skin) || !Int(head[3], out alt) || !Int(head[4], out count) || count > MaxParts) return false;
        StorePackage p = new StorePackage();
        p.Id = head[1];
        p.Skin = skin;
        p.Alt = alt;
        for (int i = 0; i < count; i++)
        {
            string[] f = Line(text, ref at);
            int length;
            if (f == null || f.Length != 3 || f[0].Length == 0 || !Int(f[2], out length) || length > text.Length - at) return false;
            StorePart part = new StorePart();
            part.Type = f[0];
            part.Guid = f[1];
            part.Json = text.Substring(at, length);
            at += length;
            p.Parts.Add(part);
        }
        if (at != text.Length) return false;
        package = p;
        return true;
    }

    private static string[] Line(string text, ref int at)
    {
        int end = text.IndexOf('\n', at);
        if (end < 0) return null;
        string line = text.Substring(at, end - at);
        at = end + 1;
        return line.Split('|');
    }

    private static bool Int(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.None, Inv, out value);
    }

    private static string Clean(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string plain = text.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ');
        return plain.Length > MaxText ? plain.Substring(0, MaxText) : plain;
    }
}
