using System;
using System.Globalization;

// Pure: what a player holds, for the other players' view of them.
//   HELD|<right>;<left>   each hand: -1 (empty) or itemId,bone,px,py,pz,qx,qy,qz,qw,sx,sy,sz
//   SND|<itemId>|<kind>|<clip>   kind: use (one shot), hold (held note), stop
//   SMK|<itemId>   the player just smoked this item
//   LGT|<hand>|<head>|<pitch>   a lit flashlight in hand / headlamp: "-" or range,angle,intensity; pitch in degrees
internal static class HeldWire
{
    internal const int MaxClip = 64;
    internal const int MaxBone = 48;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    internal sealed class Hand
    {
        public int ItemId = -1;
        public string Bone = "";
        public float[] Pos = new float[3];
        public float[] Rot = { 0f, 0f, 0f, 1f };
        public float[] Scale = { 1f, 1f, 1f };

        public bool Empty
        {
            get { return ItemId < 0; }
        }

        public bool Same(Hand o)
        {
            if (o == null || o.ItemId != ItemId || o.Bone != Bone) return false;
            for (int i = 0; i < 3; i++) if (Math.Abs(o.Pos[i] - Pos[i]) > 0.002f || Math.Abs(o.Scale[i] - Scale[i]) > 0.002f) return false;
            for (int i = 0; i < 4; i++) if (Math.Abs(o.Rot[i] - Rot[i]) > 0.002f) return false;
            return true;
        }
    }

    internal static string Held(Hand right, Hand left)
    {
        return "HELD|" + One(right) + ";" + One(left);
    }

    internal static string Sound(int itemId, string kind, string clip)
    {
        return "SND|" + itemId.ToString(Inv) + "|" + kind + "|" + Clean(clip, MaxClip);
    }

    internal static bool ParseHeld(string text, out Hand right, out Hand left)
    {
        right = null;
        left = null;
        if (text == null || !text.StartsWith("HELD|", StringComparison.Ordinal) || text.Length > 600) return false;
        string[] hands = text.Substring(5).Split(';');
        if (hands.Length != 2) return false;
        return ParseOne(hands[0], out right) && ParseOne(hands[1], out left);
    }

    internal sealed class Beam
    {
        public float Range;
        public float Angle;
        public float Intensity;

        public bool Near(Beam o)
        {
            return o != null && Math.Abs(o.Range - Range) < 0.3f && Math.Abs(o.Angle - Angle) < 2f && Math.Abs(o.Intensity - Intensity) < 0.15f;
        }
    }

    internal static string Lights(Beam hand, Beam head, int pitch)
    {
        return "LGT|" + BeamText(hand) + "|" + BeamText(head) + "|" + Math.Max(-89, Math.Min(89, pitch)).ToString(Inv);
    }

    internal static bool ParseLights(string text, out Beam hand, out Beam head, out int pitch)
    {
        hand = null;
        head = null;
        pitch = 0;
        if (text == null || !text.StartsWith("LGT|", StringComparison.Ordinal) || text.Length > 80) return false;
        string[] f = text.Split('|');
        if (f.Length != 4 || !int.TryParse(f[3], NumberStyles.Integer, Inv, out pitch) || pitch < -89 || pitch > 89) return false;
        return ParseBeam(f[1], out hand) && ParseBeam(f[2], out head);
    }

    private static string BeamText(Beam b)
    {
        if (b == null) return "-";
        return b.Range.ToString("0.0", Inv) + "," + b.Angle.ToString("0", Inv) + "," + b.Intensity.ToString("0.00", Inv);
    }

    private static bool ParseBeam(string s, out Beam b)
    {
        b = null;
        if (s == "-") return true;
        string[] p = s.Split(',');
        float r, a, i;
        if (p.Length != 3 || !float.TryParse(p[0], NumberStyles.Float, Inv, out r) || !float.TryParse(p[1], NumberStyles.Float, Inv, out a) || !float.TryParse(p[2], NumberStyles.Float, Inv, out i)) return false;
        if (!(r > 0f && r <= 60f) || !(a >= 1f && a <= 179f) || !(i >= 0f && i <= 20f)) return false;
        b = new Beam { Range = r, Angle = a, Intensity = i };
        return true;
    }

    internal static string Smoke(int itemId)
    {
        return "SMK|" + itemId.ToString(Inv);
    }

    internal static bool ParseSmoke(string text, out int itemId)
    {
        itemId = -1;
        if (text == null || !text.StartsWith("SMK|", StringComparison.Ordinal) || text.Length > 16) return false;
        return int.TryParse(text.Substring(4), NumberStyles.Integer, Inv, out itemId) && itemId >= 0;
    }

    internal static bool ParseSound(string text, out int itemId, out string kind, out string clip)
    {
        itemId = -1;
        kind = "";
        clip = "";
        if (text == null || !text.StartsWith("SND|", StringComparison.Ordinal)) return false;
        string[] f = text.Split('|');
        if (f.Length != 4 || !int.TryParse(f[1], NumberStyles.Integer, Inv, out itemId) || itemId < 0) return false;
        if (f[2] != "use" && f[2] != "hold" && f[2] != "stop") return false;
        if (f[3].Length > MaxClip) return false;
        kind = f[2];
        clip = f[3];
        return true;
    }

    internal static string Clean(string s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        char[] c = s.ToCharArray();
        for (int i = 0; i < c.Length; i++) if (c[i] == '|' || c[i] == ';' || c[i] == ',' || c[i] == '\n' || c[i] == '\r') c[i] = '_';
        string t = new string(c);
        return t.Length > max ? t.Substring(0, max) : t;
    }

    private static string One(Hand h)
    {
        if (h == null || h.Empty) return "-1";
        return h.ItemId.ToString(Inv) + "," + Clean(h.Bone, MaxBone) + "," + F(h.Pos[0]) + "," + F(h.Pos[1]) + "," + F(h.Pos[2]) + ","
            + F(h.Rot[0]) + "," + F(h.Rot[1]) + "," + F(h.Rot[2]) + "," + F(h.Rot[3]) + "," + F(h.Scale[0]) + "," + F(h.Scale[1]) + "," + F(h.Scale[2]);
    }

    private static bool ParseOne(string s, out Hand h)
    {
        h = new Hand();
        if (s == "-1") return true;
        string[] f = s.Split(',');
        if (f.Length != 12 || !int.TryParse(f[0], NumberStyles.Integer, Inv, out h.ItemId) || h.ItemId < 0 || f[1].Length > MaxBone) return false;
        h.Bone = f[1];
        for (int i = 0; i < 3; i++) if (!P(f[2 + i], out h.Pos[i]) || !P(f[9 + i], out h.Scale[i])) return false;
        for (int i = 0; i < 4; i++) if (!P(f[5 + i], out h.Rot[i])) return false;
        for (int i = 0; i < 3; i++) if (Math.Abs(h.Pos[i]) > 3f || h.Scale[i] <= 0f || h.Scale[i] > 20f) return false;
        return true;
    }

    private static string F(float v)
    {
        return v.ToString("F4", Inv);
    }

    private static bool P(string s, out float v)
    {
        return float.TryParse(s, NumberStyles.Float, Inv, out v) && !float.IsNaN(v) && !float.IsInfinity(v) && Math.Abs(v) < 1000f;
    }
}
