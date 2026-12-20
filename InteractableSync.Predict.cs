using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// A guest's press on a plain button or lantern runs on its own game at once, then the area authority's answer
// confirms, corrects or undoes it (PredictionBook holds the rules). The authority side is unchanged: it still runs the
// press from the IREQ and pushes the resulting state.
internal static partial class InteractableSync
{
    // A Button presses a frame after Interact, or after its press delay: its predicted state is read this long after.
    private const float CaptureAfter = 0.25f;
    private const float MaxPressDelay = 2f;

    private static readonly string[] Predicted = { "Button", "Lantern" };
    private static readonly PredictionBook predictions = new PredictionBook();
    private static readonly Dictionary<string, float> captureAt = new Dictionary<string, float>();
    private static readonly Dictionary<string, Settled> lateRollbacks = new Dictionary<string, Settled>();
    private static bool predictFieldsRead;
    private static FieldInfo pressDelayOnField;
    private static FieldInfo pressDelayField;
    private static FieldInfo pressedOutputsField;
    private static FieldInfo unpressedOutputsField;
    private static FieldInfo useOldField;
    private static FieldInfo pressedCmdField;
    private static FieldInfo unpressedCmdField;
    private static FieldInfo cmdTargetField;
    private static FieldInfo candleInsertedField;
    private static FieldInfo candleBurntOutField;

    private static bool Predictable(Interactable target, string key)
    {
        if (target == null || key == null || key == pendingKey || !Of(target, Predicted)) return false;
        if (SaveData.Busy || SaveController.Loading) return false;
        string why = PredictRefusal(target);
        if (why == null) return true;
        CoopLog.Log.Debug("interact.predict", "the press on " + key + " waits for the host: " + why);
        return false;
    }

    // True when the press ran here and the IREQ went out; false leaves it to the waiting path.
    private static bool PredictPress(Interactable target, string key, ulong authority)
    {
        float now = Time.unscaledTime;
        float was;
        if (askedAt.TryGetValue(key, out was) && now - was < RequestGap) return true;
        string snapshot = Capture(target, key);
        if (snapshot == null) return false;
        reentry++;
        try
        {
            target.Interact();
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.PredictPress", e);
        }
        finally
        {
            reentry--;
        }
        bool late = buttonType != null && buttonType.IsInstanceOfType(target);
        predictions.Open(key, snapshot, late ? null : Capture(target, key), now);
        if (late) captureAt[key] = now + CaptureAfter + PressDelayOf(target);
        askedAt[key] = now;
        Session.Send(authority, Channel, GameRefs.AreaId + "|IREQ|" + key + "|" + target.GetType().Name, true);
        return true;
    }

    internal static void AuthorityChanged()
    {
        try
        {
            RollBack(predictions.RollBackAll(), "The scene changed hands, the press was undone");
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.AuthorityChanged", e);
        }
    }

    private static void PredictOk(string key)
    {
        predictions.OnOk(key, Time.unscaledTime);
    }

    // The authority's state for this key arrived (and was applied by Receive): it settles the prediction.
    private static void PredictState(string key)
    {
        if (predictions.OnState(key) == PredictionOutcome.Corrected) Note(key, PredictionOutcome.Corrected);
        captureAt.Remove(key);
        lateRollbacks.Remove(key);
    }

    // True when the reject was for a predicted press (rolled back here); the caller shows the reason.
    private static bool PredictReject(string key)
    {
        Settled done;
        if (predictions.OnReject(key, out done) != PredictionOutcome.RolledBack) return false;
        RollBack(new List<Settled> { done }, null);
        return true;
    }

    private static void PredictTick(float now)
    {
        if (captureAt.Count != 0)
        {
            foreach (KeyValuePair<string, float> pair in new Dictionary<string, float>(captureAt))
            {
                if (now < pair.Value) continue;
                captureAt.Remove(pair.Key);
                Interactable target = Find(pair.Key);
                string state = target == null ? null : Capture(target, pair.Key);
                Settled late;
                if (lateRollbacks.TryGetValue(pair.Key, out late))
                {
                    lateRollbacks.Remove(pair.Key);
                    late.Predicted = state;
                    if (Restore(late)) CoopNotice.Show("interact|undo", "The press was undone", 3f);
                }
                else predictions.SetPredicted(pair.Key, state);
            }
        }
        List<Settled> done = predictions.Tick(now);
        if (done.Count == 0) return;
        List<Settled> undo = null;
        for (int i = 0; i < done.Count; i++)
        {
            if (done[i].Outcome == PredictionOutcome.Confirmed)
            {
                Note(done[i].Key, PredictionOutcome.Confirmed);
                continue;
            }
            if (undo == null) undo = new List<Settled>();
            undo.Add(done[i]);
        }
        if (undo != null) RollBack(undo, "The host did not answer, the press was undone");
    }

