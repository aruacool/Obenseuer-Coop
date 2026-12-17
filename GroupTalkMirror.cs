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
    // The answer picked last, small and in its own colour under whatever comes next.
    private static TextMeshProUGUI saidTag;
    private static string said;
    private static string saidNext;
    private static bool answersUp;
    private static readonly Color SaidColour = new Color(0.56f, 0.78f, 0.86f);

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
            said = null;
            saidNext = null;
            answersUp = false;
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
        if (player) saidNext = m.Text;
        else Remember();
        Show(m.Speaker, m.Text, player);
        ShowSaid(false);
    }

    // What the starter said last moves down once something new takes its place.
    private static void Remember()
    {
        if (saidNext == null) return;
        said = saidNext;
        saidNext = null;
    }

    public static void Menu(GroupTalkMsg m)
    {
        if (!Active || Hold(m)) return;
        lastAnswers = m.Answers;
        Remember();
        try
        {
            StandardDialogueUI ui = Ui();
            HideLine(ui);
            StandardUIMenuPanel panel = ui == null || ui.conversationUIElements == null ? null : ui.conversationUIElements.defaultMenuPanel;
            if (panel == null) throw new InvalidOperationException("no menu panel");
            Response[] responses = new Response[m.Answers.Count];
            for (int i = 0; i < responses.Length; i++)
            {
                responses[i] = new Response(Text(m.Answers[i]), Entry(), m.Enabled[i]);
            }
            panel.ShowResponses(lastLine ?? Build("", "", true), responses, ui.transform);
            panel.MakeButtonsNonclickable();
            answersUp = true;
            ShowSaid(true);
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
        saidNext = pickedText;
        said = null;
        Show(starterName, pickedText, true);
        ShowSaid(false);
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
        if (!Active || !begun) return;
        try
        {
            if (answersUp)
            {
                StandardDialogueUI ui = Ui();
                StandardUIMenuPanel menu = ui == null || ui.conversationUIElements == null ? null : ui.conversationUIElements.defaultMenuPanel;
                // The list can appear a moment later, once the line has closed.
                if (menu != null) menu.MakeButtonsNonclickable();
            }
            if (shownPanel == null || shownText == null) return;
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
            RectTransform from = line.rectTransform;
            nameTag = Tag("CoopTalkStarter", box.mainPanel.transform, line, CoopMenu.Amber, TextAlignmentOptions.BottomLeft);
            Place(nameTag, from.rect.width * 0.35f, 14f, -from.rect.width / 2f, from.anchoredPosition.y + from.rect.height + 1f);
            nameTag.text = starterName;
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.ShowName", e);
        }
    }

    private static TextMeshProUGUI Tag(string name, Transform parent, TextMeshProUGUI like, Color colour, TextAlignmentOptions align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tag = go.AddComponent<TextMeshProUGUI>();
        tag.font = like.font;
        tag.fontSize = Mathf.Max(8f, like.fontSize * 0.7f);
        tag.color = colour;
        tag.richText = false;
        tag.raycastTarget = false;
        tag.alignment = align;
        tag.textWrappingMode = TextWrappingModes.NoWrap;
        tag.overflowMode = TextOverflowModes.Ellipsis;
        return tag;
    }

    // From the bottom middle of the dialogue box, like the game's own line and answers.
    private static void Place(TextMeshProUGUI tag, float width, float height, float x, float y)
    {
        RectTransform rect = tag.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0f, 0f);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, y);
    }

    // Under the answers there is room for two lines, under a spoken line for one.
    private static void ShowSaid(bool answers)
    {
        try
        {
            if (string.IsNullOrEmpty(said))
            {
                if (saidTag != null) saidTag.gameObject.SetActive(false);
                return;
            }
            StandardDialogueUI ui = Ui();
            StandardUIDialogueControls box = ui == null ? null : ui.conversationUIElements;
            StandardUISubtitlePanel panel = box == null ? null : box.defaultNPCSubtitlePanel;
            TextMeshProUGUI line = panel == null || panel.subtitleText == null ? null : panel.subtitleText.textMeshProUGUI;
            if (line == null || box.mainPanel == null) return;
            if (saidTag == null) saidTag = Tag("CoopTalkSaid", box.mainPanel.transform, line, SaidColour, TextAlignmentOptions.TopLeft);
            RectTransform from = line.rectTransform;
            float top = from.anchoredPosition.y;
            if (answers)
            {
                RectTransform list = box.defaultMenuPanel == null ? null : box.defaultMenuPanel.transform as RectTransform;
                if (list != null) top = Mathf.Max(top, list.anchoredPosition.y);
            }
            float room = Mathf.Max(saidTag.fontSize * 1.3f, top - 2f);
            saidTag.textWrappingMode = answers ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            Place(saidTag, from.rect.width, room, -from.rect.width / 2f, top - room);
            saidTag.text = (string.IsNullOrEmpty(starterName) ? "" : starterName + ": ") + UITools.StripRPGMakerCodes(Text(said).text);
            saidTag.transform.SetAsLastSibling();
            saidTag.gameObject.SetActive(true);
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkMirror.ShowSaid", e);
        }
    }

    // The game closes the spoken line before it opens the answers; without this both were drawn over each other.
    private static void HideLine(StandardDialogueUI ui)
    {
        shownPanel = null;
        shownText = null;
        StandardUISubtitlePanel panel = ui == null || ui.conversationUIElements == null ? null : ui.conversationUIElements.defaultNPCSubtitlePanel;
        if (panel != null && panel.isOpen) panel.HideSubtitle(lastLine);
    }

    private static void HideName()
    {
        if (saidTag != null) UnityEngine.Object.Destroy(saidTag.gameObject);
        saidTag = null;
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
        answersUp = false;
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

    internal static InteractableTalk FindNpc(string key)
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
