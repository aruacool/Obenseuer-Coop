using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using PixelCrushers.DialogueSystem;
using TMPro;
using UnityEngine;
using CharacterInfo = PixelCrushers.DialogueSystem.CharacterInfo;

// A watcher's copy of the starter's talk. No conversation runs here: the lines and answers are drawn straight on
// the game's own subtitle and menu panels with the NPC's voice, and nothing in the talk's scripts (quests, items,
// money) runs on this player's game. A line is readable at once: the typewriter only drives the voice here, because
// the starter can skip ahead and a watcher cannot. No talk of this player's own runs at the same time.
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
    private const float OwnTalkClose = 0.35f;
    private const int AllCharacters = 99999;
    private static bool begun;
    private static float beginAt;
    private static readonly List<GroupTalkMsg> waiting = new List<GroupTalkMsg>();
    private static StandardUISubtitlePanel shownPanel;
    private static string shownText;
    private static TextMeshProUGUI nameTag;

    public static bool Active
    {
        get { return id != 0; }
    }

    public static void Open(int groupId, string key, string starter)
    {
        try
        {
            if (Active) Close("a new group talk started");
            bool own = EndOwnTalk();
            id = groupId;
            npcKey = key;
            starterName = starter;
            lastHeard = Time.unscaledTime;
            pickedText = null;
            lastLine = null;
            lastAnswers = null;
            shownPanel = null;
            shownText = null;
            waiting.Clear();
            begun = false;
            // The box of this player's own talk needs a moment to close before the shared one opens in it.
            beginAt = lastHeard + (own ? OwnTalkClose : 0f);
            if (!own) Begin();
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.Open", e);
        }
    }

    private static bool EndOwnTalk()
    {
        DialogueController dc = DialogueController.instance;
        bool own = DialogueManager.isConversationActive;
        if (own)
        {
            CoopLog.Log.Info("coop: this player's own talk is closed, the shared one takes its place");
            DialogueManager.StopAllConversations();
        }
        if (own && dc != null && dc.DialogueActive) dc.OnDialogueClosed();
        return own;
    }

    private static void Begin()
    {
        begun = true;
        npc = FindNpc(npcKey);
        DialogueController dc = DialogueController.instance;
        if (dc != null)
        {
            // Closing a talk runs this callback. Left over from this player's last own talk, it would run that NPC's
            // "talk ended" scripts again when the shared talk closes.
            dc.onDialogueClosed = delegate { };
            dc.OnDialogueOpen();
            if (npc != null)
            {
                dc.SetCharacterSound(npc.GetCharacterSound);
                Salsa(dc, npc);
            }
        }
        StandardDialogueUI ui = Ui();
        if (ui != null) ui.Open();
        WatchLook.At(npc);
        ShowName(ui);
        CoopLog.Log.Info("coop: group talk " + id + " mirror opened" + (npc == null ? " (the NPC is not here, no voice)" : " on " + npc.name));
        List<GroupTalkMsg> early = new List<GroupTalkMsg>(waiting);
        waiting.Clear();
        for (int i = 0; i < early.Count; i++)
        {
            if (early[i].Kind == "GTLINE") Line(early[i]);
            else if (early[i].Kind == "GTMENU") Menu(early[i]);
            else Pick(early[i]);
        }
    }

    private static bool Hold(GroupTalkMsg m)
    {
        lastHeard = Time.unscaledTime;
        if (begun) return false;
        waiting.Add(m);
        return true;
    }

    public static void Line(GroupTalkMsg m)
    {
        if (!Active || Hold(m)) return;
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
        if (!Active || Hold(m)) return;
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
        if (!Active || Hold(m)) return;
        HideMenu();
        if (lastAnswers == null || m.Index >= lastAnswers.Count) return;
        pickedText = lastAnswers[m.Index];
        Show(starterName, pickedText, true);
    }

    public static void Tick()
    {
        WatchLook.Tick();
        if (!Active) return;
        float now = Time.unscaledTime;
        if (now - lastHeard > SilenceSeconds)
        {
            Close("nothing was heard for " + (int)SilenceSeconds + "s");
            return;
        }
        if (!begun)
        {
            if (now < beginAt) return;
            try
            {
                Begin();
            }
            catch (Exception e)
            {
                CoopLog.Once("GroupTalkMirror.Begin", e);
            }
            return;
        }
        // A scripted scene of this player's own game (never an NPC's talk, those are held) goes first.
        if (DialogueManager.isConversationActive)
        {
            Close("a talk of this player's own started");
            return;
        }
        // The game drops this flag a moment after any talk closes, also when the shared one has opened since.
        DialogueController dc = DialogueController.instance;
        if (dc != null && !dc.DialogueActive) dc.DialogueActive = true;
    }

    // After the typewriter's step of this frame, before the text is drawn: the whole line shows, the voice goes on.
    public static void LateTick()
    {
        if (!Active || !begun || shownPanel == null || shownText == null) return;
        try
        {
            TextMeshProUGUI text = shownPanel.subtitleText == null ? null : shownPanel.subtitleText.textMeshProUGUI;
            if (text == null) return;
            if (string.IsNullOrEmpty(text.text)) text.text = shownText;
            if (text.maxVisibleCharacters < AllCharacters) text.maxVisibleCharacters = AllCharacters;
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.LateTick", e);
        }
    }

    // Who started the talk, small, above the top left corner of the lines.
    private static void ShowName(StandardDialogueUI ui)
    {
        try
        {
            HideName();
            StandardUIDialogueControls box = ui == null ? null : ui.conversationUIElements;
            StandardUISubtitlePanel panel = box == null ? null : box.defaultNPCSubtitlePanel;
            TextMeshProUGUI line = panel == null || panel.subtitleText == null ? null : panel.subtitleText.textMeshProUGUI;
            if (line == null || box.mainPanel == null || string.IsNullOrEmpty(starterName)) return;
            GameObject go = new GameObject("CoopTalkStarter", typeof(RectTransform));
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(box.mainPanel.transform, false);
            RectTransform from = line.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.sizeDelta = new Vector2(from.rect.width * 0.35f, 14f);
            rect.anchoredPosition = new Vector2(-from.rect.width / 2f, from.anchoredPosition.y + from.rect.height + 1f);
            nameTag = go.AddComponent<TextMeshProUGUI>();
            nameTag.font = line.font;
            nameTag.fontSize = Mathf.Max(8f, line.fontSize * 0.7f);
            nameTag.color = CoopMenu.Amber;
            nameTag.richText = false;
            nameTag.raycastTarget = false;
            nameTag.alignment = TextAlignmentOptions.BottomLeft;
            nameTag.textWrappingMode = TextWrappingModes.NoWrap;
            nameTag.overflowMode = TextOverflowModes.Ellipsis;
            nameTag.text = starterName;
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.ShowName", e);
        }
    }

    private static void HideName()
    {
        if (nameTag != null) UnityEngine.Object.Destroy(nameTag.gameObject);
        nameTag = null;
    }

    public static void Close(string why)
    {
        if (!Active) return;
        int was = id;
        bool opened = begun;
        id = 0;
        begun = false;
        waiting.Clear();
        shownPanel = null;
        shownText = null;
        HideName();
        npc = null;
        lastLine = null;
        lastAnswers = null;
        try
        {
            if (opened) HideMenu();
            StandardDialogueUI ui = Ui();
            if (opened && ui != null && !DialogueManager.isConversationActive) ui.Close();
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.CloseUi", e);
        }
        try
        {
            DialogueController dc = DialogueController.instance;
            if (opened && dc != null && !DialogueManager.isConversationActive)
            {
                dc.OnDialogueClosed();
                WatchLook.Restore();
            }
            else WatchLook.At(null);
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
            shownPanel = panel;
            shownText = UITools.StripRPGMakerCodes(UITools.GetUIFormattedText(line.formattedText));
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
