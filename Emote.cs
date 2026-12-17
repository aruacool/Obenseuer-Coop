using System;
using System.Collections.Generic;
using System.IO;
using ObenseuerCore;
using UnityEngine;

// The /twerk chat command. The dancer's figure dances on everyone's screen until they move, and the dancer's own camera
// goes to the game's third person for as long as it lasts, so they see it too.
internal static class Emote
{
    private const ulong MirrorId = 0;
    private const float Resend = 1f;
    private const float StaleAfter = 3.5f;
    // The game zooms out to 4 at most.
    private const float ViewDistance = 2.8f;
    private const float FirstPersonBelow = 0.5f;
    private const float MoveSpeed = 0.4f;
    private const float MaxDrift = 0.25f;

    private sealed class Dancer
    {
        public float StartedAt;
        public float LastSeen;
        public bool NoBody;
    }

    private static readonly Dictionary<ulong, Dancer> dancers = new Dictionary<ulong, Dancer>();
    private static readonly List<ulong> gone = new List<ulong>();
    private static EmoteClip clip;
    private static bool clipTried;
    private static bool dancing;
    private static float startedAt;
    private static float nextSend;
    private static Transform dancedAs;
    private static EmotePose own;
    private static bool viewChanged;
    private static float viewBefore;
    private static bool savingView;
    private static float viewInSave;

    private static EmoteClip Clip()
    {
        if (clipTried) return clip;
        clipTried = true;
        try
        {
            using (Stream s = typeof(Emote).Assembly.GetManifestResourceStream("twerk.emote"))
            {
                if (s == null) throw new FileNotFoundException("twerk.emote is not in the mod file");
                clip = EmoteClip.Read(s);
            }
            CoopLog.Log.Info("emote: twerk loaded, " + clip.Frames + " frames, " + clip.Length.ToString("0.0") + " s");
        }
        catch (Exception e)
        {
            CoopLog.Once("Emote.Clip", e);
        }
        return clip;
    }

    internal static bool IsDancing(ulong peer)
    {
        return dancers.ContainsKey(peer);
    }

    // /twerk: starts it, or stops it when it is already running.
    internal static void Command()
    {
        try
        {
            if (dancing)
            {
                Stop("the command");
                return;
            }
            string no = WhyNot();
            if (no != null)
            {
                CoopChat.Note(no);
                return;
            }
            dancing = true;
            startedAt = Time.unscaledTime;
            nextSend = 0f;
            dancedAs = GameRefs.LocalPlayer;
            ShowSelf();
            CoopChat.Note("You are dancing. Move or type /twerk again to stop.");
            CoopLog.Log.Info("emote: you started to twerk, " + (viewChanged ? "camera to third person" : "camera left as it is"));
        }
        catch (Exception e)
        {
            CoopLog.Once("Emote.Command", e);
        }
    }

    private static string WhyNot()
    {
        if (!Session.IsInLobby) return "You can only dance in a co-op lobby.";
        if (Clip() == null) return "The dance could not be loaded, see the co-op log.";
        if (GameRefs.LocalPlayer == null || !GameRefs.BodyReady) return "You cannot dance right now.";
        if (InteractableChair.PlayerIsSitting) return "Stand up first.";
        return Busy() ? "Stand still on the ground first." : null;
    }

    private static bool Busy()
    {
        OpenSewerCharacterController c = OpenSewerCharacterController.instance;
        if (c == null || c.movement == null) return true;
        Vector3 v = c.movement.velocity;
        if (new Vector2(v.x, v.z).magnitude > MoveSpeed || !c.isGrounded || c.isCrouching) return true;
        if ((Death.instance != null && Death.instance.dead) || InteractableChair.PlayerIsSitting) return true;
        return WaitingController.instance != null && WaitingController.instance.waitingType != WaitingController.Type.None;
    }

    private static void Stop(string why)
    {
        if (!dancing) return;
        dancing = false;
        dancedAs = null;
        if (own != null) own.End();
        own = null;
        Drop(MirrorId);
        ViewBack();
        if (Session.IsInLobby) Session.SendAll(HeldSync.Channel, EmoteWire.Stop(), true);
        CoopLog.Log.Info("emote: you stopped dancing (" + why + ")");
    }

    // The same zoom the mouse wheel does: the game itself then shows the body and keeps the camera out of walls.
    private static void ShowSelf()
    {
        viewChanged = false;
        ThirdPersonCameraCollision cam = ThirdPersonCameraCollision.instance;
        if (cam == null || cam.firstpersonOnly || cam.disableThirdPerson || cam.currentDistance >= FirstPersonBelow) return;
        viewBefore = cam.currentDistance;
        cam.currentDistance = ViewDistance;
        viewChanged = true;
    }

