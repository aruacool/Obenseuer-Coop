using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

internal static class CoopPlayersPanel
{
    private const int PageSize = 4;
    private static readonly Color GreenLine = new Color(.64f,.85f,.49f);
    private static readonly Color InkDim = CoopMenu.Muted;
    private static readonly Color AmberLit = CoopMenu.Amber;
    private static CoopMenu menu;
    private static TMPro.TMP_Text subtitle, summary;
    private static readonly TMPro.TMP_Text[] names = new TMPro.TMP_Text[Session.MaxMembers];
    private static readonly TMPro.TMP_Text[] states = new TMPro.TMP_Text[Session.MaxMembers];
    private static readonly TMPro.TMP_Text[] mods = new TMPro.TMP_Text[Session.MaxMembers];
    private static readonly UnityEngine.UI.RawImage[] avatars = new UnityEngine.UI.RawImage[Session.MaxMembers];
    private static readonly TMPro.TMP_Text[] details = new TMPro.TMP_Text[PageSize];
    private static UnityEngine.UI.Button previous, next, change;
    private static int page;
    private static float nextRefresh;
    private static string hostLine;
    private static int waitingPeers;
    private static readonly List<ulong> memberIds = new List<ulong>();
    private static readonly List<RowData> rows = new List<RowData>();
    private static readonly List<PresenceRecord> records = new List<PresenceRecord>();
    private static readonly List<string> diffs = new List<string>();

    private sealed class RowData
    {
        public ulong Id;
        public bool You, Host;
        public string Name, Line, Version, Mods;
        public Color ModsColor = InkDim;
    }

    public static void Reset()
    {
        Hide();
        records.Clear();
        rows.Clear();
        memberIds.Clear();
        diffs.Clear();
    }

    public static void Hide()
    {
        if (menu != null) menu.Remove();
        menu = null;
        page = 0;
    }

    public static void Tick()
    {
        if (menu == null || !menu.Alive)
        {
            Build();
            nextRefresh = 0;
        }
        menu.Fit();
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 1f;
        Refresh();
        Render();
    }

    private static void Build()
    {
        menu = new CoopMenu("Co-op players",850,610);
        menu.Text("CO-OP PLAYERS",26,14,450,42,32,AmberLit);
        menu.Text(Plugin.LobbyVersion,488,18,336,32,16,InkDim).alignment = TMPro.TextAlignmentOptions.Right;
        subtitle = menu.Text("",26,56,798,30,18,InkDim);
        for (int i=0;i<names.Length;i++)
        {
            float y = 100+i*72;
            avatars[i] = menu.Picture(26,y,58);
            names[i] = menu.Text("",100,y,414,28,21,Color.white);
            states[i] = menu.Text("",100,y+29,465,26,16,InkDim);
            mods[i] = menu.Text("",570,y,254,58,16,InkDim);
            mods[i].alignment = TMPro.TextAlignmentOptions.Right;
        }
        summary = menu.Text("",26,389,538,34,18,AmberLit);
        previous = menu.Action("Previous",574,389,120,34,() => { page--; Render(); });
        next = menu.Action("Next",704,389,120,34,() => { page++; Render(); });
        for (int i=0;i<PageSize;i++) details[i] = menu.Text("",26,428+i*26,798,25,16,InkDim);
        change = menu.Action("Change look",26,545,392,42,() => BodyPicker.Show(false));
        menu.Action("Back (F9)",432,545,392,42,CoopUi.ClosePlayers);
    }

    private static void Render()
    {
        subtitle.text = hostLine;
        for (int i=0;i<names.Length;i++)
        {
            RowData row = i<rows.Count ? rows[i] : null;
            avatars[i].texture = row == null ? null : CoopAvatars.Get(row.Id);
            avatars[i].enabled = avatars[i].texture != null;
            names[i].text = row == null ? "" : row.Name+(row.Host ? "  (host)" : "")+(row.You ? "  (you)" : "");
            names[i].color = row != null && row.Host ? AmberLit : Color.white;
            states[i].text = row == null ? "" : Join(row.Line,row.Version);
            mods[i].text = row == null ? "" : row.Mods;
            mods[i].color = row == null ? InkDim : row.ModsColor;
        }
        int pages = Math.Max(1,(diffs.Count+PageSize-1)/PageSize);
        page = Math.Max(0,Math.Min(page,pages-1));
        previous.gameObject.SetActive(pages>1);
        next.gameObject.SetActive(pages>1);
        previous.interactable = page>0;
        next.interactable = page+1<pages;
        summary.text = diffs.Count == 0 ? (waitingPeers == 0 ? "All mods match" : "Waiting for mod lists") :
            "Mod differences   "+(page+1)+" / "+pages;
        for (int i=0;i<PageSize;i++)
        {
            int n = page*PageSize+i;
            details[i].text = n<diffs.Count ? diffs[n] : "";
        }
        change.interactable = BodyPick.CanChoose;
        change.GetComponentInChildren<TMPro.TMP_Text>().text = change.interactable ? "Change look" : "Waiting for save";
    }

