using System;
using UnityEngine;

// A pause for everyone, from the ESC menu. While it is on, every game in the lobby runs at speed 0, the controls are
// held and the cursor is free, and every player sees who paused and a button that resumes for everyone. The host owns
// the state (PauseWire). A game that is loading is not frozen until its load is done, and the host does not freeze
// while it is shipping its world to a joining player; both catch up as soon as they can.
internal static class SharedPause
{
    private const string Channel = "world";
    private static bool active;
    private static string byName = "";
    private static float heardAt;
    private static float nextBeat;
    private static bool frozen;
    private static GameObject holder;
    private static GameController heldOn;

    public static bool Active
    {
        get { return active; }
    }

    public static string By
    {
        get { return byName; }
    }

    // The ESC menu button and the overlay's resume button.
    public static void Toggle()
    {
        try
        {
            if (!Session.IsInLobby) return;
            bool want = !active;
            if (Session.IsHost)
            {
                HostSet(want, Session.DisplayName(Session.Me));
                return;
            }
            Session.Send(Session.HostId, Channel, PauseWire.Request(want), true);
            CoopLog.Log.Info("pause asked the host to " + (want ? "pause" : "resume") + " for everyone");
        }
        catch (Exception e)
        {
            CoopLog.Once("SharedPause.Toggle", e);
        }
    }

    public static bool Handle(ulong sender, string text)
    {
        try
        {
            bool on;
            if (text.StartsWith(PauseWire.Req, StringComparison.Ordinal))
            {
                if (!Session.IsHost || !Session.Peers.Contains(sender) || !PauseWire.ParseRequest(text, out on)) return true;
                HostSet(on, Session.DisplayName(sender));
                return true;
            }
            if (text.StartsWith(PauseWire.State, StringComparison.Ordinal))
            {
                string name;
                if (!Session.IsGuest || sender != Session.HostId || !PauseWire.ParseState(text, out on, out name)) return true;
                heardAt = Time.unscaledTime;
                Set(on, name);
                return true;
            }
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("SharedPause.Handle", e);
            return true;
        }
    }

    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (!Session.IsInLobby)
            {
                if (active) Set(false, byName);
                Thaw();
                return;
            }
            if (active && Session.IsGuest && PauseWire.Stale(heardAt, now))
            {
                CoopLog.Log.Info("pause: no word from the host for " + PauseWire.StaleSeconds + " s, resuming here");
                Set(false, byName);
            }
            if (active && Session.IsHost && now >= nextBeat)
            {
                nextBeat = now + PauseWire.HeartbeatSeconds;
                Session.SendAll(Channel, PauseWire.Announce(true, byName), true);
            }
            if (active && CanFreeze()) Freeze();
            else Thaw();
        }
        catch (Exception e)
        {
            CoopLog.Once("SharedPause.Tick", e);
        }
    }

    public static void Reset()
    {
        active = false;
        byName = "";
        Thaw();
    }

    private static void HostSet(bool on, string name)
    {
        if (on == active) return;
        Set(on, name);
        nextBeat = Time.unscaledTime + PauseWire.HeartbeatSeconds;
        Session.SendAll(Channel, PauseWire.Announce(on, name), true);
    }

    private static void Set(bool on, string name)
    {
        if (on == active)
        {
            if (on) byName = PauseWire.Clean(name);
            return;
        }
        active = on;
        byName = PauseWire.Clean(name);
        if (on) heardAt = Time.unscaledTime;
        CoopLog.Log.Info("pause " + (on ? "on" : "off") + " for everyone (" + byName + ")");
        Session.SetNotice(on ? "Paused by " + byName : "Resumed by " + byName);
        if (!on) Thaw();
    }

    private static bool CanFreeze()
    {
        if (SaveController.Loading || GameRefs.LocalPlayer == null || !Session.LocalInWorld) return false;
        if (Session.IsHost && WorldShip.Busy) return false;
        return true;
    }

    private static void Freeze()
    {
        if (Time.timeScale != 0f) Time.timeScale = 0f;
        GameController game = GameController.instance;
        if (game == null) return;
        if (heldOn != game)
        {
            if (holder == null)
            {
                holder = new GameObject("CoopSharedPause");
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }
            heldOn = game;
            game.ControlsDisabled(holder, true);
        }
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible) game.ChangeCursorStatus(CursorLockMode.None, true);
        frozen = true;
    }

    private static void Thaw()
    {
        if (!frozen) return;
        frozen = false;
        bool menu = PauseMenu.instance != null && PauseMenu.instance.PauseIsActive();
        if (Time.timeScale == 0f && !(menu && !Session.IsInLobby)) Time.timeScale = 1f;
        GameController game = heldOn;
        heldOn = null;
        try
        {
            if (game == null || holder == null || GameController.instance != game) return;
            game.ControlsEnabled(holder);
            if (!menu) game.ChangeCursorStatus(CursorLockMode.Locked, false);
        }
        catch (Exception e)
        {
            CoopLog.Once("SharedPause.Thaw", e);
        }
    }
}
