using System;
using ObenseuerCore;
using UnityEngine;

internal static partial class WorldShip
{
    private const float SceneSettle = 6f;
    private static float hostLoadAt = -1000f;
    private static bool deferring;
    private static readonly System.Reflection.FieldInfo SaveBlockers = HarmonyLib.AccessTools.Field(typeof(PauseMenu), "saveDisabledList");

    public static bool Deferred
    {
        get { return deferring; }
    }

    private static void OnHostLevelLoaded()
    {
        hostLoadAt = Time.unscaledTime;
    }

    // Whether the world can be saved and sent right now, and if not why: null when it can. These are the co-op mod's own
    // rules. The framework asks whether the PLAYER may save, which the game forbids while they talk, sleep, wait, play
    // cards or have anything open, and the others could not change area or join for as long as that took. None of it is
    // about the world: a save only needs the game to be up, in an area, and not already loading or saving. What such a
    // moment does to the host's own body is kept out of the save (SaveLocks). Three short things still wait, as a save would
    // keep them half done: a dead host, an arrest and a camera scene. A difficulty that forbids saves is respected.
    public static string SaveRefusal()
    {
        SaveController saver = SaveController.instance;
        if (saver == null || !saver.gameObject.activeInHierarchy || PlayerIdentity.identity == null || GameController.instance == null || SavingUI.instance == null || DestructibleList.instance == null) return "the host's game is still starting";
        LoadingScreen screen = LoadingScreen.instance;
        if (SaveController.Loading || (screen != null && (screen.Fading || !screen.LevelLoadDone))) return "the host is loading a save";
        if (Changelevel.changeLevelDelayActive) return "the host is changing area";
        if (SaveData.Busy || Time.realtimeSinceStartup < InFlight()) return "the host's game is still busy saving";
        string folder = SaveSlots.CurrentFolder();
        if (string.IsNullOrEmpty(folder) || !System.IO.Directory.Exists(folder)) return "the host's world has no save yet";
        if (Session.LocalSavesDisabled()) return "the host's difficulty has saving turned off";
        if (Death.instance != null && Death.instance.dead) return "the host is dead";
        if ((Crime.instance != null && Crime.instance.ArrestInProgress) || (WaitingController.instance != null && WaitingController.instance.waitingType == WaitingController.Type.Arrest)) return "the host is being arrested";
        return Holds<EventCamera>() ? "a scene is playing on the host's screen" : null;
    }

    // The framework's own note that a save has begun: kept, so that its saves and this one never overlap.
    private static readonly System.Reflection.FieldInfo InFlightUntil = HarmonyLib.AccessTools.Field(typeof(SaveSlots), "inFlightUntil");

    private static float InFlight()
    {
        return InFlightUntil == null ? 0f : (float)InFlightUntil.GetValue(null);
    }

    // Whether something of this kind has greyed out the Save button in the pause menu.
    private static bool Holds<T>() where T : Component
    {
        PauseMenu pause = PauseMenu.instance;
        System.Collections.Generic.List<GameObject> blockers = pause == null || SaveBlockers == null ? null : SaveBlockers.GetValue(pause) as System.Collections.Generic.List<GameObject>;
        if (blockers == null) return false;
        for (int i = 0; i < blockers.Count; i++)
        {
            if (blockers[i] != null && blockers[i].GetComponent<T>() != null) return true;
        }
        return false;
    }

    internal static bool AtCards
    {
        get { return Holds<CardGameTable>(); }
    }

    private static bool SaveNow()
    {
        if (SaveRefusal() != null) return false;
        try
        {
            SaveController.Autosave(SaveController.instance);
            if (InFlightUntil != null) InFlightUntil.SetValue(null, Time.realtimeSinceStartup + 10f);
        }
        catch (Exception e)
        {
            CoopLog.Once("WorldShip.SaveNow", e);
            return false;
        }
        WaitingController w = WaitingController.instance;
        string doing = DialogueController.instance != null && DialogueController.instance.DialogueActive ? "in a conversation"
            : w != null && w.waitingType != WaitingController.Type.None ? w.waitingType.ToString() : AtCards ? "playing cards" : null;
        if (doing != null) CoopLog.Log.Info("coop: the host is " + doing + ", the world is saved for the guest anyway");
        return true;
    }

    private const float ReadyEvery = 0.25f;
    private static float readyCheckedAt = -1000f;
    private static string readyReason = "";
    private static bool readyKnown;

    // Why this game cannot save and ship its world at this moment, "" when it can. The check looks for the save folder,
    // so it is made at most four times a second. Logs each change once.
    public static string NotReadyReason(bool inWorld)
    {
        float now = Time.unscaledTime;
        if (readyKnown && now - readyCheckedAt < ReadyEvery) return readyReason;
        readyCheckedAt = now;
        string reason;
        try
        {
            reason = HostReadyRule.Reason(inWorld, inWorld ? SaveRefusal() : null);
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
        return SaveRefusal();
    }
}
