using System;
using System.Collections.Generic;
using System.Globalization;

// What a death costs in co-op: a share of the wallet and a few random inventory stacks. The host's settings apply to
// the whole lobby. No Unity types: the game glue is DeathPenalty.
internal static class DeathPenaltyRule
{
    public const double MaxPercent = 100;
    public const int MaxItems = 20;
    private const string Mark = "DP";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // The money lost: OC rounded down to whole marks, RM down to tenths (the game keeps RM in tenths).
    public static double MoneyLoss(double have, double percent, bool rm)
    {
        if (have <= 0 || percent <= 0) return 0;
        double share = Math.Min(percent, MaxPercent) / 100.0 * have;
        double loss = rm ? Math.Floor(share * 10 + 1e-9) / 10 : Math.Floor(share + 1e-9);
        return Math.Max(0, Math.Min(loss, have));
    }

    // Which stacks are lost: up to count distinct indexes of the candidates.
    public static List<int> Pick(int candidates, int count, Random random)
    {
        List<int> pool = new List<int>(Math.Max(0, candidates));
        for (int i = 0; i < candidates; i++) pool.Add(i);
        List<int> picked = new List<int>();
        int want = Math.Min(Math.Max(0, count), pool.Count);
        for (int i = 0; i < want; i++)
        {
            int at = random.Next(pool.Count);
            picked.Add(pool[at]);
            pool.RemoveAt(at);
        }
        return picked;
    }

    public static string Format(double percent, int items)
    {
        return Mark + "|" + Clamp(percent).ToString("0.###", Inv) + "|" + Clamp(items).ToString(Inv);
    }

    public static bool TryParse(string text, out double percent, out int items)
    {
        percent = 0;
        items = 0;
        if (string.IsNullOrEmpty(text)) return false;
        string[] f = text.Split('|');
        if (f.Length != 3 || f[0] != Mark) return false;
        double p;
        int n;
        if (!double.TryParse(f[1], NumberStyles.Float, Inv, out p) || double.IsNaN(p) || double.IsInfinity(p)) return false;
        if (!int.TryParse(f[2], NumberStyles.Integer, Inv, out n)) return false;
        percent = Clamp(p);
        items = Clamp(n);
        return true;
    }

    public static double Clamp(double percent)
    {
        return percent < 0 ? 0 : percent > MaxPercent ? MaxPercent : percent;
    }

    public static int Clamp(int items)
    {
        return items < 0 ? 0 : items > MaxItems ? MaxItems : items;
    }
}
