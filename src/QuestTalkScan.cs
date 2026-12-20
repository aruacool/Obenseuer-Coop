using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;
using Outputs;
using PixelCrushers.DialogueSystem;
using UnityEngine;
using UnityEngine.Events;

// Works out, before a talk opens, whether the conversation can start a quest the group doesn't have yet or move an
// active one forward. It follows the conversation's Relay_ calls (and each entry's own onExecute event) through the
// relays' UnityEvent targets to the EditTask components they would fire.
internal static class QuestTalkScan
{
    private const float CacheSeconds = 5f;
    private const int MaxHops = 4;
    private const int MaxTargets = 64;
    private static readonly Regex RelayCall = new Regex(@"Relay_([A-Za-z0-9_]+)", RegexOptions.Compiled);
    private static readonly FieldInfo TriggerField = AccessTools.Field(typeof(InteractableTalk), "conversationTrigger");
    private static readonly FieldInfo RelaysField = AccessTools.Field(typeof(InteractableTalk), "dialogueRelays");
    private static readonly FieldInfo EditTaskTask = AccessTools.Field(typeof(EditTask), "task");
    private static readonly FieldInfo EditTaskObjective = AccessTools.Field(typeof(EditTask), "objective");
    private static readonly FieldInfo EditTaskStatus = AccessTools.Field(typeof(EditTask), "taskStatus");
    private static readonly FieldInfo EditTaskCreate = AccessTools.Field(typeof(EditTask), "createNewTask");
    private static readonly Dictionary<string, Cached> cache = new Dictionary<string, Cached>();

    private sealed class Cached
    {
        public bool Yes;
        public string Title;
        public float At;
    }

    private sealed class Walk
    {
        public int Targets;
        public string Why;
        public readonly HashSet<int> Seen = new HashSet<int>();
    }

    public static string SelfCheck()
    {
        if (TriggerField == null) return "InteractableTalk.conversationTrigger was not found";
        if (!typeof(ConversationTrigger).IsAssignableFrom(TriggerField.FieldType)) return "unexpected conversation trigger type: " + TriggerField.FieldType;
        if (RelaysField == null) return "InteractableTalk.dialogueRelays was not found";
        if (EditTaskTask == null || EditTaskObjective == null || EditTaskStatus == null || EditTaskCreate == null) return "an EditTask field was not found";
        return "quest talk scan ok";
    }

    public static void Reset()
    {
        cache.Clear();
    }

    public static bool IsQuestTalk(InteractableTalk talk, out string title, string dialogue = null)
    {
        title = "";
        if (talk == null) return false;
        try
        {
            title = TitleOf(talk, dialogue);
            if (string.IsNullOrEmpty(title)) return false;
            string key = talk.GetInstanceID() + "|" + title;
            float now = Time.unscaledTime;
            Cached hit;
            if (cache.TryGetValue(key, out hit) && now - hit.At < CacheSeconds) return hit.Yes;
            string why;
            bool yes = Scan(talk, title, out why);
            if (cache.Count > 128) cache.Clear();
            Cached entry = new Cached();
            entry.Yes = yes;
            entry.Title = title;
            entry.At = now;
            cache[key] = entry;
            CoopLog.Log.Info("coop: quest talk scan " + talk.name + " / " + title + ": " + (yes ? "yes" : "no") + " (" + why + ")");
            return yes;
        }
        catch (Exception e)
        {
            CoopLog.Once("QuestTalkScan.IsQuestTalk", e);
            return false;
        }
    }

    private static string TitleOf(InteractableTalk talk, string dialogue)
    {
        if (!string.IsNullOrEmpty(dialogue)) return dialogue;
        if (TriggerField == null) return null;
        ConversationTrigger trigger = TriggerField.GetValue(talk) as ConversationTrigger;
        if (trigger == null) return null;
        return trigger.conversation;
    }

    private static bool Scan(InteractableTalk talk, string title, out string why)
    {
        why = "no quest step found";
        DialogueDatabase db = DialogueManager.masterDatabase;
        if (db == null)
        {
            why = "no dialogue database";
            return false;
        }
        Conversation conversation = db.GetConversation(title);
        if (conversation == null || conversation.dialogueEntries == null)
        {
            why = "conversation not found";
            return false;
        }
        HashSet<string> relayNames = new HashSet<string>();
        Walk walk = new Walk();
        for (int i = 0; i < conversation.dialogueEntries.Count; i++)
        {
            DialogueEntry entry = conversation.dialogueEntries[i];
            if (entry == null) continue;
            Collect(entry.userScript, relayNames);
            Collect(entry.conditionsString, relayNames);
            Collect(SequenceOf(entry), relayNames);
            if (entry.onExecute != null && Event(entry.onExecute, 0, walk))
            {
                why = walk.Why;
                return true;
            }
        }
        if (relayNames.Count == 0)
        {
            why = "the conversation calls no relays";
            return false;
        }
        foreach (string name in relayNames)
        {
            RelayDialogue relay = FindRelay(talk, name);
            if (relay == null) continue;
            if (Outputs(relay.outputs, 0, walk))
            {
                why = "Relay_" + name + ": " + walk.Why;
                return true;
            }
        }
        why = relayNames.Count + " relays, none reach an open quest";
        return false;
    }

