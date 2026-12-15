using System;
using System.Collections.Generic;
using System.Globalization;

// Messages for the machines a guest uses through the area's authority (MachineSync). Pure.
//   MSEL|area|machine|option          item-input machine: the guest put an item in for this option
//   MFIRE|area|machine|what|names     the guest paid (money) or gave items (relays), the authority fires the effects;
//                                     for money, names is the payment id the authority answers with MPAID
//   MPAID|area|machine|id|ok          the authority's answer to a payment: 1 fired, 0 refused (the guest refunds)
//   MTRAP|area|trap                   empty a rat trap for the guest (trap = the trap item's world id)
//   MFUEL|area|tank|litres            the guest filled a minitrain tank by this much
//   MTANK|area|tank|litres            the authority's fuel level for a tank
//   MTAKE|area|giver|taken|names      the guest used an item giver (taken 1 or 0), names are the relays to fire
//   MGIVER|area|giver|amount|can      the authority's state of an item giver
internal static class MachineWire
{
    public const string Channel = "machine";
    public const string KindSelect = "MSEL";
    public const string KindFire = "MFIRE";
    public const string KindTrap = "MTRAP";
    public const string KindFuel = "MFUEL";
    public const string KindTank = "MTANK";
    public const string KindPaid = "MPAID";
    public const string KindTake = "MTAKE";
    public const string KindGiver = "MGIVER";
    public const int MaxGiver = 100000;
    public const int MaxPayId = 999999;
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

    public static string Pay(string area, string key, int id)
    {
        return KindFire + "|" + Clean(area) + "|" + Clean(key) + "|" + FireMoney + "|" + id.ToString(Inv);
    }

    public static string Paid(string area, string key, int id, bool ok)
    {
        return KindPaid + "|" + Clean(area) + "|" + Clean(key) + "|" + id.ToString(Inv) + "|" + (ok ? "1" : "0");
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

    public static string Take(string area, string key, bool taken, string[] names)
    {
        return KindTake + "|" + Clean(area) + "|" + Clean(key) + "|" + (taken ? "1" : "0") + "|" + (names == null ? "" : Clean(string.Join(",", names)));
    }

    public static string Giver(string area, string key, int amount, bool can)
    {
        return KindGiver + "|" + Clean(area) + "|" + Clean(key) + "|" + amount.ToString(Inv) + "|" + (can ? "1" : "0");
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
            if (f[3] == FireMoney)
            {
                int id = 0;
                if (f[4].Length > 0 && !PayId(f[4], out id)) return false;
                msg = new MachineMsg(f[0], f[1], f[2], id, f[3], new string[0], 0f);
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
        if (f[0] == KindTake && f.Length == 5)
        {
            if (f[3] != "0" && f[3] != "1") return false;
            string[] relays = f[4].Length == 0 ? new string[0] : f[4].Split(',');
            if (relays.Length > MaxNames || (relays.Length == 0 && f[3] == "0")) return false;
            for (int i = 0; i < relays.Length; i++)
            {
                if (!IsName(relays[i])) return false;
            }
            msg = new MachineMsg(f[0], f[1], f[2], f[3] == "1" ? 1 : 0, null, relays, 0f);
            return true;
        }
        if (f[0] == KindGiver && f.Length == 5)
        {
            int amount;
            if (!int.TryParse(f[3], NumberStyles.AllowLeadingSign, Inv, out amount) || amount < -1 || amount > MaxGiver || (f[4] != "0" && f[4] != "1")) return false;
            msg = new MachineMsg(f[0], f[1], f[2], amount, f[4], null, 0f);
            return true;
        }
        if (f[0] == KindPaid && f.Length == 5)
        {
            int id;
            if (!PayId(f[3], out id) || (f[4] != "0" && f[4] != "1")) return false;
            msg = new MachineMsg(f[0], f[1], f[2], id, f[4], null, f[4] == "1" ? 1f : 0f);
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

    private static bool PayId(string s, out int id)
    {
        return int.TryParse(s, NumberStyles.None, Inv, out id) && id >= 1 && id <= MaxPayId;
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

// A guest's payments at machines run by the area's authority, until the authority answers. A refused or unanswered
// payment is handed back for a refund (the money was taken on the guest before asking).
internal sealed class PendingPays
{
    internal sealed class Pay
    {
        public int Id;
        public int Price;
        public bool Rm;
        public string Key;
        public ulong Authority;
        public float At;
    }

    private readonly Dictionary<int, Pay> pays = new Dictionary<int, Pay>();
    private readonly List<int> scratch = new List<int>();
    private int lastId;

    public int Count
    {
        get { return pays.Count; }
    }

    public Pay Add(int price, bool rm, string key, ulong authority, float now)
    {
        lastId = lastId >= MachineWire.MaxPayId ? 1 : lastId + 1;
        Pay pay = new Pay { Id = lastId, Price = price, Rm = rm, Key = key, Authority = authority, At = now };
        pays[pay.Id] = pay;
        return pay;
    }

    // The answer for a payment; null when it is unknown, already settled, or came from another peer.
    public Pay Settle(int id, ulong from)
    {
        Pay pay;
        if (!pays.TryGetValue(id, out pay) || pay.Authority != from) return null;
        pays.Remove(id);
        return pay;
    }

    public List<Pay> Expired(float now, float timeout)
    {
        List<Pay> late = new List<Pay>();
        scratch.Clear();
        foreach (KeyValuePair<int, Pay> pair in pays)
        {
            if (now - pair.Value.At >= timeout) scratch.Add(pair.Key);
        }
        for (int i = 0; i < scratch.Count; i++)
        {
            late.Add(pays[scratch[i]]);
            pays.Remove(scratch[i]);
        }
        return late;
    }

    public List<Pay> TakeAll()
    {
        List<Pay> all = new List<Pay>(pays.Values);
        pays.Clear();
        return all;
    }
}