    private static void PredictClear()
    {
        predictions.Clear();
        captureAt.Clear();
        lateRollbacks.Clear();
    }

    // One notice per batch, only when something was put back.
    private static void RollBack(List<Settled> done, string notice)
    {
        bool undone = false;
        for (int i = 0; i < done.Count; i++)
        {
            Settled s = done[i];
            if (s == null) continue;
            Note(s.Key, PredictionOutcome.RolledBack);
            // The press has not happened yet on this game (a Button's delay): put it back once it has.
            if (s.Predicted == null && captureAt.ContainsKey(s.Key))
            {
                lateRollbacks[s.Key] = s;
                continue;
            }
            if (Restore(s)) undone = true;
        }
        if (undone && notice != null) CoopNotice.Show("interact|undo", notice, 3f);
    }

    private static bool Restore(Settled s)
    {
        Interactable target = Find(s.Key);
        if (target == null || s.Snapshot == null) return false;
        string current = Capture(target, s.Key);
        if (current == s.Snapshot || !PredictionBook.ShouldRestore(current, s.Predicted)) return false;
        if (SaveData.Busy || !Apply(target, s.Key, s.Snapshot))
        {
            unapplied[s.Key] = s.Snapshot;
            unappliedUntil[s.Key] = Time.unscaledTime + RetryWindow;
        }
        return true;
    }

    private static void Note(string key, PredictionOutcome outcome)
    {
        string line = "predicted press on " + key + ": " + outcome;
        if (outcome == PredictionOutcome.RolledBack) CoopLog.Log.Info("coop: " + line);
        else CoopLog.Log.Debug("interact.predict", line);
    }

    // Why this press must wait for the host, or null. Only presses whose effects stay on this game's copy of the
    // look and sound are run here first: a talk, a door, an old-style command or any call outside RelayAllow would
    // also go through its own sync on top of the host's run of the same press.
    private static string PredictRefusal(Interactable target)
    {
        ReadPredictFields();
        if (buttonType != null && buttonType.IsInstanceOfType(target))
        {
            if (pressDelayOnField == null || pressDelayField == null || pressedOutputsField == null || unpressedOutputsField == null || useOldField == null || pressedCmdField == null || unpressedCmdField == null || cmdTargetField == null) return "a Button field could not be read";
            if (PressDelayOf(target) > MaxPressDelay) return "a long press delay";
            if (true.Equals(useOldField.GetValue(target)) || !string.IsNullOrEmpty(pressedCmdField.GetValue(target) as string) || !string.IsNullOrEmpty(unpressedCmdField.GetValue(target) as string) || (cmdTargetField.GetValue(target) as UnityEngine.Object) != null) return "an old-style command";
            string why = PredictBlocker(pressedOutputsField.GetValue(target) as System.Collections.IEnumerable);
            if (why == null) why = PredictBlocker(unpressedOutputsField.GetValue(target) as System.Collections.IEnumerable);
            return why;
        }
        if (lanternType != null && lanternType.IsInstanceOfType(target))
        {
            if (candleInsertedField == null || candleBurntOutField == null) return "a Lantern field could not be read";
            string why = PredictRelayBlocker(candleInsertedField.GetValue(target) as UnityEngine.Object);
            if (why == null) why = PredictRelayBlocker(candleBurntOutField.GetValue(target) as UnityEngine.Object);
            return why;
        }
        return "not a button or lantern";
    }

    private static float PressDelayOf(Interactable target)
    {
        ReadPredictFields();
        if (pressDelayOnField == null || pressDelayField == null || buttonType == null || !buttonType.IsInstanceOfType(target)) return 0f;
        try
        {
            if (!true.Equals(pressDelayOnField.GetValue(target))) return 0f;
            object value = pressDelayField.GetValue(target);
            return value is float ? Mathf.Max(0f, (float)value) : MaxPressDelay + 1f;
        }
        catch (Exception e)
        {
            CoopLog.Once("InteractableSync.pressDelay", e);
            return MaxPressDelay + 1f;
        }
    }

    private static void ReadPredictFields()
    {
        if (predictFieldsRead) return;
        predictFieldsRead = true;
        pressDelayOnField = Field(buttonType, "Button", "pressdelayOn");
        pressDelayField = Field(buttonType, "Button", "pressDelay");
        pressedOutputsField = Field(buttonType, "Button", "OnPressed");
        unpressedOutputsField = Field(buttonType, "Button", "OnUnpressed");
        useOldField = Field(buttonType, "Button", "useOld");
        pressedCmdField = Field(buttonType, "Button", "OnPressedCmd");
        unpressedCmdField = Field(buttonType, "Button", "OnUnpressedCmd");
        cmdTargetField = Field(buttonType, "Button", "CmdTargetObject");
        candleInsertedField = Field(lanternType, "Lantern", "onCandleInserted");
        candleBurntOutField = Field(lanternType, "Lantern", "onCandleBurntOut");
    }
}