    private static string SequenceOf(DialogueEntry entry)
    {
        try
        {
            return entry.Sequence;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void Collect(string text, HashSet<string> names)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (Match m in RelayCall.Matches(text)) names.Add(m.Groups[1].Value);
    }

    private static RelayDialogue FindRelay(InteractableTalk talk, string name)
    {
        RelayDialogue[] own = RelaysField == null ? null : RelaysField.GetValue(talk) as RelayDialogue[];
        if (own != null)
        {
            for (int i = 0; i < own.Length; i++)
            {
                if (own[i] != null && own[i].relayName == name) return own[i];
            }
        }
        RelayDialogue[] all = UnityEngine.Object.FindObjectsByType<RelayDialogue>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].relayName == name) return all[i];
        }
        return null;
    }

    private static bool Outputs(output[] outputs, int depth, Walk walk)
    {
        if (outputs == null || depth > MaxHops) return false;
        for (int i = 0; i < outputs.Length; i++)
        {
            if (outputs[i] == null || outputs[i].OnTrigger == null) continue;
            if (Event(outputs[i].OnTrigger, depth, walk)) return true;
        }
        return false;
    }

    private static bool Event(UnityEventBase ev, int depth, Walk walk)
    {
        int count = ev.GetPersistentEventCount();
        for (int i = 0; i < count; i++)
        {
            if (++walk.Targets > MaxTargets) return false;
            UnityEngine.Object target = ev.GetPersistentTarget(i);
            if (target == null) continue;
            if (!walk.Seen.Add(target.GetInstanceID())) continue;
            if (Target(target, depth, walk)) return true;
        }
        return false;
    }

    private static bool Target(UnityEngine.Object target, int depth, Walk walk)
    {
        EditTask edit = target as EditTask;
        if (edit != null) return Edit(edit, depth, walk);
        Relay relay = target as Relay;
        if (relay != null) return Outputs(relay.outputs, depth + 1, walk);
        RelayDialogue dialogueRelay = target as RelayDialogue;
        if (dialogueRelay != null) return Outputs(dialogueRelay.outputs, depth + 1, walk);
        GameObject go = target as GameObject;
        if (go == null)
        {
            Component component = target as Component;
            if (component != null) go = component.gameObject;
        }
        if (go == null || depth + 1 > MaxHops) return false;
        EditTask[] edits = go.GetComponents<EditTask>();
        for (int i = 0; i < edits.Length; i++)
        {
            if (walk.Seen.Add(edits[i].GetInstanceID()) && Edit(edits[i], depth + 1, walk)) return true;
        }
        Relay[] relays = go.GetComponents<Relay>();
        for (int i = 0; i < relays.Length; i++)
        {
            if (walk.Seen.Add(relays[i].GetInstanceID()) && Outputs(relays[i].outputs, depth + 1, walk)) return true;
        }
        return false;
    }

    private static bool Edit(EditTask edit, int depth, Walk walk)
    {
        TaskInfo task = EditTaskTask.GetValue(edit) as TaskInfo;
        if (task == null)
        {
            TaskObjective objective = EditTaskObjective.GetValue(edit) as TaskObjective;
            if (objective != null) task = objective.task;
        }
        if (task != null)
        {
            TaskStatusInfo held = Held(task);
            bool known = held != null;
            bool active = known && held.status == CurrentTaskStatus.Active;
            bool done = known && (held.status == CurrentTaskStatus.Finished || held.status == CurrentTaskStatus.Failed || held.status == CurrentTaskStatus.Abandoned);
            bool create = (bool)EditTaskCreate.GetValue(edit);
            bool setsActive = (CurrentTaskStatus)EditTaskStatus.GetValue(edit) == CurrentTaskStatus.Active;
            if (QuestTalkRules.Counts(known, active, done, create, setsActive))
            {
                walk.Why = "quest " + task.title + (active ? " (active)" : " (start)");
                return true;
            }
        }
        return edit.onTriggered != null && depth + 1 <= MaxHops && walk.Seen.Add(edit.onTriggered.GetInstanceID()) && Outputs(edit.onTriggered.outputs, depth + 1, walk);
    }

    private static TaskStatusInfo Held(TaskInfo task)
    {
        TaskController ctl = TaskController.instance;
        if (ctl == null || ctl.allTasks == null) return null;
        for (int i = 0; i < ctl.allTasks.Count; i++)
        {
            TaskStatusInfo status = ctl.allTasks[i];
            if (status == null || status.task == null) continue;
            if (status.task == task || status.task.Compare(task)) return status;
        }
        return null;
    }
}
