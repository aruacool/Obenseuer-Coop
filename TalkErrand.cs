using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;

// A doorbell, doorphone or call button that starts a talk. The area's authority presses shared buttons for everyone, so
// the talk opened on its screen, and whoever rang could only watch. What a button sets off is followed before it is
// pressed; a talk found there is handed back to the player who pressed, who then starts it as if they had spoken to the
// person themselves. The talk may start a moment later (buttons and relays can wait), and the authority may be busy.
internal static class TalkErrand
{
    private const float Margin = 4f;
    private const float LineSeconds = 60f;
    private const int MaxDepth = 6;
    private const int MaxCalls = 64;
    private static readonly string[] Starts = { "Interact", "StartDialogue", "ForseStartDialogue" };
    private static readonly string[] Presses = { "Press", "Use", "Trigger", "Interact" };

    internal struct Found
    {
        public InteractableTalk Talk;
        public float Delay;
    }

    private sealed class Errand
    {
        public InteractableTalk Talk;
        public ulong For;
        public float Until;
    }

    private static readonly List<Errand> errands = new List<Errand>();
    // The conversation a button asked for by name, until this player's own talk opens.
    private static InteractableTalk lineTalk;
    private static string line;
    private static float lineUntil;

    internal static bool StartsTalk(object callee, string method)
    {
        return callee is InteractableTalk && Array.IndexOf(Starts, method) >= 0;
    }

    // Before the authority presses something for a guest.
    internal static void Expect(Interactable target, ulong who)
    {
        try
        {
            float now = Time.unscaledTime;
            errands.RemoveAll(e => now > e.Until);
            foreach (Found f in Follow(target))
            {
                InteractableTalk talk = f.Talk;
                errands.RemoveAll(e => e.Talk == talk);
                errands.Add(new Errand { Talk = talk, For = who, Until = now + f.Delay + Margin });
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("TalkErrand.Expect", e);
        }
    }

    // True when this talk is someone else's: they were told to start it, and it must not open here.
    internal static bool Take(InteractableTalk talk, string dialogue)
    {
        if (errands.Count == 0 || talk == null) return false;
        try
        {
            for (int i = 0; i < errands.Count; i++)
            {
                Errand e = errands[i];
                if (e.Talk != talk) continue;
                errands.RemoveAt(i);
                string key = TalkWire.NpcKey(talk);
                if (Time.unscaledTime > e.Until || key == null || !Session.Peers.Contains(e.For)) return false;
                string text = "ITALK|" + key + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(dialogue ?? ""));
                if (!Session.Send(e.For, InteractableSync.Channel, text, true)) return false;
                CoopLog.Log.Info("coop: " + Session.DisplayName(e.For) + " rang for " + talk.name + ", the talk is theirs");
                return true;
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("TalkErrand.Take", e);
        }
        return false;
    }

    // The authority says the button this player pressed starts a talk.
    internal static void Arrived(string key, string b64)
    {
        InteractableTalk talk = GroupTalkMirror.FindNpc(key);
        if (talk == null)
        {
            CoopLog.Log.Info("coop: a button started a talk, but the person is not on this map: " + key);
            return;
        }
        line = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
        lineTalk = line.Length > 0 ? talk : null;
        lineUntil = Time.unscaledTime + LineSeconds;
        CoopLog.Log.Info("coop: you rang for " + talk.name + ", starting the talk");
        talk.Interact();
    }

    // Interact starts a person's usual talk; a button may have asked for another one.
    internal static void Line(InteractableTalk talk, ref string dialogue)
    {
        if (lineTalk == null || talk != lineTalk || !string.IsNullOrEmpty(dialogue)) return;
        if (Time.unscaledTime <= lineUntil) dialogue = line;
        lineTalk = null;
    }

    internal static void Reset()
    {
        errands.Clear();
        lineTalk = null;
    }

    // Every talk this object's outputs lead to, and how long that can take.
    internal static List<Found> Follow(object target)
    {
        List<Found> found = new List<Found>();
        int budget = MaxCalls;
        Walk(target, 0f, 0, new HashSet<object>(), found, ref budget);
        return found;
    }

    private static void Walk(object from, float delay, int depth, HashSet<object> seen, List<Found> found, ref int budget)
    {
        if (from == null || depth > MaxDepth || !seen.Add(from)) return;
        FieldInfo wait = AccessTools.Field(from.GetType(), "pressDelay");
        if (wait != null && wait.FieldType == typeof(float)) delay += Math.Max(0f, (float)wait.GetValue(from));
        for (Type t = from.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
        {
            foreach (FieldInfo field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType == typeof(Outputs.output[])) Fired((Outputs.output[])field.GetValue(from), delay, depth, seen, found, ref budget);
                else if (from is InteractableRelay && typeof(Relay).IsAssignableFrom(field.FieldType)) Walk(field.GetValue(from), delay, depth + 1, seen, found, ref budget);
            }
        }
    }

    private static void Fired(Outputs.output[] outputs, float delay, int depth, HashSet<object> seen, List<Found> found, ref int budget)
    {
        if (outputs == null) return;
        foreach (Outputs.output o in outputs)
        {
            if (o == null) continue;
            UnityEventBase calls = o.OnTrigger;
            float at = delay + Math.Max(0f, o.delay);
            for (int i = 0; calls != null && i < calls.GetPersistentEventCount(); i++)
            {
                if (--budget < 0) return;
                object callee = calls.GetPersistentTarget(i);
                string method = calls.GetPersistentMethodName(i);
                if (callee == null || string.IsNullOrEmpty(method)) continue;
                if (StartsTalk(callee, method)) found.Add(new Found { Talk = (InteractableTalk)callee, Delay = at });
                else if ((callee is Relay && method == "triggerOutputs") || (callee is Button && Array.IndexOf(Presses, method) >= 0)) Walk(callee, at, depth + 1, seen, found, ref budget);
            }
        }
    }
}
