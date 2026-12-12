using System;
using UnityEngine;

// The yes/no box for a group quest talk. Drawn by the mod (like CoopAlert): the game's own confirm box only lives
// inside shop screens. Y joins, N declines; the buttons work when the cursor is free.
internal static class GroupTalkPrompt
{
    private const float BoxWidth = 500f;
    private const float BoxHeight = 210f;
    private const float ButtonWidth = 150f;
    private const float ButtonHeight = 36f;
    private const int Depth = -90;
    private static int showingId;
    private static string body;
    private static Action<bool> answer;
    private static float deadline;
    private static GUIStyle box;
    private static GUIStyle title;
    private static GUIStyle text;
    private static GUIStyle button;

    public static bool Showing(int id)
    {
        return showingId != 0 && showingId == id;
    }

    public static void Show(int id, string message, Action<bool> onAnswer)
    {
        if (showingId != 0) Answer(false);
        showingId = id;
        body = message;
        answer = onAnswer;
        deadline = Time.unscaledTime + GroupTalkHost.AnswerSeconds;
        CoopLog.Log.Info("coop: group talk " + id + " asking this player");
    }

    public static void Close()
    {
        showingId = 0;
        answer = null;
    }

    public static void Tick()
    {
        if (showingId == 0) return;
        if (Time.unscaledTime > deadline)
        {
            Answer(false);
            return;
        }
        if (Input.GetKeyDown(KeyCode.Y)) Answer(true);
        else if (Input.GetKeyDown(KeyCode.N)) Answer(false);
    }

    public static void Draw()
    {
        try
        {
            if (showingId == 0) return;
            Styles();
            Rect r = new Rect((Screen.width - BoxWidth) / 2f, Screen.height * 0.18f, BoxWidth, BoxHeight);
            GUI.depth = Depth;
            Color old = GUI.color;
            GUI.color = new Color(0.08f, 0.07f, 0.06f, 0.94f);
            GUI.Box(r, GUIContent.none, box);
            GUI.color = old;
            int left = Mathf.Max(0, Mathf.CeilToInt(deadline - Time.unscaledTime));
            GUI.Label(new Rect(r.x + 20, r.y + 14, r.width - 40, 30), "Group conversation (" + left + "s)", title);
            GUI.Label(new Rect(r.x + 20, r.y + 52, r.width - 40, 90), body, text);
            float y = r.y + r.height - ButtonHeight - 16;
            if (GUI.Button(new Rect(r.x + r.width / 2f - ButtonWidth - 10, y, ButtonWidth, ButtonHeight), "Join (Y)", button)) Answer(true);
            else if (GUI.Button(new Rect(r.x + r.width / 2f + 10, y, ButtonWidth, ButtonHeight), "No (N)", button)) Answer(false);
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkPrompt.Draw", e);
        }
    }

    private static void Answer(bool yes)
    {
        Action<bool> done = answer;
        Close();
        if (done == null) return;
        try
        {
            done(yes);
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkPrompt.Answer", e);
        }
    }

    private static void Styles()
    {
        if (box != null) return;
        box = new GUIStyle(GUI.skin.box);
        box.normal.background = Texture2D.whiteTexture;
        title = new GUIStyle(GUI.skin.label);
        title.fontSize = 20;
        title.fontStyle = FontStyle.Bold;
        title.normal.textColor = new Color(0.93f, 0.88f, 0.76f);
        text = new GUIStyle(GUI.skin.label);
        text.fontSize = 15;
        text.wordWrap = true;
        text.normal.textColor = new Color(0.93f, 0.88f, 0.76f);
        button = new GUIStyle(GUI.skin.button);
        button.fontSize = 16;
    }
}
