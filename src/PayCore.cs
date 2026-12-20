using System;
using System.Collections.Generic;
using System.Globalization;

// Pure /pay logic (no Unity): command parsing, wire format and the payer's retry ledger.
// Compiled into the mod and into tests/PayCore.Tests. Keep it C# 5.

internal static class PayCommand
{
    public const string Usage = "Usage: /pay name amount, or /pay name amount rm.";
    public const double MaxOc = 1000000;
    public const double MaxRm = 100000;

    // "<name> <amount> [rm]"; the name may contain spaces. OC is whole numbers. RM goes in steps of 0.1,
    // because the game keeps RM as whole tenths (Money.rMoneyAmount); anything finer would be rounded
    // separately on each side and create or destroy money.
    public static bool TryParse(string rest, out string name, out double amount, out bool real, out string error)
    {
        name = null;
        amount = 0;
        real = false;
        error = Usage;
        if (rest == null) return false;
        string[] parts = rest.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        int last = parts.Length - 1;
        if (last >= 0 && string.Equals(parts[last], "rm", StringComparison.OrdinalIgnoreCase))
        {
            real = true;
            last--;
        }
        if (last < 1) return false;
        double value;
        if (!double.TryParse(parts[last], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
        {
            error = "The amount must be a number. " + Usage;
            return false;
        }
        if (real && Math.Abs(value * 10 - Math.Round(value * 10)) > 1e-9)
        {
            error = "RM goes in steps of 0.1.";
            return false;
        }
        if (real) value = Math.Round(value, 1);
        double max = real ? MaxRm : MaxOc;
        double min = real ? 0.1 : 1;
        if (value < min || value > max)
        {
            error = "The amount must be between " + min.ToString(CultureInfo.InvariantCulture) + " and " + max.ToString(CultureInfo.InvariantCulture) + (real ? " RM." : " OC.");
            return false;
        }
        if (!real && value != Math.Floor(value))
        {
            error = "OC is whole numbers only. Use rm for decimals.";
            return false;
        }
        name = string.Join(" ", parts, 0, last);
        amount = value;
        error = null;
        return true;
    }

    public static string Format(double amount, bool real)
    {
        return (real ? amount.ToString("0.#", CultureInfo.InvariantCulture) + " RM" : amount.ToString("0", CultureInfo.InvariantCulture) + " OC");
    }
}

internal sealed class PayMsg
{
    public string Kind;
    public string Id;
    public ulong From;
    public ulong To;
    public double Amount;
    public bool Real;
}

internal static class PayWire
{
    // PAY|id|from|to|amount|R or O   and   OK|id|from|to
    public static string Pay(string id, ulong from, ulong to, double amount, bool real)
    {
        return "PAY|" + id + "|" + from.ToString(CultureInfo.InvariantCulture) + "|" + to.ToString(CultureInfo.InvariantCulture) + "|" + amount.ToString("R", CultureInfo.InvariantCulture) + "|" + (real ? "R" : "O");
    }

    public static string Ok(string id, ulong from, ulong to)
    {
        return "OK|" + id + "|" + from.ToString(CultureInfo.InvariantCulture) + "|" + to.ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string text, out PayMsg m)
    {
        m = null;
        if (string.IsNullOrEmpty(text) || text.Length > 200) return false;
        string[] f = text.Split('|');
        PayMsg msg = new PayMsg();
        msg.Kind = f[0];
        if (msg.Kind == "PAY" && f.Length != 6) return false;
        if (msg.Kind == "OK" && f.Length != 4) return false;
        if (msg.Kind != "PAY" && msg.Kind != "OK") return false;
        msg.Id = f[1];
        if (msg.Id.Length == 0) return false;
        if (!ulong.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out msg.From)) return false;
        if (!ulong.TryParse(f[3], NumberStyles.None, CultureInfo.InvariantCulture, out msg.To)) return false;
        if (msg.Kind == "PAY")
        {
            if (!double.TryParse(f[4], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out msg.Amount)) return false;
            if (f[5] != "R" && f[5] != "O") return false;
            msg.Real = f[5] == "R";
            if (msg.Amount <= 0 || msg.Amount > (msg.Real ? PayCommand.MaxRm : PayCommand.MaxOc)) return false;
        }
        m = msg;
        return true;
    }
}

internal sealed class PayPending
{
    public string Id;
    public ulong To;
    public double Amount;
    public bool Real;
    public int Attempts;
    public float NextAt;
    // Where the money was taken from (host + world); a refund is only applied in the same place.
    public string Context;
}

internal sealed class PayLedger
{
    public const int MaxAttempts = 3;
    public const float RetrySeconds = 10f;
    private const int MaxSeen = 256;
    private readonly Dictionary<string, PayPending> pending = new Dictionary<string, PayPending>();
    private readonly HashSet<string> seen = new HashSet<string>();
    private readonly Queue<string> seenOrder = new Queue<string>();
    private int seq;

    public string Begin(ulong me, ulong to, double amount, bool real, float now, string context)
    {
        PayPending p = new PayPending();
        p.Context = context;
        p.Id = me.ToString(CultureInfo.InvariantCulture) + ":" + (++seq).ToString(CultureInfo.InvariantCulture) + ":" + Environment.TickCount.ToString(CultureInfo.InvariantCulture);
        p.To = to;
        p.Amount = amount;
        p.Real = real;
        p.Attempts = 1;
        p.NextAt = now + RetrySeconds;
        pending[p.Id] = p;
        return p.Id;
    }

    public bool Ack(string id, out PayPending p)
    {
        if (id != null && pending.TryGetValue(id, out p))
        {
            pending.Remove(id);
            return true;
        }
        p = null;
        return false;
    }

    public List<PayPending> Resend(float now)
    {
        List<PayPending> due = new List<PayPending>();
        foreach (PayPending p in pending.Values)
        {
            if (now < p.NextAt || p.Attempts >= MaxAttempts) continue;
            p.Attempts++;
            p.NextAt += RetrySeconds;
            due.Add(p);
        }
        return due;
    }

    public List<PayPending> Expired(float now)
    {
        List<PayPending> gone = new List<PayPending>();
        foreach (PayPending p in pending.Values)
        {
            if (now >= p.NextAt && p.Attempts >= MaxAttempts) gone.Add(p);
        }
        for (int i = 0; i < gone.Count; i++) pending.Remove(gone[i].Id);
        return gone;
    }

    public List<PayPending> DropFor(ulong peer)
    {
        List<PayPending> gone = new List<PayPending>();
        foreach (PayPending p in pending.Values)
        {
            if (p.To == peer) gone.Add(p);
        }
        for (int i = 0; i < gone.Count; i++) pending.Remove(gone[i].Id);
        return gone;
    }

    public List<ulong> PendingPeers()
    {
        List<ulong> peers = new List<ulong>();
        foreach (PayPending p in pending.Values)
        {
            if (!peers.Contains(p.To)) peers.Add(p.To);
        }
        return peers;
    }

    // True once per incoming payment id, so a resent PAY is applied only once.
    public bool FirstTime(string id)
    {
        if (id == null || seen.Contains(id)) return false;
        seen.Add(id);
        seenOrder.Enqueue(id);
        while (seenOrder.Count > MaxSeen) seen.Remove(seenOrder.Dequeue());
        return true;
    }
}
