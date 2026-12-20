using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

internal static partial class Session
{
    private static void StartJoinPending()
    {
        joinPending = true;
        joinAccepted = false;
        joinAskedAt = Time.unscaledTime;
        MainMenuButton.JoinStateChanged();
        DebugJoinPending(true);
    }
    private static void JoinPendingTick()
    {
        if (!joinPending) return;
        if (worldReceived || GuestSession.InHostWorld)
        {
            ClearJoinPending();
            return;
        }
        float limit = joinAccepted ? WorldSendTimeout : JoinAnswerTimeout;
        if (Time.unscaledTime - joinAskedAt < limit) return;
        notice = joinAccepted ? "The host accepted but its world did not arrive." : "The host did not answer the join request.";
        CoopLog.Log.Info("coop: " + (joinAccepted ? "the world did not arrive" : "no answer to the join request") + " within " + limit + " s");
        ClearJoinPending();
    }

    private static void ClearJoinPending()
    {
        if (!joinPending) return;
        joinPending = false;
        joinAccepted = false;
        DebugJoinPending(false);
        MainMenuButton.JoinStateChanged();
    }

    private static void SendHost()
    {
        string scene = GameRefs.AreaId;
        bool inWorld = LocalInWorld;
        string notReady = inWorld ? WorldShip.NotReadyReason(true) : "";
        if (!inWorld) WorldShip.ForgetReady();
        string text = HstWire.Format(inWorld, scene, Core.GameBuild, LocalSavesDisabled(), TimerScale.Wire(), notReady);
        if (text == sentHost && Time.unscaledTime < nextHostSend) return;
        sentHost = text;
        nextHostSend = Time.unscaledTime + HostInterval;
        SendAll(WorldChannel, text, true);
    }

    private static void HandleHost(string text)
    {
        HstInfo hst;
        if (!HstWire.TryParse(text, out hst))
        {
            CoopLog.Log.Debug("world.host", "ignored malformed HST");
            return;
        }
        bool inWorld = hst.InWorld;
        if (inWorld != hostInWorld || hst.Scene != hostScene)
        {
            CoopLog.Log.Info("host " + (inWorld ? "is in " + hst.Scene : "is not in a world") + ", build " + hst.Build + ", saves off " + hst.SavesOff);
        }
        if (hst.Ready != hostReady || hst.Why != hostWhy)
        {
            CoopLog.Log.Info("coop: the host's game is " + (hst.Ready ? "ready" : "not ready") + " to send its world" + (hst.Why.Length > 0 ? ": " + hst.Why : "") + (invited ? " (the auto join is armed)" : ""));
        }
        bool cameIn = inWorld && !hostInWorld;
        hostInWorld = inWorld;
        hostReady = hst.Ready;
        hostWhy = hst.Why;
        hostSavesOff = hst.SavesOff;
        if (cameIn) ArmAutoJoin();
        hostScene = hst.Scene;
        hostBuild = hst.Build;
        if (hst.Scale != null) TimerScale.FromHost(hst.Scale);
        hostSeenAt = Time.unscaledTime;
        NoteHostPacket(inWorld);
    }

    private static void HandleAck(string text)
    {
        string kind, reason;
        if (!JoinRefusal.TryParseAck(text, out kind, out reason))
        {
            CoopLog.Log.Debug("world.ack", "ignored malformed WACK");
            return;
        }
        if (kind == JoinRefusal.AckAccepted)
        {
            notice = "";
            joinAccepted = true;
            joinAskedAt = Time.unscaledTime;
            CoopLog.Log.Info("host accepted the join request " + reason);
            return;
        }
        lastRefusal = reason;
        ClearJoinPending();
        bool canArm = IsGuest && MainMenu.Instance != null && !hostReload && !worldReceived && !GuestSession.InHostWorld && !GuestSession.Active;
        bool armedAfter, showReason;
        AckEffect.Of(kind, invited && IsGuest, canArm, out armedAfter, out showReason);
        if (armedAfter && !invited)
        {
            invited = true;
            invitedAt = Time.unscaledTime;
            autoStart = -1f;
        }
        if (!armedAfter) invited = false;
        if (!showReason)
        {
            // The host's game is busy for now. No message: the join goes on by itself, from a manual press too.
            CoopLog.Log.Info("host cannot send its world yet: " + reason + (armedAfter ? ", the auto join asks again" : ", no auto join to retry"));
            return;
        }
        notice = "Join refused: " + reason;
        autoStart = -1f;
        CoopLog.Log.Info("host refused the join request for good" + (armedAfter ? "" : ", the auto join is stopped") + ": " + reason);
    }

    private static void OnWorldReceived(WorldShip.WorldTicket ticket)
    {
        if (GuestSession.Following && GuestSession.Loaded && !FreeRoam.TicketMatches(ticket))
        {
            CoopLog.Log.Info("coop: a travel ticket for " + ticket.Manifest.hostScene + " was ignored, it is not the trip the guest is waiting for");
            return;
        }
        if (GuestSession.Following && GuestSession.Loaded)
        {
            CoopLog.Log.Info("coop: follow ticket received from the host");
            ClearJoinPending();
            GuestWorld.BeginFollow(ticket);
            return;
        }
        if (worldReceived || GuestSession.Active || GuestSession.Guard)
        {
            CoopLog.Log.Info("coop: a second world ticket was refused, a guest session is already running");
            return;
        }
        if (MainMenu.Instance == null)
        {
            CoopLog.Log.Info("coop: a world ticket was refused, the game is not on the main menu");
            return;
        }
        if (!GuestWorld.Begin(ticket))
        {
            worldReceived = false;
            CoopLog.Log.Info("coop: the guest load did not start, the join is allowed again");
            return;
        }
        worldReceived = true;
        ClearJoinPending();
        MainMenuButton.LobbyLoadStarted();
        CoopLog.Log.Info("coop: world received from the host, starting the guest load");
    }

    private static bool StartJoin(ulong guest)
    {
        if (GameRefs.LocalPlayer == null || GameRefs.AreaId == null)
        {
            Refuse(guest, "the host is not in a world");
            return false;
        }
        if (WorldShip.SendTo(guest))
        {
            Ack(guest, JoinRefusal.AckAccepted, "");
            return true;
        }
        Refuse(guest, WorldShip.Refusal);
        return false;
    }

    private static void StartNextJoin()
    {
        while (joinQueue.Count > 0)
        {
            ulong next = joinQueue.Dequeue();
            if (IsHost && Peers.Contains(next) && StartJoin(next)) return;
        }
    }

    private static void Ack(ulong guest, string kind, string reason)
    {
        Send(guest, WorldChannel, JoinRefusal.Ack(kind, reason), true);
    }

    private static void Refuse(ulong guest, string reason)
    {
        bool transient = JoinRefusal.IsTransient(reason);
        CoopLog.Log.Info("coop: the join request from " + DisplayName(guest) + " is refused" + (transient ? " for now" : " for good") + ": " + reason);
        Ack(guest, JoinRefusal.AckKind(transient), reason);
    }

    private static void ResetHost()
    {
        ClearJoinPending();
        ClearHostReload();
        hostInWorld = false;
        hostReady = false;
        hostWhy = "";
        hostSavesOff = false;
        hostSeenAt = StallClock.NeverSeen;
        sentHost = "";
        worldReceived = false;
        ClearWorldId();
    }
}
