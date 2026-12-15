using System;
using ObenseuerCore;
using UnityEngine;

internal static partial class WorldShip
{
    private const float SceneSettle = 6f;
    private static float hostLoadAt = -1000f;
    private static bool deferring;

    public static bool Deferred
    {
        get { return deferring; }
    }

    private static void OnHostLevelLoaded()
    {
        hostLoadAt = Time.unscaledTime;
    }

    // The framework refuses every save while this player sleeps or waits, as the single-player game never saves then. In
    // co-op that kept the others from changing area until the host was up again, and the game's own save has no such
    // limit: nothing about the rest is in a save. Only an arrest still counts. The type is put back before anything
    // else runs.
    private static bool PastRest(Func<bool> ask)
    {
        WaitingController w = WaitingController.instance;
        if (w == null || !HostReadyRule.RestAllowsSave((int)w.waitingType)) return ask();
        WaitingController.Type was = w.waitingType;
        w.waitingType = WaitingController.Type.None;
        try { return ask(); }
        finally { w.waitingType = was; }
    }

    private static bool CanSave()
    {
        return PastRest(() => SaveSlots.CanSaveNow);
    }

    private static bool SaveNow()
    {
        WaitingController w = WaitingController.instance;
        bool resting = w != null && w.waitingType != WaitingController.Type.None;
        bool ok = PastRest(SaveSlots.SaveNow);
        if (ok && resting) CoopLog.Log.Info("coop: the host is " + w.waitingType + ", the world is saved for the guest anyway");
        return ok;
    }

    // Why the host's game will not save right now, in words a player can act on (the same checks the framework's
    // SaveSlots.SaveNow makes). Null when nothing specific was found.
    public static string SaveRefusal()
    {
        try
        {
            if (DialogueController.instance != null && DialogueController.instance.DialogueActive) return "the host is in a conversation";
            if (WaitingController.instance != null && WaitingController.instance.waitingType == WaitingController.Type.Arrest) return "the host is being arrested";
            if (Death.instance != null && Death.instance.dead) return "the host is dead";
            if (Crime.instance != null && Crime.instance.ArrestInProgress) return "the host is being arrested";
            if (SleepEventController.instance != null && SleepEventController.instance.eventInProgress) return "the host is in a sleep event";
            if (Changelevel.changeLevelDelayActive || SaveController.Loading) return "the host is changing area";
            PauseMenu pause = PauseMenu.instance;
            if (pause != null && Time.timeScale == 0f && !pause.PauseIsActive()) return "the host's game is frozen outside the pause menu";
            if (pause != null && pause.saveMenuButton != null)
            {
                UnityEngine.UI.Button button = pause.saveMenuButton.GetComponent<UnityEngine.UI.Button>();
                if (button != null && !button.interactable) return "the host's game does not allow saving right now (its Save button is greyed out)";
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("WorldShip.SaveRefusal", e);
        }
        return null;
    }

    private const float ReadyEvery = 0.25f;
    private static float readyCheckedAt = -1000f;
    private static string readyReason = "";
    private static bool readyKnown;

    // Why this game cannot save and ship its world at this moment, "" when it can. The framework's own check reads
    // the file system, so it is made at most four times a second. Logs each change once.
    public static string NotReadyReason(bool inWorld)
    {
        float now = Time.unscaledTime;
        if (readyKnown && now - readyCheckedAt < ReadyEvery) return readyReason;
        readyCheckedAt = now;
        string reason;
        try
        {
            reason = HostReadyRule.Reason(inWorld, SaveController.Loading, Changelevel.changeLevelDelayActive, inWorld ? SaveRefusal() : null, !inWorld || CanSave());
        }
        catch (Exception e)
        {
            CoopLog.Once("WorldShip.NotReadyReason", e);
            reason = "the readiness check failed";
        }
        if (!readyKnown || reason != readyReason)
        {
            CoopLog.Log.Info(reason.Length == 0 ? "coop: the host's world is ready to ship to a guest" : "coop: the host's world is not ready to ship: " + reason);
        }
        readyKnown = true;
        readyReason = reason;
        return reason;
    }

    public static void ForgetReady()
    {
        readyKnown = false;
    }

    public static string PendingSaveReason()
    {
        if (SaveController.Loading) return "the host is still loading a scene";
        if (SaveData.Busy) return "the game is still busy saving or loading";
        if (string.IsNullOrEmpty(GameRefs.AreaId)) return "the host is not in a world yet";
        if (Time.unscaledTime - hostLoadAt < SceneSettle) return "the host changed scene " + (int)(Time.unscaledTime - hostLoadAt) + " s ago";
        if (!CanSave()) return "the game is not ready to save yet, a load, an arrest, a death or a dialogue is still running";
        return null;
    }
}
