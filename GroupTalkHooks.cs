using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using PixelCrushers.DialogueSystem;

// The starter's side of the mirror: what the dialogue box shows is sent to the host, which passes it to the
// watchers. The watcher's side: its own dialogue input is switched off while it watches.
internal static class GroupTalkHooks
{
    private static bool installed;
    private static Response[] lastMenu;

    public static bool Ready { get; private set; }

    public static bool Install()
    {
        if (installed) return Ready;
        installed = true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".grouptalk");
        int ok = 0;
        ok += Patch(harmony, AccessTools.Method(typeof(StandardDialogueUI), "ShowSubtitle", new[] { typeof(Subtitle) }), null, "SubtitlePostfix");
        ok += Patch(harmony, AccessTools.Method(typeof(StandardDialogueUI), "ShowResponses", new[] { typeof(Subtitle), typeof(Response[]), typeof(float) }), null, "ResponsesPostfix");
        ok += Patch(harmony, AccessTools.Method(typeof(StandardDialogueUI), "OnClick", new[] { typeof(object) }), "ClickPrefix", null);
        ok += Patch(harmony, AccessTools.Method(typeof(DialogueController), "CheckDialogueStatus"), "WatchingPrefix", null);
        ok += Patch(harmony, AccessTools.Method(typeof(DialogueController), "ContinueButton"), "WatchingBoolPrefix", null);
        ok += Patch(harmony, AccessTools.Method(typeof(DialogueController), "ResponseButtons"), "WatchingBoolPrefix", null);
        Ready = ok == 6;
        CoopLog.Log.Info("coop: group talk hooks installed on " + ok + " of 6 targets");
        return Ready;
    }

    public static void SubtitlePostfix(Subtitle subtitle)
    {
        try
        {
            if (!GroupTalkClient.Capturing || subtitle == null || subtitle.formattedText == null) return;
            string text = subtitle.formattedText.text;
            if (string.IsNullOrEmpty(text)) return;
            CharacterInfo speaker = subtitle.speakerInfo;
            bool player = speaker != null && speaker.isPlayer;
            string name = speaker == null ? "" : speaker.Name;
            GroupTalkClient.Send(GroupTalkWire.Line(GroupTalkClient.LiveId, GroupTalkClient.NextSeq(), name, player ? "" : GroupTalkClient.LiveNpc, text));
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkHooks.Subtitle", e);
        }
    }

    public static void ResponsesPostfix(Response[] responses)
    {
        try
        {
            if (!GroupTalkClient.Capturing || responses == null) return;
            lastMenu = responses;
            List<string> answers = new List<string>();
            List<bool> enabled = new List<bool>();
            for (int i = 0; i < responses.Length; i++)
            {
                Response r = responses[i];
                answers.Add(r == null || r.formattedText == null ? "" : r.formattedText.text);
                enabled.Add(r != null && r.enabled);
            }
            GroupTalkClient.Send(GroupTalkWire.Menu(GroupTalkClient.LiveId, GroupTalkClient.NextSeq(), answers, enabled));
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkHooks.Responses", e);
        }
    }

    // A prefix: StandardDialogueUI.OnClick hands the response on and the next line can be shown before a postfix runs.
    public static void ClickPrefix(object data)
    {
        try
        {
            if (!GroupTalkClient.Capturing || lastMenu == null) return;
            int index = Array.IndexOf(lastMenu, data as Response);
            lastMenu = null;
            if (index < 0) return;
            GroupTalkClient.Send(GroupTalkWire.Pick(GroupTalkClient.LiveId, GroupTalkClient.NextSeq(), index));
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkHooks.Click", e);
        }
    }

    public static bool WatchingPrefix()
    {
        return !GroupTalkMirror.Active;
    }

    public static bool WatchingBoolPrefix(ref bool __result)
    {
        if (!GroupTalkMirror.Active) return true;
        __result = false;
        return false;
    }

    private static int Patch(Harmony harmony, MethodBase original, string prefix, string postfix)
    {
        if (original == null)
        {
            CoopLog.Log.Info("coop: group talk hook target missing: " + (prefix ?? postfix));
            return 0;
        }
        try
        {
            harmony.Patch(original,
                prefix: prefix == null ? null : new HarmonyMethod(typeof(GroupTalkHooks), prefix),
                postfix: postfix == null ? null : new HarmonyMethod(typeof(GroupTalkHooks), postfix));
            return 1;
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkHooks.Patch." + original.Name, e);
            return 0;
        }
    }
}
