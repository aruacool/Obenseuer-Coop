using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

// The /twerk chat command. The dancer's figure dances on everyone's screen until they move, and the dancer's own camera
// goes to the game's third person for as long as it lasts, so they see it too.
internal static class Emote
{
    private const ulong MirrorId = 0;
    private const float Resend = 1f;
    private const float StaleAfter = 3.5f;
    private const float MoveSpeed = 0.4f;
    private const float MaxDrift = 0.25f;

    private sealed class Dancer
    {
        public float StartedAt;
        public float LastSeen;
        public bool NoBody;
        public string Name;
    }

    private static readonly Dictionary<ulong, Dancer> dancers = new Dictionary<ulong, Dancer>();
    private static readonly List<ulong> gone = new List<ulong>();
    private static bool dancing;
    private static string dance;
    private static float startedAt;
    private static float nextSend;
    private static Transform dancedAs;
    private static FigurePose own;

    private static EmoteClip Clip(string name)
    {
        return FigureClips.Get(name);
    }

    internal static bool Dancing
    {
        get { return dancing; }
    }

    internal static void LateTick()
    {
        if (dancing) EmoteView.Place();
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
            dance = EmoteWire.Pick(dance, UnityEngine.Random.value);
            dancing = true;
            startedAt = Time.unscaledTime;
            nextSend = 0f;
            dancedAs = GameRefs.LocalPlayer;
            bool seen = EmoteView.Begin();
            CoopLog.Log.Info("emote: you started to twerk (" + dance + "), " + (seen ? "the camera goes behind you" : "no camera to move"));
        }
        catch (Exception e)
        {
            CoopLog.Once("Emote.Command", e);
        }
    }

    private static string WhyNot()
    {
        if (!Session.IsInLobby) return "You can only dance in a co-op lobby.";
        foreach (string name in EmoteWire.Twerks)
        {
            if (Clip(name) == null) return "The dance could not be loaded, see the co-op log.";
        }
        if (GameRefs.LocalPlayer == null || !GameRefs.BodyReady) return "You cannot dance right now.";
        if (InteractableChair.PlayerIsSitting || BedHold.Holding) return "Stand up first.";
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
        if (own != null) own.Stop(FigurePose.Layer.Emote);
        own = null;
        Drop(MirrorId);
        EmoteView.End();
        if (Session.IsInLobby) Session.SendAll(HeldSync.Channel, EmoteWire.Stop(), true);
        CoopLog.Log.Info("emote: you stopped dancing (" + why + ")");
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
            dancers[from] = d = new Dancer { StartedAt = Time.unscaledTime - seconds, Name = name };
            CoopLog.Log.Info("emote: " + Session.DisplayName(from) + " started to twerk (" + name + ")");
        }
        else if (d.Name != name)
        {
            d.Name = name;
            d.StartedAt = Time.unscaledTime - seconds;
        }
        // A late packet must not make the figure jump: only a real difference moves the dance.
        if (Mathf.Abs(Time.unscaledTime - seconds - d.StartedAt) > MaxDrift) d.StartedAt = Time.unscaledTime - seconds;
        d.LastSeen = Time.unscaledTime;
    }

    private static void Drop(ulong id)
    {
        if (!dancers.Remove(id)) return;
        FigurePose.Stop(Puppet.AnimOf(id), FigurePose.Layer.Emote);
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
                EmoteClip clip = Clip(d.Name);
                if (anim == null || d.NoBody || clip == null) continue;
                FigurePose pose = FigurePose.Play(anim, FigurePose.Layer.Emote, clip, now - d.StartedAt);
                if (pose == null)
                {
                    d.NoBody = true;
                    CoopLog.Log.Info("emote: the figure of " + Session.DisplayName(pair.Key) + " has other bones, the dance is not shown");
                    continue;
                }
                if (Mathf.Abs(pose.Seconds(FigurePose.Layer.Emote) - (now - d.StartedAt)) > MaxDrift) pose.Seek(FigurePose.Layer.Emote, now - d.StartedAt);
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
            EmoteView.Forget();
            Stop("the area changed");
            return;
        }
        if (Busy())
        {
            Stop("you moved");
            return;
        }
        float seconds = Time.unscaledTime - startedAt;
        EmoteView.ShowDouble();
        Animator body = EmoteView.Active ? EmoteView.Double : GameRefs.LocalAnimator;
        if (own == null && body != null && body.isActiveAndEnabled) own = FigurePose.Play(body, FigurePose.Layer.Emote, Clip(dance), seconds);
        if (Plugin.MirrorOn) Handle(MirrorId, dance, seconds);
        if (Time.unscaledTime < nextSend) return;
        bool first = nextSend == 0f;
        nextSend = Time.unscaledTime + Resend;
        Session.SendAll(HeldSync.Channel, EmoteWire.Dance(dance, seconds), first);
    }
}
