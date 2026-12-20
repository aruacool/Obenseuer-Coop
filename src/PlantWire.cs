using System;
using System.Globalization;

// Messages for picking plants by hand in co-op. A guest asks the area's authority to pick a fruit (or the whole
// plant); the authority answers with "no" and a reason, or sends the plant's new state (a blob) or "gone". Pure.
//   PICK|area|plant|index|skill|effect   index: the fruit in grow.visibleGrownItems, -1 for the whole plant
//   PNO|area|plant|reason
//   PGONE|area|plant
internal static class PlantWire
{
    public const string Channel = "plant";
    public const string ModId = "coop.plant";
    public const string KindPick = "PICK";
    public const string KindNo = "PNO";
    public const string KindGone = "PGONE";
    public const string ReasonBusy = "busy";
    public const string ReasonNotReady = "notready";
    public const string ReasonGone = "gone";
    public const int WholePlant = -1;
    public const int MaxIndex = 63;
    public const int MaxSkill = 64;
    public const int MaxArea = 80;
    public const int MaxKey = 200;
    private const string BlobPrefix = "plant|";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Pick(string area, string key, int index, int skill, float effect)
    {
        return KindPick + "|" + Clean(area) + "|" + Clean(key) + "|" + index.ToString(Inv) + "|" + skill.ToString(Inv) + "|" + effect.ToString("R", Inv);
    }

    public static string No(string area, string key, string reason)
    {
        return KindNo + "|" + Clean(area) + "|" + Clean(key) + "|" + Clean(reason);
    }

    public static string Gone(string area, string key)
    {
        return KindGone + "|" + Clean(area) + "|" + Clean(key);
    }

    public static string BlobName(string area, string key)
    {
        return BlobPrefix + Clean(area) + "|" + Clean(key);
    }

    public static bool TryBlobName(string name, out string area, out string key)
    {
        area = null;
        key = null;
        if (name == null || !name.StartsWith(BlobPrefix, StringComparison.Ordinal)) return false;
        string[] f = name.Substring(BlobPrefix.Length).Split('|');
        if (f.Length != 2 || !IsArea(f[0]) || !IsKey(f[1])) return false;
        area = f[0];
        key = f[1];
        return true;
    }

    public static string ReasonText(string reason)
    {
        if (reason == ReasonBusy) return "Someone is using that grow bed";
        if (reason == ReasonNotReady) return "Not ready to pick yet";
        if (reason == ReasonGone) return "That plant is gone";
        return "";
    }

    public static bool TryParse(string text, out PlantMsg msg)
    {
        msg = null;
        if (text == null || text.Length > 400) return false;
        string[] f = text.Split('|');
        if (f.Length < 3 || !IsArea(f[1]) || !IsKey(f[2])) return false;
        if (f[0] == KindPick && f.Length == 6)
        {
            int index, skill;
            float effect;
            if (!int.TryParse(f[3], NumberStyles.Integer, Inv, out index) || index < WholePlant || index > MaxIndex) return false;
            if (!int.TryParse(f[4], NumberStyles.Integer, Inv, out skill) || skill < 0 || skill > MaxSkill) return false;
            if (!float.TryParse(f[5], NumberStyles.Float, Inv, out effect) || float.IsNaN(effect) || float.IsInfinity(effect) || effect < 0f || effect > 1000f) return false;
            msg = new PlantMsg(f[0], f[1], f[2], index, skill, effect, null);
            return true;
        }
        if (f[0] == KindNo && f.Length == 4)
        {
            if (f[3] != ReasonBusy && f[3] != ReasonNotReady && f[3] != ReasonGone) return false;
            msg = new PlantMsg(f[0], f[1], f[2], 0, 0, 0f, f[3]);
            return true;
        }
        if (f[0] == KindGone && f.Length == 3)
        {
            msg = new PlantMsg(f[0], f[1], f[2], 0, 0, 0f, null);
            return true;
        }
        return false;
    }

    private static bool IsArea(string s)
    {
        return !string.IsNullOrEmpty(s) && s.Length <= MaxArea;
    }

    private static bool IsKey(string s)
    {
        return !string.IsNullOrEmpty(s) && s.Length <= MaxKey;
    }

    private static string Clean(string s)
    {
        return (s ?? "").Replace('|', '_').Replace('\n', ' ').Replace('\r', ' ');
    }
}

internal sealed class PlantMsg
{
    public readonly string Kind;
    public readonly string Area;
    public readonly string Key;
    public readonly int Index;
    public readonly int Skill;
    public readonly float Effect;
    public readonly string Reason;

    public PlantMsg(string kind, string area, string key, int index, int skill, float effect, string reason)
    {
        Kind = kind;
        Area = area;
        Key = key;
        Index = index;
        Skill = skill;
        Effect = effect;
        Reason = reason;
    }
}
