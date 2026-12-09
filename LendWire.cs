using System.Globalization;
using System.Text;

// The host lends a piece with contents from the shared stash to the player running an area, so that player's game
// can place it where a guest chose while the host is elsewhere. Pure: no Unity types, so the tests compile it.
internal sealed class LendOrder
{
    public int LendId;
    public string Key = "";
    public string Manager = "";
    public float[] Pos;
    public float[] Rot;
    public float[] Child;
    public StorePackage Package;
}

internal static class LendWire
{
    public const string BlobPrefix = "stash.lend.";
    public const string AnswerKind = "SLENT";
    private const string Version = "LEND1";
    private const int MaxText = 160;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string BlobName(int lendId)
    {
        return BlobPrefix + lendId.ToString(Inv);
    }

    public static bool TryLendId(string name, out int lendId)
    {
        lendId = 0;
        if (name == null || !name.StartsWith(BlobPrefix, System.StringComparison.Ordinal)) return false;
        return int.TryParse(name.Substring(BlobPrefix.Length), NumberStyles.None, Inv, out lendId);
    }

    public static string Encode(LendOrder o)
    {
        StringBuilder b = new StringBuilder();
        b.Append(Version).Append('|').Append(o.LendId.ToString(Inv)).Append('|').Append(Clean(o.Key)).Append('|').Append(Clean(o.Manager));
        Floats(b, o.Pos);
        Floats(b, o.Rot);
        Floats(b, o.Child);
        b.Append('\n').Append(StoreWire.Encode(o.Package));
        return b.ToString();
    }

    public static bool TryDecode(string text, out LendOrder order)
    {
        order = null;
        if (string.IsNullOrEmpty(text)) return false;
        int end = text.IndexOf('\n');
        if (end < 0) return false;
        string[] f = text.Substring(0, end).Split('|');
        int id;
        if (f.Length != 15 || f[0] != Version || !int.TryParse(f[1], NumberStyles.None, Inv, out id) || f[2].Length == 0 || f[3].Length == 0) return false;
        LendOrder o = new LendOrder();
        o.LendId = id;
        o.Key = f[2];
        o.Manager = f[3];
        o.Pos = new float[3];
        o.Rot = new float[4];
        o.Child = new float[4];
        if (!Read(f, 4, o.Pos) || !Read(f, 7, o.Rot) || !Read(f, 11, o.Child)) return false;
        StorePackage package;
        if (!StoreWire.TryDecode(text.Substring(end + 1), out package)) return false;
        o.Package = package;
        order = o;
        return true;
    }

    public static string Answer(int lendId, bool ok, string reason)
    {
        return AnswerKind + "|" + lendId.ToString(Inv) + "|" + (ok ? "1" : "0") + "|" + Clean(reason);
    }

    public static bool TryAnswer(string text, out int lendId, out bool ok, out string reason)
    {
        lendId = 0;
        ok = false;
        reason = "";
        if (text == null) return false;
        string[] f = text.Split('|');
        if (f.Length != 4 || f[0] != AnswerKind || !int.TryParse(f[1], NumberStyles.None, Inv, out lendId) || (f[2] != "0" && f[2] != "1")) return false;
        ok = f[2] == "1";
        reason = f[3];
        return true;
    }

    private static void Floats(StringBuilder b, float[] values)
    {
        for (int i = 0; i < values.Length; i++) b.Append('|').Append(values[i].ToString("R", Inv));
    }

    private static bool Read(string[] f, int at, float[] into)
    {
        for (int i = 0; i < into.Length; i++)
        {
            float v;
            if (!float.TryParse(f[at + i], NumberStyles.Float, Inv, out v) || float.IsNaN(v) || float.IsInfinity(v)) return false;
            into[i] = v;
        }
        return true;
    }

    private static string Clean(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string plain = text.Replace('|', '_').Replace('\r', ' ').Replace('\n', ' ');
        return plain.Length > MaxText ? plain.Substring(0, MaxText) : plain;
    }
}
