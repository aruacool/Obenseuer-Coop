using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// Things a guest works through a screen of its own: selection panels, keypads and signs. The screen opens on the
// guest; the result goes where it belongs.
//   SelectionButton  elevators and doorphones: the press runs on the guest, the elevator's own sync and the guest's
//                    own talk take it from there. A panel that calls anything else stays refused.
//   Keypad           the guest enters the code, the area's authority fires the effects (IKEY) and answers (IKEYOK).
//                    A safe is unlocked on the authority and opened on the screen of the player who entered the code.
//   EditableSign     the guest types, the finished text goes to the authority (ISIGN), which keeps and shares it.
internal static partial class InteractableSync
{
    private const string KindKey = "IKEY";
    private const string KindKeyOk = "IKEYOK";
    private const string KindPanelLock = "ILOCK";
    private const string KindSign = "ISIGN";
    private const string KindNo = "INO";
    private const int MaxSign = 400;
    private const float KeyAnswerTimeout = 10f;
    private const float QuietSeconds = 1.5f;

    private static readonly Dictionary<Storage, float> quiet = new Dictionary<Storage, float>();
    private static FieldInfo keypadOpen;
    private static FieldInfo keypadSuccess;
    private static FieldInfo keypadCurrent;
    private static FieldInfo signEditing;
    private static bool panelsReady;
    private static string keyAsked;
    private static float keyAskedAt;

    private static void InstallPanels()
    {
        try
        {
            keypadOpen = AccessTools.Field(typeof(Keypad), "open");
            keypadSuccess = AccessTools.Field(typeof(Keypad), "onSuccess");
            keypadCurrent = AccessTools.Field(typeof(KeypadUI), "currentKeypad");
            signEditing = AccessTools.Field(typeof(EditableSign), "editing");
            if (keypadOpen == null || keypadSuccess == null || keypadCurrent == null || signEditing == null) throw new MissingFieldException("Keypad, KeypadUI or EditableSign");
            Harmony harmony = new Harmony(Plugin.PluginGuid + ".panel");
            PatchPanel(harmony, typeof(Keypad), "TriggerSuccess", Type.EmptyTypes, "KeySuccessPrefix", null);
            PatchPanel(harmony, typeof(Keypad), "TriggerFailure", Type.EmptyTypes, "KeyFailurePrefix", null);
            PatchPanel(harmony, typeof(Storage), "Interact", Type.EmptyTypes, "QuietStoragePrefix", null);
            PatchPanel(harmony, typeof(SelectionButton), "Lock", Type.EmptyTypes, null, "PanelLockPostfix");
            PatchPanel(harmony, typeof(EditableSign), "StopEditing", new[] { typeof(bool) }, "SignPrefix", "SignPostfix");
            panelsReady = true;
            CoopLog.Log.Info("coop: panel, keypad and sign hooks installed");
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.InstallPanels", e);
            CoopLog.Log.Error("the panel hooks did not install, guests cannot use keypads, panels and signs");
        }
    }

    private static void PatchPanel(Harmony harmony, Type type, string name, Type[] args, string prefix, string postfix)
    {
        MethodInfo original = AccessTools.Method(type, name, args);
        if (original == null) throw new MissingMethodException(type.Name, name);
        harmony.Patch(original,
            prefix: prefix == null ? null : new HarmonyMethod(typeof(InteractableSync), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(InteractableSync), postfix));
    }

    private static void ResetPanels()
    {
        quiet.Clear();
        keyAsked = null;
    }

    private static bool KeypadIsOpen(Interactable target)
    {
        return target is Keypad && keypadOpen != null && (bool)keypadOpen.GetValue(target);
    }

    // Why this player may not work the panel on its own screen, or null. An open keypad is not a screen: pressing it
    // locks it again, which the authority does like any other press.
    private static string PanelRefusal(Interactable target)
    {
        if (!panelsReady) return GuestRefusal;
        SelectionButton panel = target as SelectionButton;
        if (panel == null) return null;
        if (panel._Lock != null && panel._Lock.Locked) return "It is locked";
        string blocker = PanelBlocker(panel);
        if (blocker == null) return null;
        CoopLog.Once("InteractableSync.panel." + blocker, "coop: a selection panel was refused for a guest because it calls " + blocker);
        return GuestRefusal;
    }

