using System;
using System.Globalization;

// The shared mail by the tenement door. The host's game holds the pile. "C" tells everyone how much is in it, "T" takes
// it, "L" and "M" hand the taker a letter with an item or money, "X" names a letter whose contents went to the shared
// world, and "P" puts a guest's own letter into the pile. Pure: the tests compile it as it is.
internal sealed class MailMsg
{
    public char Kind;
    public int Count;
    public int ItemId;
    public int Amount;
    public float RM;
    public int OC;
    public string Name;
    public string Meta;
}

internal static class MailWire
{
    public const string Channel = "mail";
    private const int MaxCount = 10000;
    private const int MaxAmount = 100000;
    private const float MaxMoney = 10000000f;
    private const int MaxName = 120;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Count(int n)
    {
        return "C|" + (n < 0 ? 0 : n > MaxCount ? MaxCount : n).ToString(Inv);
    }

    public static string Take()
    {
        return "T";
    }

    public static string Letter(int itemId, int amount, string name, string meta)
    {
        return "L|" + Item(itemId, amount, name, meta);
    }

    public static string Post(int itemId, int amount, string name, string meta)
    {
        return "P|" + Item(itemId, amount, name, meta);
    }

    public static string Money(float rm, int oc, string name)
    {
        return "M|" + rm.ToString("R", Inv) + "|" + oc.ToString(Inv) + "|" + Clean(name);
    }

    public static string Done(string name)
    {
        return "X|" + Clean(name);
    }

    private static string Item(int itemId, int amount, string name, string meta)
    {
        return itemId.ToString(Inv) + "|" + amount.ToString(Inv) + "|" + Clean(name) + "|" + (meta ?? "");
    }

    internal static string Clean(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        name = name.Replace('|', '/').Replace('\r', ' ').Replace('\n', ' ');
        return name.Length > MaxName ? name.Substring(0, MaxName) : name;
    }

    public static bool TryParse(string text, out MailMsg msg)
    {
        msg = null;
        if (string.IsNullOrEmpty(text)) return false;
        string[] f = text.Split('|');
        MailMsg m = new MailMsg { Kind = f[0].Length == 1 ? f[0][0] : '?' };
        bool ok;
        switch (m.Kind)
        {
            case 'C': ok = f.Length == 2 && int.TryParse(f[1], NumberStyles.None, Inv, out m.Count) && m.Count <= MaxCount; break;
            case 'T': ok = f.Length == 1; break;
            case 'X':
                ok = f.Length == 2 && f[1].Length <= MaxName;
                if (ok) m.Name = f[1];
                break;
            case 'M':
                ok = f.Length == 4 && float.TryParse(f[1], NumberStyles.Float, Inv, out m.RM) && m.RM >= 0f && m.RM <= MaxMoney
                    && int.TryParse(f[2], NumberStyles.None, Inv, out m.OC) && m.OC <= MaxMoney && f[3].Length <= MaxName;
                if (ok) m.Name = f[3];
                break;
            case 'L':
            case 'P':
                ok = f.Length == 5 && int.TryParse(f[1], NumberStyles.None, Inv, out m.ItemId) && int.TryParse(f[2], NumberStyles.None, Inv, out m.Amount)
                    && m.Amount > 0 && m.Amount <= MaxAmount && f[3].Length <= MaxName;
                if (ok)
                {
                    m.Name = f[3];
                    m.Meta = f[4];
                }
                break;
            default: ok = false; break;
        }
        if (ok) msg = m;
        return ok;
    }
}
