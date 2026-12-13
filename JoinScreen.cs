using System;
using UnityEngine;

// What is going on while a guest joins a host's world: each step with a tick, the time spent on the current step and
// in all, and a word on the long one (the game loading the host's save, when the screen may stand still for a while).
internal static class JoinScreen
{
    private static JoinStages.Step step = JoinStages.Step.None;
    private static float startedAt;
    private static float stepAt;
    private static float lastFrameAt;
    private static float longestFrame;
    private static GUIStyle title;
    private static GUIStyle line;
    private static GUIStyle small;
    private static Texture2D bar;

    private static JoinStages.Step Now()
    {
        if (!Session.IsInLobby || Session.IsHost) return JoinStages.Step.None;
        GuestSession.Phase phase = GuestSession.Current;
        return JoinStages.Of(Session.JoinPending, Session.JoinAccepted, phase == GuestSession.Phase.Placing, phase == GuestSession.Phase.Loading,
            phase == GuestSession.Phase.Loaded, GuestWorld.SpawnPending, GuestSession.Following);
    }

    public static void Draw()
    {
        try
        {
            if (Event.current == null || Event.current.type != EventType.Repaint && Event.current.type != EventType.Layout) return;
            float now = Time.realtimeSinceStartup;
            JoinStages.Step s = Now();
            if (s == JoinStages.Step.None)
            {
                if (step != JoinStages.Step.None) CoopLog.Log.Info("join screen: done after " + JoinStages.Clock(now - startedAt));
                step = s;
                return;
            }
            if (step == JoinStages.Step.None)
            {
                startedAt = now;
                longestFrame = 0f;
            }
            if (s != step)
            {
                if (step != JoinStages.Step.None) CoopLog.Log.Info("join screen: " + JoinStages.Names[(int)step] + " took " + JoinStages.Clock(now - stepAt));
                step = s;
                stepAt = now;
            }
            if (Event.current.type == EventType.Repaint)
            {
                if (lastFrameAt > 0f && now - lastFrameAt > longestFrame && s == JoinStages.Step.Loading) longestFrame = now - lastFrameAt;
                lastFrameAt = now;
            }
            Paint(s, now);
        }
        catch (Exception e)
        {
            CoopLog.Once("JoinScreen.Draw", e);
        }
    }

    private static void Styles()
    {
        if (title != null) return;
        title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, wordWrap = true };
        title.normal.textColor = new Color(1f, .79f, .42f);
        line = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true, richText = true };
        line.normal.textColor = new Color(.93f, .88f, .76f);
        small = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
        small.normal.textColor = new Color(.77f, .80f, .75f);
        bar = Texture2D.whiteTexture;
    }

    private static void Paint(JoinStages.Step s, float now)
    {
        Styles();
        float w = Mathf.Min(560f, Screen.width - 40f), h = 300f;
        Rect r = new Rect((Screen.width - w) / 2f, Screen.height - h - 60f, w, h);
        Color old = GUI.color;
        GUI.color = new Color(0.06f, 0.055f, 0.05f, 0.94f);
        GUI.DrawTexture(r, bar);
        GUI.color = new Color(1f, .79f, .42f, 0.9f);
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, 3f), bar);
        GUI.color = old;
        GUILayout.BeginArea(new Rect(r.x + 20, r.y + 14, w - 40, h - 28));
        string host = Session.DisplayName(Session.HostId);
        string scene = GuestSession.Scene;
        if (string.IsNullOrEmpty(scene)) scene = Session.HostSceneName;
        GUILayout.Label("Joining " + host + (string.IsNullOrEmpty(scene) ? "" : " in " + scene), title);
        GUILayout.Space(6f);
        for (int i = 0; i < JoinStages.Names.Length; i++)
        {
            string mark = i < (int)s ? "<color=#8fd18f>[x]</color>" : i == (int)s ? "<color=#ffc96b>[>]</color>" : "<color=#6f6f66>[  ]</color>";
            string text = i == (int)s ? "<b>" + JoinStages.Names[i] + "</b>  <color=#c4ccbf>" + JoinStages.Clock(now - stepAt) + "</color>" : JoinStages.Names[i];
            if (i > (int)s) text = "<color=#8a8a80>" + text + "</color>";
            GUILayout.Label(mark + "  " + text, line);
        }
        GUILayout.Space(6f);
        GUILayout.Label(Hint(s, host, now), small);
        GUILayout.FlexibleSpace();
        GUILayout.Label("In all " + JoinStages.Clock(now - startedAt) + ". F7 twice leaves the lobby.", small);
        GUILayout.EndArea();
    }

    private static string Hint(JoinStages.Step s, string host, float now)
    {
        switch (s)
        {
            case JoinStages.Step.Asking:
                return "Waiting for " + host + "'s game to answer.";
            case JoinStages.Step.HostSending:
                return host + "'s game saves its world and sends it to you. This takes a few seconds, longer on a big save.";
            case JoinStages.Step.Placing:
                return "Writing the host's world into a co-op save folder on your machine.";
            case JoinStages.Step.Loading:
                return "Your game loads the host's save like any other save. It can stand still for a long while here, which does not mean it froze."
                    + (longestFrame > 1f ? " The game currently draws about one frame every " + longestFrame.ToString("0.0") + " s." : "");
            case JoinStages.Step.Arriving:
                return "Finding a safe spot for you.";
        }
        return "";
    }
}
