using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using ObenseuerCore;
using UnityEngine;

internal static class CoopUi
{
    public const string Channel = "mods";
    private const float ModResend = 30f;
    private static readonly Dictionary<string, string> mine = new Dictionary<string, string>();
    private static readonly Dictionary<ulong, Dictionary<string, string>> theirs = new Dictionary<ulong, Dictionary<string, string>>();
    private static readonly Dictionary<ulong, Dictionary<string, string>> incoming = new Dictionary<ulong, Dictionary<string, string>>();
    private static readonly Dictionary<ulong, float> sentAt = new Dictionary<ulong, float>();
    private static readonly HashSet<ulong> warned = new HashSet<ulong>();
    private static bool showPlayers;
    private static CoopMenu actions;
    private static UnityEngine.UI.Button look;
    private static UnityEngine.UI.Button pause;

    private static void HideActions()
    {
        if (actions != null) actions.Remove();
        actions = null;
    }

    private static void Menus()
    {
        if (!Session.IsInLobby || DeathOpen || BodyPicker.IsOpen || !Paused)
        {
            ClosePlayers();
            HideActions();
            return;
        }
        if (Input.GetKeyDown(KeyCode.F9)) showPlayers = !showPlayers;
        if (Input.GetKeyDown(KeyCode.Escape)) showPlayers = false;
        if (showPlayers)
        {
            HideActions();
            CoopPlayersPanel.Tick();
            return;
        }
        CoopPlayersPanel.Hide();
        if (actions == null || !actions.Alive)
        {
            actions = new CoopMenu("Co-op pause actions",260,158,true);
            actions.Action("Co-op players (F9)",8,8,244,42,() => showPlayers = true);
            look = actions.Action("Change look",8,58,244,42,() => BodyPicker.Show(false));
            pause = actions.Action("Pause for everyone",8,108,244,42,() => SharedPause.Toggle());
        }
        actions.Fit();
        pause.GetComponentInChildren<TMPro.TMP_Text>().text = SharedPause.Active ? "Resume for everyone" : "Pause for everyone";
        look.interactable = BodyPick.CanChoose;
        look.GetComponentInChildren<TMPro.TMP_Text>().text = look.interactable ? "Change look" : "Waiting for save";
    }
    private static GUIStyle box;
    private static GUIStyle label;
    private static GUIStyle button;
    public static bool DeathOpen;

