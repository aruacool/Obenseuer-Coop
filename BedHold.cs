using System;
using UnityEngine;

// Co-op beds work like Minecraft: choosing Sleep at a bed lays you down awake instead of asleep. Your controls are
// held and a box shows who is still up, with a button (or F8) to get out of bed. As soon as every player in the world
// is lying down, every game starts its real sleep at once and the shared clock runs fast until someone wakes.
// Whoever does not want to wait can sleep alone: about a minute of real time, rested after it, no time skipped.
// Alone in the lobby, the bed works as in the single-player game.
internal static class BedHold
{
    private static bool holding;
    private static int hours;
    private static bool alarm;
    private static GameObject holder;
    private static GameController heldOn;
    private static float heldAt;

    public static bool Holding
    {
        get { return holding; }
    }

    // The game counts the chosen time in seconds; -1 is until rested.
    public static float Hours
    {
        get { return hours < 0 ? -1f : hours / 3600f; }
    }

    public static bool Alarm
    {
        get { return alarm; }
    }

    public static float HeldFor
    {
        get { return holding ? Time.unscaledTime - heldAt : 0f; }
    }

    // The host saw every player lying down.
    public static void Go()
    {
        if (holding) Release();
    }

    private static bool Coop
    {
        get { return WorldHooks.Timing && Session.IsInLobby && (Session.IsGuest || !BedVote.NoRemotePlayers); }
    }

    // Prefix of WaitingUI.StartSleep, the bed's Sleep button. Its time is -1 for "until rested".
    public static bool SleepPrefix(WaitingUI __instance, GameObject setAlarm)
    {
        try
        {
            if (!Coop || __instance == null || holding) return true;
            BedVote.EnterVoluntary();
            hours = __instance.CurrentSleepSetTime;
            alarm = hours >= 0 && setAlarm != null && setAlarm.activeInHierarchy;
            holding = true;
            heldAt = Time.unscaledTime;
            __instance.CloseTimeSetUI();
            Hold();
            CoopLog.Log.Info("bed lying down awake, waiting for the others (" + (hours < 0 ? "until rested" : Hours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " h") + " chosen" + (alarm ? ", alarm" : "") + ")");
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("BedHold.SleepPrefix", e);
            holding = false;
            return true;
        }
    }

    public static void Tick()
    {
        try
        {
            if (!holding) return;
            bool dead = Death.instance != null && Death.instance.dead;
            if (!Coop || dead || SaveController.Loading || !Session.LocalInWorld)
            {
                Cancel(dead ? "died" : "left the world or the lobby", false);
                return;
            }
            if (Input.GetKeyDown(KeyCode.F8) && Time.unscaledTime - heldAt > 0.2f)
            {
                Cancel("got out of bed", true);
                return;
            }
            Hold();
        }
        catch (Exception e)
        {
            CoopLog.Once("BedHold.Tick", e);
        }
    }

    // The overlay's button.
    public static void GetUp()
    {
        if (holding) Cancel("got out of bed", true);
    }

    // The overlay's other button.
    public static void SleepAlone()
    {
        if (!holding) return;
        int chosen = hours;
        Cancel("chose to sleep alone", true);
        if (Solo.SleepAlone(chosen)) return;
        CoopNotice.Show("bed|alone", "You cannot sleep right now", 4f);
    }

    public static void Reset()
    {
        holding = false;
        Unhold();
    }

    private static void Release()
    {
        holding = false;
        Unhold();
        WaitingController controller = WaitingController.instance;
        if (controller == null) return;
        PlayerStats stats = PlayerStats.instance;
        if (alarm && stats != null && stats.tiredness != null) stats.tiredness.lastAlarmTime = hours;
        CoopLog.Log.Info("bed everyone is lying down, falling asleep (" + (hours < 0 ? "until rested" : Hours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " h") + ")");
        controller.Sleep(hours);
    }

    private static void Cancel(string why, bool leave)
    {
        holding = false;
        Unhold();
        CoopLog.Log.Info("bed " + why + " before everyone was in bed");
        BedVote.LeaveVoluntary();
    }

    private static void Hold()
    {
        GameController game = GameController.instance;
        if (game == null) return;
        if (heldOn != game)
        {
            if (holder == null)
            {
                holder = new GameObject("CoopBedHold");
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            heldOn = game;
            game.ControlsDisabled(holder, true);
        }
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible) game.ChangeCursorStatus(CursorLockMode.None, true);
    }

    private static void Unhold()
    {
        GameController game = heldOn;
        heldOn = null;
        try
        {
            if (game == null || holder == null || GameController.instance != game) return;
            game.ControlsEnabled(holder);
            bool menu = PauseMenu.instance != null && PauseMenu.instance.PauseIsActive();
            if (!menu && !SharedPause.Active) game.ChangeCursorStatus(CursorLockMode.Locked, false);
        }
        catch (Exception e)
        {
            CoopLog.Once("BedHold.Unhold", e);
        }
    }
}