    private static string PanelBlocker(SelectionButton panel)
    {
        if (panel.Options == null) return null;
        for (int i = 0; i < panel.Options.Length; i++)
        {
            SelectionButton.Option option = panel.Options[i];
            UnityEngine.Events.UnityEventBase calls = option == null || option.Out == null ? null : option.Out.OnTrigger;
            int count = calls == null ? 0 : calls.GetPersistentEventCount();
            for (int c = 0; c < count; c++)
            {
                UnityEngine.Object callee = calls.GetPersistentTarget(c);
                string method = calls.GetPersistentMethodName(c);
                if (callee == null || string.IsNullOrEmpty(method)) continue;
                string[] chain = ChainOf(callee.GetType());
                if (!RelayAllow.OwnScreenCall(chain, method)) return chain[0] + "." + method;
            }
        }
        return null;
    }

    // ---- the player at the panel

    public static bool KeySuccessPrefix(Keypad __instance)
    {
        return !SendKey(__instance, true);
    }

    public static bool KeyFailurePrefix(Keypad __instance)
    {
        return !SendKey(__instance, false);
    }

    // True when the code went to the authority and the keypad must not fire here.
    private static bool SendKey(Keypad pad, bool right)
    {
        try
        {
            if (pad == null || reentry > 0 || !Follower) return false;
            KeypadUI ui = KeypadUI.instance;
            if (ui == null || !ReferenceEquals(keypadCurrent.GetValue(ui), pad)) return false;
            string key = Key(pad);
            if (key == null) return true;
            if (right)
            {
                keyAsked = key;
                keyAskedAt = Time.unscaledTime;
                if (pad.successSound != null) pad.successSound.PlayMisc(pad.gameObject, false);
            }
            Session.Send(FreeRoam.Authority, Channel, GameRefs.AreaId + "|" + KindKey + "|" + key + "|" + (right ? "1" : "0"), true);
            CoopLog.Log.Info("coop: keypad " + key + ": " + (right ? "the right" : "a wrong") + " code was entered here, the scene host fires it");
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.SendKey", e);
            return false;
        }
    }

    private static void KeyDone(string key)
    {
        if (key != keyAsked || Time.unscaledTime - keyAskedAt > KeyAnswerTimeout) return;
        keyAsked = null;
        Keypad pad = Find(key) as Keypad;
        if (pad == null || (GameUIController.instance != null && GameUIController.instance.IsMenuVisible)) return;
        List<Storage> safes = new List<Storage>();
        SafesOf(keypadSuccess.GetValue(pad) as Relay, safes, 0);
        for (int i = 0; i < safes.Count; i++)
        {
            safes[i].Unlock();
            safes[i].Interact();
        }
    }

    // The containers a relay opens on the screen of whoever fires it.
    private static void SafesOf(Relay relay, List<Storage> into, int depth)
    {
        if (relay == null || relay.outputs == null || depth > 4) return;
        for (int i = 0; i < relay.outputs.Length; i++)
        {
            UnityEngine.Events.UnityEventBase calls = relay.outputs[i] == null ? null : relay.outputs[i].OnTrigger;
            int count = calls == null ? 0 : calls.GetPersistentEventCount();
            for (int c = 0; c < count; c++)
            {
                UnityEngine.Object callee = calls.GetPersistentTarget(c);
                string method = calls.GetPersistentMethodName(c);
                Storage safe = callee as Storage;
                if (safe != null && method == "Interact" && !into.Contains(safe)) into.Add(safe);
                Relay next = callee as Relay;
                if (next != null && method == "triggerOutputs") SafesOf(next, into, depth + 1);
            }
        }
    }

    public static void PanelLockPostfix(SelectionButton __instance)
    {
        try
        {
            if (__instance == null || reentry > 0 || !Follower) return;
            string key = Key(__instance);
            if (key != null) Session.Send(FreeRoam.Authority, Channel, GameRefs.AreaId + "|" + KindPanelLock + "|" + key, true);
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.PanelLockPostfix", e);
        }
    }

    public static void SignPrefix(EditableSign __instance, out bool __state)
    {
        __state = EditingHere(__instance);
    }

    public static void SignPostfix(EditableSign __instance, bool __state)
    {
        try
        {
            if (!__state || __instance == null || !Session.IsInLobby) return;
            string key = Key(__instance);
            if (key == null) return;
            if (FreeRoam.IAmAuthority)
            {
                PushNow(__instance, key);
                return;
            }
            if (!Follower) return;
            string text = __instance.text ?? "";
            if (text.Length > MaxSign) text = text.Substring(0, MaxSign);
            string ask = GameRefs.AreaId + "|" + KindSign + "|" + key + "|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
            if (ask.Length > MaxIncoming)
            {
                CoopNotice.Show("interact|sign", "That text is too long to share", 3f);
                return;
            }
            Session.Send(FreeRoam.Authority, Channel, ask, true);
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.SignPostfix", e);
        }
    }

