using System;
using System.Globalization;

// Messages for the machines a guest uses through the area's authority (MachineSync). Pure.
//   MSEL|area|machine|option          item-input machine: the guest put an item in for this option
//   MFIRE|area|machine|what|names     the guest paid (money) or gave items (relays), the authority fires the effects
//   MTRAP|area|trap                   empty a rat trap for the guest (trap = the trap item's world id)
//   MFUEL|area|tank|litres            the guest filled a minitrain tank by this much
//   MTANK|area|tank|litres            the authority's fuel level for a tank
internal static class MachineWire
{
    public const string Channel = "machine";
    public const string KindSelect = "MSEL";
    public const string KindFire = "MFIRE";
    public const string KindTrap = "MTRAP";
    public const string KindFuel = "MFUEL";
    public const string KindTank = "MTANK";
    public const string FireMoney = "money";
    public const string FireRelays = "relays";
    public const int MaxOption = 63;
    public const int MaxNames = 8;
    public const int MaxName = 40;
    public const int MaxArea = 80;
    public const int MaxKey = 200;
    public const float MaxFuel = 1000f;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Select(string area, string key, int option)
    {
        return KindSelect + "|" + Clean(area) + "|" + Clean(key) + "|" + option.ToString(Inv);
    }

    public static string Fire(string area, string key, string what, string[] names)
    {
        return KindFire + "|" + Clean(area) + "|" + Clean(key) + "|" + Clean(what) + "|" + (names == null ? "" : Clean(string.Join(",", names)));
    }

    public static string Trap(string area, string key)
    {
        return KindTrap + "|" + Clean(area) + "|" + Clean(key);
    }

    public static string Fuel(string area, string tank, float litres)
    {
        return KindFuel + "|" + Clean(area) + "|" + Clean(tank) + "|" + litres.ToString("R", Inv);
    }

    public static string Tank(string area, string tank, float litres)
    {
        return KindTank + "|" + Clean(area) + "|" + Clean(tank) + "|" + litres.ToString("R", Inv);
    }

    public static bool TryParse(string text, out MachineMsg msg)
    {
        msg = null;
        if (text == null || text.Length > 600) return false;
        string[] f = text.Split('|');
        if (f.Length < 3 || !Fits(f[1], MaxArea) || !Fits(f[2], MaxKey)) return false;
        if (f[0] == KindSelect && f.Length == 4)
        {
            int option;
            if (!int.TryParse(f[3], NumberStyles.Integer, Inv, out option) || option < 0 || option > MaxOption) return false;
            msg = new MachineMsg(f[0], f[1], f[2], option, null, null, 0f);
            return true;
        }
        if (f[0] == KindFire && f.Length == 5)
        {
            if (f[3] == FireMoney && f[4].Length == 0)
            {
                msg = new MachineMsg(f[0], f[1], f[2], 0, f[3], new string[0], 0f);
                return true;
            }
            if (f[3] != FireRelays) return false;
            string[] names = f[4].Split(',');
            if (names.Length == 0 || names.Length > MaxNames) return false;
            for (int i = 0; i < names.Length; i++)
            {
                if (!IsName(names[i])) return false;
            }
            msg = new MachineMsg(f[0], f[1], f[2], 0, f[3], names, 0f);
            return true;
        }
        if (f[0] == KindTrap && f.Length == 3)
        {
            msg = new MachineMsg(f[0], f[1], f[2], 0, null, null, 0f);
            return true;
        }
        if ((f[0] == KindFuel || f[0] == KindTank) && f.Length == 4)
        {
            float litres;
            if (!float.TryParse(f[3], NumberStyles.Float, Inv, out litres) || float.IsNaN(litres) || float.IsInfinity(litres) || litres < 0f || litres > MaxFuel) return false;
            msg = new MachineMsg(f[0], f[1], f[2], 0, null, null, litres);
            return true;
        }
        return false;
    }

    private static bool IsName(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Length > MaxName) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (!(char.IsLetterOrDigit(c) || c == '_')) return false;
        }
        return true;
    }

    private static bool Fits(string s, int max)
    {
        return !string.IsNullOrEmpty(s) && s.Length <= max;
    }

    private static string Clean(string s)
    {
        return (s ?? "").Replace('|', '_').Replace('\n', ' ').Replace('\r', ' ');
    }
}

internal sealed class MachineMsg
{
    public readonly string Kind;
    public readonly string Area;
    public readonly string Key;
    public readonly int Index;
    public readonly string What;
    public readonly string[] Names;
    public readonly float Amount;

    public MachineMsg(string kind, string area, string key, int index, string what, string[] names, float amount)
    {
        Kind = kind;
        Area = area;
        Key = key;
        Index = index;
        What = what;
        Names = names;
        Amount = amount;
    }
}
