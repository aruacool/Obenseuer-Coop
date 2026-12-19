using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

// A non-modal invite. Leave gameplay, cursor lock and keyboard focus with the game.
internal static class GroupTalkPrompt
{
    private static int showingId;
    private static Action<bool> answer;
    private static float deadline;
    private static CoopMenu menu;
    private static TMP_Text timer;
    private static RectTransform progress;
    private static int seconds;
    // A watch offer floats over the talker (GroupTalkBubble); a quest vote stays a card, everyone must answer it.
    private static bool bubble;
    private const float Width = 500f;
    private const float Height = 174f;

    public static bool Showing(int id)
    {
        return showingId != 0 && showingId == id;
    }

    public static void Show(int id, ulong starter, string player, string npc, bool vote, Action<bool> onAnswer)
    {
        if (Showing(id)) return;
        if (showingId != 0) Answer(false);
        showingId = id;
        answer = onAnswer;
        deadline = Time.unscaledTime + GroupTalkHost.AnswerSeconds;
        bubble = !vote && starter != 0UL && Puppet.AnimOf(starter) != null;
        if (bubble)
        {
            GroupTalkBubble.Show(starter, Clean(player), Clean(npc));
            CoopLog.Log.Info("coop: group talk " + id + " offered over " + Clean(player) + "'s head");
            return;
        }
        try
        {
            menu = new CoopMenu("Co-op dialogue invite",Width,Height,invite:true);
            progress = menu.Progress(Width,3);
            menu.Text(vote ? "QUEST VOTE" : "WATCH CONVERSATION",18,12,380,30,21,CoopMenu.Amber);
            timer = menu.Text("",408,12,74,30,17,CoopMenu.Muted);
            timer.alignment = TextAlignmentOptions.Right;
            menu.Text(Clean(player),18,45,196,29,19,Color.white);
            menu.Text(vote ? "asks to talk to" : "talks to",214,45,100,29,14,CoopMenu.Muted).alignment = TextAlignmentOptions.Center;
            menu.Text(Clean(npc),318,45,164,29,19,Color.white).alignment = TextAlignmentOptions.Right;
            menu.Text(vote ? "Everyone must agree to start." : "Joining is optional. The speaker chooses replies.",
                18,77,464,29,16,CoopMenu.Muted);
            var accept = menu.Action(vote ? "Join (Y)" : "Watch (Y)",18,116,226,42,() => { if (Showing(id)) Answer(true); });
            var decline = menu.Action("Decline (N)",256,116,226,42,() => { if (Showing(id)) Answer(false); });
            accept.navigation = decline.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            seconds = -1;
            UpdateTimer(GroupTalkHost.AnswerSeconds);
            CoopLog.Log.Info("coop: group talk " + id + " asking this player");
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkPrompt.Show",e);
            Answer(false);
        }
    }

    private static string Clean(string name)
    {
        return string.IsNullOrWhiteSpace(name) ? "Someone" : name.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ').Trim();
    }

    private static void UpdateTimer(float left)
    {
        progress.sizeDelta = new Vector2(Width * Mathf.Clamp01(left / GroupTalkHost.AnswerSeconds),3);
        int remaining = Mathf.CeilToInt(left);
        if (seconds == remaining) return;
        seconds = remaining;
        timer.text = seconds + "s";
    }

    public static void Close()
    {
        GroupTalkBubble.Hide();
        bubble = false;
        showingId = 0;
        answer = null;
        if (menu != null) menu.Remove();
        menu = null;
        timer = null;
        progress = null;
    }

    private static bool Typing()
    {
        if (CoopChat.Typing || BodyPicker.IsOpen) return true;
        GameObject selected = EventSystem.current == null ? null : EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        var tmp = selected.GetComponentInParent<TMP_InputField>();
        if (tmp != null && tmp.isFocused) return true;
        var legacy = selected.GetComponentInParent<UnityEngine.UI.InputField>();
        return legacy != null && legacy.isFocused;
    }

    public static void Tick()
    {
        if (showingId == 0) return;
        float left = deadline - Time.unscaledTime;
        if (bubble)
        {
            if (left <= 0)
            {
                Answer(false);
                return;
            }
            GroupTalkBubble.Place(left);
            // Only an offer that can be seen takes the keys.
            if (!GroupTalkBubble.Visible || Typing()) return;
            if (Input.GetKeyDown(KeyCode.Y)) Answer(true);
            else if (Input.GetKeyDown(KeyCode.N)) Answer(false);
            return;
        }
        if (left <= 0 || menu == null || !menu.Alive)
        {
            Answer(false);
            return;
        }
        menu.Fit();
        UpdateTimer(left);
        if (Typing()) return;
        if (Input.GetKeyDown(KeyCode.Y)) Answer(true);
        else if (Input.GetKeyDown(KeyCode.N)) Answer(false);
    }

    private static void Answer(bool yes)
    {
        Action<bool> done = answer;
        Close();
        if (done == null) return;
        try { done(yes && Time.unscaledTime < deadline); }
        catch (Exception e) { CoopLog.Once("GroupTalkPrompt.Answer",e); }
    }
}
