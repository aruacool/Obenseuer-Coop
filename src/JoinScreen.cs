using System;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// A compact box while a guest joins a host's world: the step it is on (of seven), what it measures there (megabytes of
// the world received, how far the game loaded the area), and one bar for the whole join.
internal static class JoinScreen
{
    private static readonly FieldInfo OperationField = AccessTools.Field(typeof(LoadingScreen), "operation");
    private static JoinStages.Step step = JoinStages.Step.None;
    private static float startedAt;
    private static float stepAt;
    private static float lastFrameAt;
    private static float longestFrame;
    private static float shown;
    private static int sendId = -1;
    private static int sendBytes;
    private static float received;
    private static object operationAtStart;
    private static GUIStyle title;
    private static GUIStyle line;
    private static GUIStyle small;
    private static Texture2D bar;

    // The host started sending the world: the transfer to watch, and its size.
    internal static void HostSending(int id, int bytes)
    {
        sendId = id;
        sendBytes = bytes;
        received = 0f;
        CoopLog.Log.Info("join screen: the host sends the world, " + JoinStages.Megabytes(1f, bytes));
    }

    private static AsyncOperation Operation()
    {
        LoadingScreen screen = LoadingScreen.instance;
        return screen == null || OperationField == null ? null : OperationField.GetValue(screen) as AsyncOperation;
    }

    // The game's scene load of this join, not one from before it.
    private static AsyncOperation OwnOperation()
    {
        AsyncOperation op = Operation();
        return op == null || ReferenceEquals(op, operationAtStart) ? null : op;
    }

    private static JoinStages.Step Now()
    {
        if (!Session.IsInLobby || Session.IsHost) return JoinStages.Step.None;
        GuestSession.Phase phase = GuestSession.Current;
        bool loading = phase == GuestSession.Phase.Loading;
        if (!loading) operationAtStart = Operation();
        AsyncOperation op = loading ? OwnOperation() : null;
        return JoinStages.Of(Session.JoinShown, Session.JoinAccepted, sendId >= 0, phase == GuestSession.Phase.Placing, loading, op != null && op.isDone,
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
                sendId = -1;
                return;
            }
            if (step == JoinStages.Step.None)
            {
                startedAt = now;
                longestFrame = 0f;
                shown = 0f;
            }
            if (s != step)
            {
                if (step != JoinStages.Step.None) CoopLog.Log.Info("join screen: " + JoinStages.Names[(int)step] + " took " + JoinStages.Clock(now - stepAt));
                step = s;
                stepAt = now;
            }
            if (Event.current.type == EventType.Repaint)
            {
                if (lastFrameAt > 0f && now - lastFrameAt > longestFrame && (s == JoinStages.Step.LoadingArea || s == JoinStages.Step.SettingUp)) longestFrame = now - lastFrameAt;
                lastFrameAt = now;
            }
            Paint(s, now);
        }
        catch (Exception e)
        {
            CoopLog.Once("JoinScreen.Draw", e);
        }
    }

    // How far the step is, 0 to 1, or -1 when it cannot tell; and what it measured, in words.
    private static float Part(JoinStages.Step s, out string detail)
    {
        detail = "";
        if (s == JoinStages.Step.Receiving)
        {
            float p = NetBlob.Progress(Session.HostId, sendId);
            if (p > received) received = p;
            detail = JoinStages.Megabytes(received, sendBytes);
            return received;
        }
        if (s == JoinStages.Step.LoadingArea)
        {
            AsyncOperation op = OwnOperation();
            if (op == null) return -1f;
            float p = Mathf.Clamp01(op.progress / 0.9f);
            detail = Mathf.RoundToInt(p * 100f) + "%";
            return p;
        }
        if (s == JoinStages.Step.HostSaving && !Session.HostReady && Session.HostWhy.Length > 0) detail = Session.HostWhy;
        return -1f;
    }

    private static void Styles()
    {
        if (title != null) return;
        title = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, clipping = TextClipping.Clip };
        title.normal.textColor = new Color(1f, .79f, .42f);
        line = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true, clipping = TextClipping.Clip };
        line.normal.textColor = new Color(.93f, .88f, .76f);
        small = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.UpperRight };
        small.normal.textColor = new Color(.77f, .80f, .75f);
        bar = Texture2D.whiteTexture;
    }

    private static void Paint(JoinStages.Step s, float now)
    {
        Styles();
        string detail;
        float part = Part(s, out detail);
        float goal = JoinStages.Overall(s, part, now - stepAt);
        // The bar glides to where the join is and never goes back.
        if (goal > shown) shown = Mathf.MoveTowards(shown, goal, Mathf.Max(0.02f, (goal - shown) * 4f) * Mathf.Min(0.1f, Time.unscaledDeltaTime));
        float w = Mathf.Min(460f, Screen.width - 40f), h = 74f;
        Rect r = new Rect((Screen.width - w) / 2f, Screen.height - h - 48f, w, h);
        Color old = GUI.color;
        GUI.color = new Color(0.06f, 0.055f, 0.05f, 0.92f);
        GUI.DrawTexture(r, bar);
        string host = Session.DisplayName(Session.HostId);
        string scene = GuestSession.Scene;
        if (string.IsNullOrEmpty(scene)) scene = Session.HostSceneName;
        GUI.color = old;
        GUI.Label(new Rect(r.x + 14f, r.y + 8f, w - 120f, 22f), "Joining " + host + (string.IsNullOrEmpty(scene) ? "" : " in " + scene), title);
        GUI.Label(new Rect(r.xMax - 104f, r.y + 10f, 90f, 20f), Mathf.RoundToInt(shown * 100f) + "%  " + JoinStages.Clock(now - startedAt), small);
        Rect track = new Rect(r.x + 14f, r.y + 33f, w - 28f, 6f);
        GUI.color = new Color(1f, 1f, 1f, 0.12f);
        GUI.DrawTexture(track, bar);
        GUI.color = new Color(1f, .79f, .42f, 0.95f);
        GUI.DrawTexture(new Rect(track.x, track.y, track.width * shown, track.height), bar);
        GUI.color = old;
        string text = "<color=#8a8a80>" + ((int)s + 1) + "/" + JoinStages.Names.Length + "</color>  <b>" + JoinStages.Names[(int)s] + "</b>";
        if (detail.Length > 0) text += "  <color=#c4ccbf>" + detail + "</color>";
        if (s == JoinStages.Step.SettingUp && longestFrame > 2f) text += "  <color=#8a8a80>(the game may stand still here)</color>";
        GUI.Label(new Rect(r.x + 14f, r.y + 45f, w - 120f, 22f), text, line);
        GUI.Label(new Rect(r.xMax - 104f, r.y + 48f, 90f, 20f), "F7 twice: leave", small);
    }
}
