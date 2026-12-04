using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using CharacterInfo = PixelCrushers.DialogueSystem.CharacterInfo;

// A watcher's copy of the starter's talk. No conversation runs here: the lines and answers are drawn straight on
// the game's own subtitle and menu panels, so they type out with the NPC's voice, and nothing in the talk's
// scripts (quests, items, money) runs on this player's game.
internal static class GroupTalkMirror
{
    private const float SilenceSeconds = GroupTalkHost.SilenceSeconds;
    private static readonly MethodInfo SetSalsa = AccessTools.Method(typeof(DialogueController), "SetSalsaAudio");
    private static readonly Type SalsaType = AccessTools.TypeByName("CrazyMinnow.SALSA.Salsa");
    private static int id;
    private static string npcKey;
    private static string starterName;
    private static InteractableTalk npc;
    private static float lastHeard;
    private static string pickedText;
    private static Subtitle lastLine;
    private static List<string> lastAnswers;

    public static bool Active
    {
        get { return id != 0; }
    }

    public static void Open(int groupId, string key, string starter)
    {
        try
        {
            if (Active) Close("a new group talk started");
            id = groupId;
            npcKey = key;
            starterName = starter;
            lastHeard = Time.unscaledTime;
            pickedText = null;
            lastLine = null;
            lastAnswers = null;
            npc = FindNpc(key);
            DialogueController dc = DialogueController.instance;
            if (dc != null)
            {
                dc.OnDialogueOpen();
                if (npc != null)
                {
                    dc.SetCharacterSound(npc.GetCharacterSound);
                    Salsa(dc, npc);
                }
            }
            StandardDialogueUI ui = Ui();
            if (ui != null) ui.Open();
            CoopLog.Log.Info("coop: group talk " + groupId + " mirror opened" + (npc == null ? " (the NPC is not here, no voice)" : " on " + npc.name));
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.Open", e);
        }
    }

    public static void Line(GroupTalkMsg m)
    {
        if (!Active) return;
        lastHeard = Time.unscaledTime;
        bool player = m.Npc.Length == 0;
        if (player && pickedText != null && pickedText == m.Text)
        {
            pickedText = null;
            return;
        }
        pickedText = null;
        Show(m.Speaker, m.Text, player);
    }

    public static void Menu(GroupTalkMsg m)
    {
        if (!Active) return;
        lastHeard = Time.unscaledTime;
        lastAnswers = m.Answers;
        try
        {
            StandardDialogueUI ui = Ui();
            StandardUIMenuPanel panel = ui == null || ui.conversationUIElements == null ? null : ui.conversationUIElements.defaultMenuPanel;
            if (panel == null) throw new InvalidOperationException("no menu panel");
            Response[] responses = new Response[m.Answers.Count];
            for (int i = 0; i < responses.Length; i++)
            {
                responses[i] = new Response(Text(m.Answers[i]), Entry(), m.Enabled[i]);
            }
            panel.ShowResponses(lastLine ?? Build("", "", true), responses, ui.transform);
            panel.MakeButtonsNonclickable();
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.Menu", e);
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < m.Answers.Count; i++) b.Append(i + 1).Append(") ").Append(m.Answers[i]).Append("  ");
            Show(starterName + " is choosing", b.ToString(), true);
        }
    }

    public static void Pick(GroupTalkMsg m)
    {
        if (!Active) return;
        lastHeard = Time.unscaledTime;
        HideMenu();
        if (lastAnswers == null || m.Index >= lastAnswers.Count) return;
        pickedText = lastAnswers[m.Index];
        Show(starterName, pickedText, true);
    }

    public static void Tick()
    {
        if (Active && Time.unscaledTime - lastHeard > SilenceSeconds) Close("nothing was heard for " + (int)SilenceSeconds + "s");
    }

    public static void Close(string why)
    {
        if (!Active) return;
        int was = id;
        id = 0;
        npc = null;
        lastLine = null;
        lastAnswers = null;
        try
        {
            HideMenu();
            StandardDialogueUI ui = Ui();
            if (ui != null && !DialogueManager.isConversationActive) ui.Close();
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.CloseUi", e);
        }
        try
        {
            DialogueController dc = DialogueController.instance;
            if (dc != null && !DialogueManager.isConversationActive) dc.OnDialogueClosed();
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.Close", e);
        }
        CoopLog.Log.Info("coop: group talk " + was + " mirror closed: " + why);
    }

    private static void Show(string speaker, string text, bool player)
    {
        try
        {
            StandardDialogueUI ui = Ui();
            if (ui == null || ui.conversationUIElements == null) return;
            StandardUISubtitlePanel panel = player ? ui.conversationUIElements.defaultPCSubtitlePanel : ui.conversationUIElements.defaultNPCSubtitlePanel;
            if (panel == null) panel = ui.conversationUIElements.defaultNPCSubtitlePanel;
            if (panel == null) return;
            if (!player) HideMenu();
            Subtitle line = Build(speaker, text, player);
            if (!player) lastLine = line;
            panel.ShowSubtitle(line);
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.Show", e);
        }
    }

    private static Subtitle Build(string speaker, string text, bool player)
    {
        Transform npcTransform = npc == null ? null : npc.transform;
        Transform me = GameRefs.LocalPlayer;
        CharacterInfo speakerInfo = new CharacterInfo(-1, speaker, player ? me : npcTransform, player ? CharacterType.PC : CharacterType.NPC, null);
        speakerInfo.Name = speaker;
        CharacterInfo listenerInfo = new CharacterInfo(-1, "", player ? npcTransform : me, player ? CharacterType.NPC : CharacterType.PC, null);
        return new Subtitle(speakerInfo, listenerInfo, Text(text), "", "", Entry());
    }

    private static FormattedText Text(string text)
    {
        DialogueDatabase db = DialogueManager.masterDatabase;
        return FormattedText.Parse(text ?? "", db == null ? null : db.emphasisSettings);
    }

    private static DialogueEntry Entry()
    {
        DialogueEntry entry = new DialogueEntry();
        entry.id = -1;
        entry.conversationID = -1;
        entry.fields = new List<Field>();
        return entry;
    }

    private static void HideMenu()
    {
        try
        {
            StandardDialogueUI ui = Ui();
            StandardUIMenuPanel panel = ui == null || ui.conversationUIElements == null ? null : ui.conversationUIElements.defaultMenuPanel;
            if (panel != null) panel.HideResponses();
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.HideMenu", e);
        }
    }

    private static StandardDialogueUI Ui()
    {
        return DialogueManager.dialogueUI as StandardDialogueUI;
    }

    private static InteractableTalk FindNpc(string key)
    {
        List<InteractableTalk> all = InteractableTalk.interactableTalks;
        if (all == null || string.IsNullOrEmpty(key)) return null;
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] != null && TalkWire.NpcKey(all[i]) == key) return all[i];
        }
        return null;
    }

    private static void Salsa(DialogueController dc, InteractableTalk talk)
    {
        if (SetSalsa == null || SalsaType == null) return;
        Component salsa = talk.GetComponentInChildren(SalsaType);
        if (salsa != null) SetSalsa.Invoke(dc, new object[] { salsa });
    }
}