    private static void ViewBack()
    {
        if (!viewChanged) return;
        viewChanged = false;
        ThirdPersonCameraCollision cam = ThirdPersonCameraCollision.instance;
        if (cam != null) cam.currentDistance = viewBefore;
    }

    // The game saves the camera distance: a save made during the dance keeps the player's own.
    internal static void SaveBegin()
    {
        ThirdPersonCameraCollision cam = ThirdPersonCameraCollision.instance;
        if (!viewChanged || cam == null) return;
        viewInSave = cam.currentDistance;
        cam.currentDistance = viewBefore;
        savingView = true;
    }

    internal static void SaveEnd()
    {
        if (!savingView) return;
        savingView = false;
        ThirdPersonCameraCollision cam = ThirdPersonCameraCollision.instance;
        if (viewChanged && cam != null) cam.currentDistance = viewInSave;
    }

    internal static void Handle(ulong from, string name, float seconds)
    {
        if (name == null)
        {
            if (dancers.ContainsKey(from)) CoopLog.Log.Info("emote: " + Session.DisplayName(from) + " stopped dancing");
            Drop(from);
            return;
        }
        Dancer d;
        if (!dancers.TryGetValue(from, out d))
        {
            dancers[from] = d = new Dancer { StartedAt = Time.unscaledTime - seconds };
            CoopLog.Log.Info("emote: " + Session.DisplayName(from) + " started to twerk");
        }
        // A late packet must not make the figure jump: only a real difference moves the dance.
        if (Mathf.Abs(Time.unscaledTime - seconds - d.StartedAt) > MaxDrift) d.StartedAt = Time.unscaledTime - seconds;
        d.LastSeen = Time.unscaledTime;
    }

    private static void Drop(ulong id)
    {
        if (!dancers.Remove(id)) return;
        Animator anim = Puppet.AnimOf(id);
        EmotePose pose = anim == null ? null : EmotePose.On(anim);
        if (pose != null) pose.End();
    }

    public static void Tick()
    {
        try
        {
            if (!Session.IsInLobby)
            {
                if (dancing) Stop("the lobby ended");
                if (dancers.Count > 0) dancers.Clear();
                return;
            }
            TickOwn();
            float now = Time.unscaledTime;
            foreach (KeyValuePair<ulong, Dancer> pair in dancers)
            {
                Dancer d = pair.Value;
                if (now - d.LastSeen > StaleAfter)
                {
                    gone.Add(pair.Key);
                    continue;
                }
                Animator anim = Puppet.AnimOf(pair.Key);
                if (anim == null || d.NoBody || Clip() == null) continue;
                EmotePose pose = EmotePose.On(anim) ?? EmotePose.Play(anim, Clip(), now - d.StartedAt);
                if (pose == null)
                {
                    d.NoBody = true;
                    CoopLog.Log.Info("emote: the figure of " + Session.DisplayName(pair.Key) + " has other bones, the dance is not shown");
                    continue;
                }
                if (Mathf.Abs(pose.Seconds - (now - d.StartedAt)) > MaxDrift) pose.Seconds = now - d.StartedAt;
            }
            if (gone.Count == 0) return;
            foreach (ulong id in gone) Drop(id);
            gone.Clear();
        }
        catch (Exception e)
        {
            CoopLog.Once("Emote.Tick", e);
        }
    }

    private static void TickOwn()
    {
        if (!dancing) return;
        if (GameRefs.LocalPlayer == null || GameRefs.LocalPlayer != dancedAs)
        {
            viewChanged = false;
            Stop("the area changed");
            return;
        }
        if (Busy())
        {
            Stop("you moved");
            return;
        }
        float seconds = Time.unscaledTime - startedAt;
        Animator body = GameRefs.LocalAnimator;
        if (own == null && body != null && body.isActiveAndEnabled) own = EmotePose.Play(body, Clip(), seconds);
        if (Plugin.MirrorOn) Handle(MirrorId, EmoteWire.Twerk, seconds);
        if (Time.unscaledTime < nextSend) return;
        bool first = nextSend == 0f;
        nextSend = Time.unscaledTime + Resend;
        Session.SendAll(HeldSync.Channel, EmoteWire.Dance(EmoteWire.Twerk, seconds), first);
    }
}