    private static void ReadMine()
    {
        if (mine.Count > 0) return;
        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            string location;
            try { location = asm.Location; }
            catch (Exception) { continue; }
            if (string.IsNullOrEmpty(location) || location.IndexOf("plugins", StringComparison.OrdinalIgnoreCase) < 0) continue;
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch (Exception) { continue; }
            foreach (Type t in types)
            {
                if (t == null) continue;
                object[] attrs;
                try { attrs = t.GetCustomAttributes(typeof(BepInPlugin), false); }
                catch (Exception) { continue; }
                for (int i = 0; i < attrs.Length; i++)
                {
                    BepInPlugin p = attrs[i] as BepInPlugin;
                    if (p == null || string.IsNullOrEmpty(p.GUID)) continue;
                    PropertyInfo vp = p.GetType().GetProperty("Version");
                    object v = vp == null ? null : vp.GetValue(p, null);
                    mine[Clean(p.GUID)] = Clean(v == null ? "?" : v.ToString());
                }
            }
        }
    }

    private static string Clean(string s)
    {
        return string.IsNullOrEmpty(s) ? "" : s.Replace('|', '_').Replace('\n', ' ');
    }

    public static void Tick()
    {
        try
        {
            Menus();
            if (!Session.IsInLobby) return;
            ReadMine();
            float now = Time.unscaledTime;
            foreach (ulong peer in Session.Peers)
            {
                float at;
                if (sentAt.TryGetValue(peer, out at) && now - at < ModResend) continue;
                sentAt[peer] = now;
                foreach (KeyValuePair<string, string> m in mine) Session.Send(peer, Channel, "MOD|" + m.Key + "|" + m.Value, true);
                Session.Send(peer, Channel, "MODEND|" + mine.Count, true);
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("CoopUi.Tick", e);
        }
    }

    public static void Handle(ulong from, string text)
    {
        if (!Session.Peers.Contains(from) || text == null || text.Length > 300) return;
        string[] f = text.Split('|');
        Dictionary<string, string> list;
        if (!incoming.TryGetValue(from, out list)) incoming[from] = list = new Dictionary<string, string>();
        if (f[0] == "MOD" && f.Length == 3 && list.Count < 200) list[f[1]] = f[2];
        else if (f[0] == "MODEND")
        {
            theirs[from] = list;
            incoming.Remove(from);
            List<string> diff = Differences(from);
            if (diff.Count > 0 && warned.Add(from))
            {
                CoopLog.Log.Info("coop: mod differences with " + Session.DisplayName(from) + ": " + string.Join("; ", diff.ToArray()));
                CoopNotice.Show("mods|" + from, "Mods differ from " + Session.DisplayName(from) + " (" + diff.Count + "). Press F9 to see.", 8f);
            }
        }
    }

    internal static List<string> Differences(ulong peer)
    {
        List<string> result = new List<string>();
        Dictionary<string, string> list;
        if (!theirs.TryGetValue(peer, out list)) return result;
        foreach (KeyValuePair<string, string> m in mine)
        {
            string v;
            if (!list.TryGetValue(m.Key, out v)) result.Add(m.Key + " " + m.Value + " only here");
            else if (v != m.Value) result.Add(m.Key + " here " + m.Value + ", there " + v);
        }
        foreach (KeyValuePair<string, string> m in list)
        {
            if (!mine.ContainsKey(m.Key)) result.Add(m.Key + " " + m.Value + " only on " + Session.DisplayName(peer));
        }
        return result;
    }

    internal static string ModVersion(ulong peer)
    {
        Dictionary<string, string> list;
        if (!theirs.TryGetValue(peer, out list)) return "";
        string version;
        return list.TryGetValue(Plugin.PluginGuid, out version) ? version : "";
    }

    internal static string ModList()
    {
        ReadMine();
        string text = "";
        foreach (KeyValuePair<string, string> m in mine)
        {
            text += (text.Length == 0 ? "" : "; ") + m.Key + " " + m.Value;
        }
        return text.Length == 0 ? "none" : text;
    }

    internal static bool ModListKnown(ulong peer)
    {
        return theirs.ContainsKey(peer);
    }

    internal static void ClosePlayers()
    {
        showPlayers = false;
        CoopPlayersPanel.Hide();
    }

    private static bool Paused
    {
        get { return PauseMenu.instance != null && GameController.instance != null && GameController.instance.GameIsPaused; }
    }

    public static void Reset()
    {
        showPlayers = false;
        HideActions();
        DeathOpen = false;
        CoopAvatars.Clear();
        CoopPlayersPanel.Reset();
        theirs.Clear();
        incoming.Clear();
        sentAt.Clear();
        warned.Clear();
    }

    private static void Styles()
    {
        if (box != null) return;
        box = new GUIStyle(GUI.skin.box);
        box.normal.background = Texture2D.whiteTexture;
        label = new GUIStyle(GUI.skin.label);
        label.fontSize = 15;
        label.wordWrap = true;
        label.normal.textColor = new Color(0.93f, 0.88f, 0.76f);
        button = new GUIStyle(GUI.skin.button);
        button.fontSize = 16;
        button.fixedHeight = 36f;
    }

    public static void Draw()
    {
        try
        {
            CoopAlert.Draw();
            CoopAlert.DrawWaiting();
            CoopChat.Draw();
            JoinScreen.Draw();
            if (!Session.IsInLobby) return;
            Styles();
            if (DeathOpen)
            {
                DrawDeath();
                return;
            }
            if (!BodyPicker.IsOpen && Paused && FreeRoam.VoteScene != null) DrawVote();
            if (SharedPause.Active && !BodyPicker.IsOpen && !Paused) DrawSharedPause();
            else if (BedHold.Holding && !BodyPicker.IsOpen && !Paused) DrawBedHold();
            else if (Solo.SleepingAlone && !BodyPicker.IsOpen && !Paused) DrawSleepAlone();
            else if (Emote.Dancing && !BodyPicker.IsOpen && !Paused) DrawDancing();
            else if (!BodyPicker.IsOpen && !Paused) DrawBedInvite();
        }
        catch (Exception e)
        {
            CoopLog.Once("CoopUi.Draw", e);
        }
    }

    private static void Panel(Rect r)
    {
        Color old = GUI.color;
        GUI.color = new Color(0.08f, 0.07f, 0.06f, 0.92f);
        GUI.Box(r, GUIContent.none, box);
        GUI.color = old;
    }

    private static void DrawVote()
    {
        Rect r = new Rect(20, 20, 420, 130);
        UiShield.Block(r);
        Panel(r);
        GUILayout.BeginArea(new Rect(r.x + 14, r.y + 10, r.width - 28, r.height - 20));
        GUILayout.Label("The host invites you to " + FreeRoam.VoteScene, label);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Go", button)) FreeRoam.VoteChoice = 1;
        if (GUILayout.Button("Stay", button)) FreeRoam.VoteChoice = 2;
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    // Shown to every player while the shared pause is on and their ESC menu is closed.
    private static void DrawSharedPause()
    {
        float w = 380f, h = 120f;
        Rect r = new Rect((Screen.width - w) / 2f, Screen.height * 0.18f, w, h);
        UiShield.Block(r);
        Panel(r);
        GUILayout.BeginArea(new Rect(r.x + 16, r.y + 12, w - 32, h - 24));
        GUILayout.Label("<size=20><b>Paused for everyone</b></size>", label);
        GUILayout.Label("Paused by " + SharedPause.By + ". Anyone can resume.", label);
        if (GUILayout.Button("Resume for everyone", button)) SharedPause.Toggle();
        GUILayout.EndArea();
    }

    // Lying in bed awake until every player is in bed.
    private static GUIStyle bedTitle;
    private static GUIStyle bedRow;
    private static GUIStyle bedSmall;

    private static void BedStyles()
    {
        if (bedTitle != null) return;
        bedTitle = new GUIStyle(label) { fontSize = 22, fontStyle = FontStyle.Bold, richText = true };
        bedTitle.normal.textColor = new Color(1f, .79f, .42f);
        bedRow = new GUIStyle(label) { fontSize = 16, richText = true };
        bedSmall = new GUIStyle(label) { fontSize = 13, richText = true, wordWrap = true };
        bedSmall.normal.textColor = new Color(.77f, .80f, .75f);
    }

    // Lying in bed, waiting for everyone: who is down, who is still up, what was chosen, and the way out.
    private static void DrawBedHold()
    {
        BedStyles();
        bool fresh = BedVote.ListFresh;
        IList<string> down = BedVote.ReadyNames, up = BedVote.UpNames;
        int total = fresh ? down.Count + up.Count : 0;
        int rows = Mathf.Max(1, total);
        float w = Mathf.Min(460f, Screen.width - 40f), h = 290f + rows * 26f;
        Rect r = new Rect((Screen.width - w) / 2f, Screen.height * 0.14f, w, h);
        UiShield.Block(r);
        Panel(r);
        Color old = GUI.color;
        GUI.color = new Color(.55f, .62f, 1f, .85f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, 3f), Texture2D.whiteTexture);
        GUI.color = old;
        GUILayout.BeginArea(new Rect(r.x + 20, r.y + 14, w - 40, h - 26));
        GUILayout.Label("Going to sleep", bedTitle);
        float hrs = BedHold.Hours;
        GUILayout.Label(hrs < 0f ? "You chose to sleep until rested." : "You chose to sleep " + hrs.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + (hrs == 1f ? " hour" : " hours") + (BedHold.Alarm ? ", with the alarm set." : "."), bedSmall);
        GUILayout.Label("Everyone falls asleep together once every player lies down.", bedSmall);
        GUILayout.Space(8f);
        // Progress bar.
        Rect bar = GUILayoutUtility.GetRect(w - 40f, 10f);
        GUI.color = new Color(1f, 1f, 1f, .12f);
        GUI.DrawTexture(bar, Texture2D.whiteTexture);
        GUI.color = new Color(.55f, .62f, 1f, .95f);
        if (total > 0) GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * down.Count / total, bar.height), Texture2D.whiteTexture);
        GUI.color = old;
        GUILayout.Space(6f);
        if (total == 0) GUILayout.Label("<color=#c4ccbf>Asking the host who is in bed...</color>", bedRow);
        else
        {
            foreach (string n in down) GUILayout.Label("<color=#8fd18f>[x]</color>  " + n + "  <color=#8a8a80>lying down</color>", bedRow);
            foreach (string n in up) GUILayout.Label("<color=#6f6f66>[  ]</color>  " + n + "  <color=#d8b56a>still up</color>", bedRow);
        }
        GUILayout.FlexibleSpace();
        GUILayout.Label((total > 0 ? down.Count + " of " + total + " in bed. " : "") + "Lying here for " + JoinStages.Clock(BedHold.HeldFor) + ".", bedSmall);
        if (GUILayout.Button("Sleep on my own (" + (int)RestRule.AloneSeconds + " s)", button)) BedHold.SleepAlone();
        GUILayout.Label("You wake up rested and no time is skipped for anyone.", bedSmall);
        if (GUILayout.Button("Get out of bed (F8)", button)) BedHold.GetUp();
        GUILayout.EndArea();
    }

    private static void DrawSleepAlone()
    {
        BedStyles();
        float w = Mathf.Min(460f, Screen.width - 40f), h = 112f;
        Rect r = new Rect((Screen.width - w) / 2f, Screen.height * 0.14f, w, h);
        Panel(r);
        float left = Solo.AloneLeft;
        Color old = GUI.color;
        GUI.color = new Color(.55f, .62f, 1f, .95f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width * (1f - left / RestRule.AloneSeconds), 3f), Texture2D.whiteTexture);
        GUI.color = old;
        GUILayout.BeginArea(new Rect(r.x + 20, r.y + 12, w - 40, h - 20));
        GUILayout.Label("Sleeping on your own", bedTitle);
        GUILayout.Label("You wake up rested in " + Mathf.CeilToInt(left) + " s. The others play on at normal speed.", bedSmall);
        GUILayout.Label("F8 gets you up now, without the rest.", bedSmall);
        GUILayout.EndArea();
    }

    private static void DrawDancing()
    {
        BedStyles();
        float w = Mathf.Min(400f, Screen.width - 40f), h = 74f;
        Rect r = new Rect((Screen.width - w) / 2f, 18f, w, h);
        Panel(r);
        GUILayout.BeginArea(new Rect(r.x + 16, r.y + 8, w - 32, h - 14));
        GUILayout.Label("You are dancing", bedTitle);
        GUILayout.Label("Everyone here sees it. Move, or type /twerk again, to stop.", bedSmall);
        GUILayout.EndArea();
    }

    // Someone else lies in bed waiting: tell the others, without taking the mouse.
    private static void DrawBedInvite()
    {
        if (!Session.LocalInWorld || !BedVote.ListFresh) return;
        IList<string> down = BedVote.ReadyNames;
        if (down.Count == 0) return;
        WaitingController wc = WaitingController.instance;
        if (wc != null && wc.IsSleeping) return;
        BedStyles();
        int total = down.Count + BedVote.UpNames.Count;
        string who = down.Count == 1 ? down[0] + " is" : string.Join(", ", new List<string>(down).ToArray()) + " are";
        float w = Mathf.Min(440f, Screen.width - 40f), h = 74f;
        Rect r = new Rect((Screen.width - w) / 2f, 18f, w, h);
        Panel(r);
        GUILayout.BeginArea(new Rect(r.x + 16, r.y + 10, w - 32, h - 18));
        GUILayout.Label("<b>" + who + " in bed</b>  <color=#c4ccbf>(" + down.Count + "/" + total + ")</color>", bedRow);
        GUILayout.Label("Go to a bed and choose Sleep to sleep together.", bedSmall);
        GUILayout.EndArea();
    }

    private static void DrawDeath()
    {
        float w = 460f, h = 230f;
        Rect r = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        UiShield.Full();
        Panel(r);
        GUILayout.BeginArea(new Rect(r.x + 18, r.y + 16, w - 36, h - 32));
        GUILayout.Label("<size=22><b>You died</b></size>", label);
        GUILayout.Label("The others keep playing. Choose how to come back.", label);
        GUILayout.Space(8f);
        if (GUILayout.Button("Wake up at home", button)) Solo.ChooseHome();
        if (GUILayout.Button(Session.IsHost ? "Load a save (the guests come along)" : "Rejoin the host's world", button)) Solo.ChooseReload();
        GUILayout.Label("Waking at home automatically in a minute.", label);
        GUILayout.EndArea();
    }
}
