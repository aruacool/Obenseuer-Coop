using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// Group quest talks: the host gathers everyone, asks them, and relays the starter's dialogue to the others.
// Pure: no Unity types, so the tests compile it as it is.
internal sealed class GroupTalkMsg
{
    public string Kind;
    public int Id;
    public int Seq;
    public ulong Starter;
    public string Npc = "";
    public string Title = "";
    public string Label = "";
    public string Reason = "";
    public string Speaker = "";
    public string Text = "";
    public bool Yes;
    public int Index;
    public List<string> Answers = new List<string>();
    public List<bool> Enabled = new List<bool>();
}

internal static class GroupTalkWire
{
    public const string Channel = "grouptalk";
    public const int MaxText = 400;
    public const int MaxName = 60;
    public const int MaxNpc = 200;
    public const int MaxReason = 160;
    public const int MaxAnswers = 8;
    public const int MaxAnswer = 200;
    private const int MaxId = 999999999;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Req(int id, string npc, string title)
    {
        return Join("GTREQ", N(id), Clean(npc, MaxNpc), Clean(title, MaxNpc));
    }

    // A fallback conversation needs a host-confirmed NPC lock for guest quest edits.
    public static string NpcLive(int id, string npc, string title, bool recognized = true)
    {
        return Join(recognized ? "GTLIVE" : "GTWATCH", N(id), Clean(npc, MaxNpc), Clean(title, MaxNpc));
    }

    // The host offers a player to watch a talk that is already running.
    public static string Invite(int id, ulong starter, string npc, string label)
    {
        return Join("GTJOIN", N(id), starter.ToString(Inv), Clean(npc, MaxNpc), Clean(label, MaxName));
    }

    public static string Ask(int id, ulong starter, string npc, string label)
    {
        return Join("GTASK", N(id), starter.ToString(Inv), Clean(npc, MaxNpc), Clean(label, MaxName));
    }

    public static string Ans(int id, bool yes)
    {
        return Join("GTANS", N(id), yes ? "1" : "0");
    }

    public static string Go(int id, ulong starter, string npc)
    {
        return Join("GTGO", N(id), starter.ToString(Inv), Clean(npc, MaxNpc));
    }

    public static string Cancel(int id, string reason)
    {
        return Join("GTCANCEL", N(id), Clean(reason, MaxReason));
    }

    public static string Deny(int id, string reason)
    {
        return Join("GTDENY", N(id), Clean(reason, MaxReason));
    }

    public static string Line(int id, int seq, string speaker, string npc, string text)
    {
        return Join("GTLINE", N(id), N(seq), Clean(speaker, MaxName), Clean(npc, MaxNpc), Clean(text, MaxText));
    }

    public static string Menu(int id, int seq, IList<string> answers, IList<bool> enabled)
    {
        int count = answers == null ? 0 : Math.Min(answers.Count, MaxAnswers);
        StringBuilder b = new StringBuilder();
        b.Append("GTMENU|").Append(N(id)).Append('|').Append(N(seq)).Append('|').Append(N(count));
        for (int i = 0; i < count; i++)
        {
            bool on = enabled == null || i >= enabled.Count || enabled[i];
            b.Append('|').Append(Clean(answers[i], MaxAnswer)).Append('|').Append(on ? "1" : "0");
        }
        return b.ToString();
    }

    public static string Pick(int id, int seq, int index)
    {
        return Join("GTPICK", N(id), N(seq), N(index));
    }

    public static string End(int id)
    {
        return Join("GTEND", N(id));
    }

    public static bool TryParse(string raw, out GroupTalkMsg msg)
    {
        msg = null;
        if (string.IsNullOrEmpty(raw)) return false;
        string[] f = raw.Split('|');
        if (f.Length < 2) return false;
        GroupTalkMsg m = new GroupTalkMsg();
        m.Kind = f[0];
        if (!Int(f[1], out m.Id) || m.Id < 1 || m.Id > MaxId) return false;
        switch (m.Kind)
        {
            case "GTREQ":
            case "GTWATCH":
            case "GTLIVE":
                if (f.Length != 4 || f[2].Length == 0) return false;
                m.Npc = f[2];
                m.Title = f[3];
                break;
            case "GTASK":
            case "GTJOIN":
                if (f.Length != 5 || f[3].Length == 0) return false;
                if (!ulong.TryParse(f[2], NumberStyles.None, Inv, out m.Starter)) return false;
                m.Npc = f[3];
                m.Label = f[4];
                break;
            case "GTANS":
                if (f.Length != 3 || (f[2] != "0" && f[2] != "1")) return false;
                m.Yes = f[2] == "1";
                break;
            case "GTGO":
                if (f.Length != 4 || f[3].Length == 0) return false;
                if (!ulong.TryParse(f[2], NumberStyles.None, Inv, out m.Starter)) return false;
                m.Npc = f[3];
                break;
            case "GTCANCEL":
            case "GTDENY":
                if (f.Length != 3) return false;
                m.Reason = f[2];
                break;
            case "GTLINE":
                if (f.Length != 6 || !Int(f[2], out m.Seq)) return false;
                m.Speaker = f[3];
                m.Npc = f[4];
                m.Text = f[5];
                break;
            case "GTMENU":
                int count;
                if (f.Length < 4 || !Int(f[2], out m.Seq) || !Int(f[3], out count)) return false;
                if (count > MaxAnswers || f.Length != 4 + count * 2) return false;
                for (int i = 0; i < count; i++)
                {
                    string on = f[5 + i * 2];
                    if (on != "0" && on != "1") return false;
                    m.Answers.Add(f[4 + i * 2]);
                    m.Enabled.Add(on == "1");
                }
                break;
            case "GTPICK":
                if (f.Length != 4 || !Int(f[2], out m.Seq) || !Int(f[3], out m.Index) || m.Index >= MaxAnswers) return false;
                break;
            case "GTEND":
                if (f.Length != 2) return false;
                break;
            default:
                return false;
        }
        msg = m;
        return true;
    }

    public static string Clean(string text, int max)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string plain = text.Replace('|', '/').Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        return plain.Length > max ? plain.Substring(0, max) : plain;
    }

    private static string N(int value)
    {
        return value.ToString(Inv);
    }

    private static bool Int(string text, out int value)
    {
        return int.TryParse(text, NumberStyles.None, Inv, out value);
    }

    private static string Join(params string[] parts)
    {
        return string.Join("|", parts);
    }
}