    private static bool EditingHere(Interactable target)
    {
        return target is EditableSign && signEditing != null && ReferenceEquals(signEditing.GetValue(null), target);
    }

    // ---- messages. True when the message was one of the panels'.

    private static bool HandlePanel(ulong from, string here, string[] f)
    {
        bool fromAuthority = from == FreeRoam.Authority && !FreeRoam.IAmAuthority;
        if (f[1] == KindKeyOk)
        {
            if (fromAuthority) KeyDone(f[2]);
            return true;
        }
        if (f[1] == KindNo)
        {
            if (!fromAuthority || f.Length != 4) return true;
            if (f[2] == keyAsked) keyAsked = null;
            CoopNotice.Show("interact|no", f[3], 3f);
            return true;
        }
        if (f[1] != KindKey && f[1] != KindPanelLock && f[1] != KindSign) return false;
        if (!FreeRoam.IAmAuthority) return true;
        string area = Session.AreaOf(from);
        if (area != null && area != here) return true;
        FreeRoam.WatchAuthority();
        string why = null;
        if (!Admit(from)) why = "slow down";
        else if (SaveData.Busy || unapplied.Count != 0) why = "The scene is busy, try again";
        else if (Time.unscaledTime - FreeRoam.BecameAuthorityAt < HandoverGrace) why = "The scene is changing hands, try again in a moment";
        Interactable target = why == null ? Find(f[2]) : null;
        if (why == null && target == null) why = "Not found";
        if (why != null)
        {
            CoopLog.Log.Info("coop: " + f[1] + " of " + Session.DisplayName(from) + " at " + f[2] + " was refused: " + why);
            Session.Send(from, Channel, here + "|" + KindNo + "|" + f[2] + "|" + why, true);
            return true;
        }
        if (f[1] == KindKey && f.Length == 4) ServeKey(from, here, target as Keypad, f[2], f[3] == "1");
        else if (f[1] == KindPanelLock) ServePanelLock(target as SelectionButton, f[2]);
        else if (f[1] == KindSign && f.Length == 4) ServeSign(from, target as EditableSign, f[2], f[3]);
        return true;
    }

    private static void ServeKey(ulong from, string here, Keypad pad, string key, bool right)
    {
        if (pad == null) return;
        // The safe behind the keypad opens on the screen of the player who entered the code, not here.
        List<Storage> safes = new List<Storage>();
        if (right) SafesOf(keypadSuccess.GetValue(pad) as Relay, safes, 0);
        for (int i = 0; i < safes.Count; i++) quiet[safes[i]] = Time.unscaledTime + QuietSeconds;
        reentry++;
        try
        {
            if (right) pad.TriggerSuccess();
            else pad.TriggerFailure();
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.ServeKey", e);
        }
        finally
        {
            reentry--;
        }
        PushNow(pad, key);
        CoopLog.Log.Info("coop: keypad " + key + ": " + Session.DisplayName(from) + " entered " + (right ? "the right" : "a wrong") + " code");
        if (right) Session.Send(from, Channel, here + "|" + KindKeyOk + "|" + key, true);
    }

    public static bool QuietStoragePrefix(Storage __instance)
    {
        if (quiet.Count == 0 || __instance == null) return true;
        float until;
        if (!quiet.TryGetValue(__instance, out until)) return true;
        quiet.Remove(__instance);
        return Time.unscaledTime > until;
    }

    private static void ServePanelLock(SelectionButton panel, string key)
    {
        if (panel == null || panel._Lock == null) return;
        panel.Lock();
        PushNow(panel, key);
    }

    private static void ServeSign(ulong from, EditableSign sign, string key, string b64)
    {
        if (sign == null || EditingHere(sign)) return;
        string text = Decode(b64);
        if (text == null) return;
        if (text.Length > MaxSign) text = text.Substring(0, MaxSign);
        sign.text = text;
        sign.UpdateText();
        PushNow(sign, key);
        CoopLog.Log.Info("coop: " + Session.DisplayName(from) + " wrote on the sign " + key);
    }

    private static void PushNow(Interactable target, string key)
    {
        toPush[key] = target;
        pushAt[key] = Time.unscaledTime;
    }
}
