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

    // Why the host's game will not save right now, in words a player can act on (the same checks the framework's
    // SaveSlots.SaveNow makes). Null when nothing specific was found.
    public static string SaveRefusal()
    {
        try
        {
            if (DialogueController.instance != null && DialogueController.instance.DialogueActive) return "the host is in a conversation";
            if (WaitingController.instance != null && WaitingController.instance.waitingType != WaitingController.Type.None) return "the host is waiting or sleeping";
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
            reason = HostReadyRule.Reason(inWorld, SaveController.Loading, Changelevel.changeLevelDelayActive, inWorld ? SaveRefusal() : null, !inWorld || SaveSlots.CanSaveNow);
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
        if (!SaveSlots.CanSaveNow) return "the game is not ready to save yet, a load, a wait, a death or a dialogue is still running";
        return null;
    }
}