    private static void Refresh()
    {
        memberIds.Clear();
        memberIds.AddRange(Lobby.Members);
        memberIds.Sort(CompareMembers);
        CoopAvatars.Sync(memberIds);
        records.Clear();
        records.AddRange(Session.Remotes());
        for (int i = 0; i < memberIds.Count; i++)
        {
            if (i >= rows.Count) rows.Add(new RowData());
            Fill(rows[i], memberIds[i]);
        }
        for (int i = rows.Count - 1; i >= memberIds.Count; i--) rows.RemoveAt(i);
        BuildDiffs();
        hostLine = (Session.IsHost ? "Hosting" : "Joined " + Session.DisplayName(Session.HostId) + "'s lobby") + "  -  " + memberIds.Count + " of " + Session.MaxMembers + " players";
    }

    private static int CompareMembers(ulong a, ulong b)
    {
        ulong host = Session.HostId;
        if (a == host && b != host) return -1;
        if (b == host && a != host) return 1;
        int byName = string.Compare(Session.DisplayName(a), Session.DisplayName(b), StringComparison.OrdinalIgnoreCase);
        if (byName != 0) return byName;
        return a.CompareTo(b);
    }

    private static void Fill(RowData row, ulong id)
    {
        bool self = id == Session.Me;
        row.Id = id;
        row.You = self;
        row.Host = id == Session.HostId;
        string display = Session.DisplayName(id);
        row.Name = display;
        string area = self ? GameRefs.AreaId : Session.AreaOf(id);
        bool inWorld = self ? Session.LocalInWorld : area != null;
        bool peer = self || Session.Peers.Contains(id);
        if (inWorld)
        {
            row.Line = Join("connected", Where(id, self, area, inWorld));
        }
        else if (self && Session.JoinPending)
        {
            row.Line = "joining";
        }
        else if (row.Host && Session.HostReload)
        {
            row.Line = "loading world";
        }
        else if (peer)
        {
            row.Line = "in menu";
        }
        else
        {
            row.Line = "away";
        }
        string known = self ? Plugin.Version : CoopUi.ModVersion(id);
        row.Version = known.Length > 0 ? "Co-op " + known : "";
    }

    private static void BuildDiffs()
    {
        diffs.Clear();
        waitingPeers = 0;
        for (int i = 0; i < rows.Count; i++)
        {
            RowData row = rows[i];
            if (row.You)
            {
                row.Mods = "";
                continue;
            }
            if (!CoopUi.ModListKnown(row.Id))
            {
                waitingPeers++;
                row.Mods = "mod list pending";
                row.ModsColor = InkDim;
                continue;
            }
            List<string> list = CoopUi.Differences(row.Id);
            if (list.Count == 0)
            {
                row.Mods = "mods match";
                row.ModsColor = GreenLine;
                continue;
            }
            row.Mods = list.Count == 1 ? "1 mod difference" : list.Count + " mod differences";
            row.ModsColor = AmberLit;
            for (int j = 0; j < list.Count; j++)
            {
                diffs.Add(Shorten(list[j], row.Name));
            }
        }
    }

    private static string Shorten(string diff, string peer)
    {
        int space = diff.IndexOf(' ');
        if (space <= 0) return diff;
        string id = diff.Substring(0, space);
        int dot = id.LastIndexOf('.');
        if (dot >= 0 && dot + 1 < id.Length) id = id.Substring(dot + 1);
        string rest = diff.Substring(space + 1);
        if (rest.EndsWith(" only here", StringComparison.Ordinal)) return id + " " + rest.Substring(0, rest.Length - 10) + " only on you";
        int there = rest.IndexOf(", there ", StringComparison.Ordinal);
        if (there > 0 && rest.StartsWith("here ", StringComparison.Ordinal)) return id + " " + rest.Substring(5, there - 5) + " on you, " + rest.Substring(there + 8) + " on " + peer;
        return id + " " + rest;
    }

    private static string Join(string first, string second)
    {
        return second.Length == 0 ? first : first + "  -  " + second;
    }

    private static string Where(ulong id, bool self, string area, bool inWorld)
    {
        string place = Prettify(area);
        string distance = Distance(id, self, area, inWorld);
        if (distance.Length == 0) return place;
        return place.Length == 0 ? distance : place + "  -  " + distance;
    }

    private static string Distance(ulong id, bool self, string area, bool inWorld)
    {
        if (self || !inWorld || area != GameRefs.AreaId) return "";
        Transform local = GameRefs.LocalPlayer;
        if (local == null) return "";
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].Peer != id) continue;
            float distance = Vector3.Distance(local.position, records[i].Position);
            if (float.IsNaN(distance) || float.IsInfinity(distance)) return "";
            return Mathf.RoundToInt(distance) + " m";
        }
        return "";
    }

    private static string Prettify(string area)
    {
        if (string.IsNullOrEmpty(area)) return "";
        if (area.StartsWith("Interior ", StringComparison.Ordinal) || area.StartsWith("Exterior ", StringComparison.Ordinal)) area = area.Substring(9);
        if (area.Length > 26) area = area.Substring(0, 25) + "...";
        return area;
    }

}
