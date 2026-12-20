using System;
using System.Globalization;
using System.Text;

// The trader's own state at a trade counter (Trade), carried next to its Storage state so that stock and cash
// travel together. Pure: no Unity types, so the tests compile it as it is.
internal sealed class TradeSnapshot
{
    public const string Mark = "COOPTRADE1\n";
    private const string Version = "v1";
    private const string ProgressSuffix = "-p";
    private const float MaxMoney = 1000000000f;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public float Money;
    public int Balance;
    public bool HasFurniture;
    public int FurnitureOc;
    public int FurnitureRm;

    public string Encode()
    {
        return Version + "|" + Money.ToString("R", Inv) + "|" + Balance.ToString(Inv) + "|" + (HasFurniture ? "1" : "0")
            + "|" + FurnitureOc.ToString(Inv) + "|" + FurnitureRm.ToString(Inv);
    }

    public static TradeSnapshot Decode(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        string[] f = text.Split('|');
        if (f.Length != 6 || f[0] != Version) return null;
        float money;
        int balance, oc, rm;
        if (!float.TryParse(f[1], NumberStyles.Float, Inv, out money)) return null;
        if (float.IsNaN(money) || float.IsInfinity(money) || money < 0f || money > MaxMoney) return null;
        if (!int.TryParse(f[2], NumberStyles.Integer, Inv, out balance)) return null;
        if (f[3] != "0" && f[3] != "1") return null;
        if (!int.TryParse(f[4], NumberStyles.Integer, Inv, out oc) || oc < 0) return null;
        if (!int.TryParse(f[5], NumberStyles.Integer, Inv, out rm) || rm < 0) return null;
        TradeSnapshot s = new TradeSnapshot();
        s.Money = money;
        s.Balance = balance;
        s.HasFurniture = f[3] == "1";
        s.FurnitureOc = oc;
        s.FurnitureRm = rm;
        return s;
    }

    // Added to a container's content hash, so the 20 s digest also notices trader cash that changed.
    public string HashPart()
    {
        long cents = (long)Math.Round((double)Money * 100.0, MidpointRounding.AwayFromZero);
        string part = "|T:" + cents.ToString(Inv) + ":" + Balance.ToString(Inv);
        return HasFurniture ? part + ":" + FurnitureOc.ToString(Inv) + ":" + FurnitureRm.ToString(Inv) : part;
    }

    public static bool IsWrapped(string text)
    {
        return text != null && text.StartsWith(Mark, StringComparison.Ordinal);
    }

    public static string Wrap(string storageJson, string snapshot)
    {
        if (storageJson == null || snapshot == null) return storageJson;
        return Mark + B64(storageJson) + "\n" + B64(snapshot);
    }

    // The storage part of a state; a plain (unwrapped) state comes back as it is with no snapshot, a broken wrap as null.
    public static string Unwrap(string text, out string snapshot)
    {
        snapshot = null;
        if (!IsWrapped(text)) return text;
        string[] lines = text.Substring(Mark.Length).Split('\n');
        if (lines.Length != 2) return null;
        string json = Unb64(lines[0]);
        string snap = Unb64(lines[1]);
        if (json == null || snap == null) return null;
        snapshot = snap;
        return json;
    }

    // A guest sends what it has traded so far under this name while the counter is still open, so the host can keep
    // it if the guest drops out; the final state on close keeps the plain lock name.
    public static string ProgressName(string blobName)
    {
        return blobName + ProgressSuffix;
    }

    public static bool IsProgressName(string name)
    {
        return name != null && name.EndsWith(ProgressSuffix, StringComparison.Ordinal);
    }

    public static string FinalName(string progressName)
    {
        return IsProgressName(progressName) ? progressName.Substring(0, progressName.Length - ProgressSuffix.Length) : progressName;
    }

    private static string B64(string text)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
    }

    private static string Unb64(string text)
    {
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(text));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
