using System;
using UnityEngine;

// Every player's side of a group quest talk: the starter's gate and replay, the watcher's yes/no and mirror.
internal static class GroupTalkClient
{
    private const float PendingGiveUp = GroupTalkHost.AnswerSeconds + 15f;
    private const float ApprovedSeconds = 15f;
    private static readonly System.Random ids = new System.Random();
    private static Pending pending;
    private static Live live;
    private static string approvedNpc;
    private static float approvedUntil;
    private static float starterGraceUntil;
    private static readonly WatchOffer offer = new WatchOffer();

    private sealed class Pending
    {
        public int Id;
        public string Npc;
        public InteractableTalk Talk;
        public float At;
    }

    private sealed class Live
    {
        public int Id;
        public string Npc;
        public bool IsStarter;
        public bool Started;
        public int Seq;
    }

    public static string LiveNpc
    {
        get { return live == null ? "" : live.Npc; }
    }

    public static int LiveId
    {
        get { return live == null ? 0 : live.Id; }
    }

    // The starter's own talk is running and its lines should be sent.
    public static bool Capturing
    {
        get { return live != null && live.IsStarter && live.Started; }
    }

    // A guest who started the group talk may start its quest (and for a short while after it ends).
    public static bool StarterMayStart
    {
        get { return (live != null && live.IsStarter) || Time.unscaledTime < starterGraceUntil; }
    }

    public static void Reset()
    {
        pending = null;
        live = null;
        approvedNpc = null;
        approvedUntil = 0f;
        starterGraceUntil = 0f;
        offer.Clear();
        GroupTalkPrompt.Close();
        GroupTalkMirror.Close("the lobby changed");
    }

    public static void OnSceneChanged()
    {
        pending = null;
        offer.Clear();
        GroupTalkPrompt.Close();
        if (live != null && live.IsStarter) EndAsStarter("the map changed");
        starterGraceUntil = 0f;
        approvedNpc = null;
        if (live != null && !live.IsStarter)
        {
            GroupTalkMirror.Close("the map changed");
            live = null;
        }
    }

    public static int NextSeq()
    {
        return live == null ? 0 : ++live.Seq;
    }

    // False keeps the talk from opening: it waits for the group, or it was refused.
    public static bool Gate(InteractableTalk talk)
    {
        try
        {
            if (talk == null || !Session.IsInLobby || Session.Peers.Count == 0) return true;
            if (GuestSession.InHostWorld && GuestSession.Following) return true;
            if (GroupTalkMirror.Active)
            {
                GuestGate.Notice(GuestGate.KindDialogue, "You are watching a group talk");
                return false;
            }
            string npc = TalkWire.NpcKey(talk);
            if (npc == null) return true;
            if (approvedNpc == npc && Time.unscaledTime < approvedUntil) return true;
            int join = offer.For(npc);
            if (join != 0)
            {
                GroupTalkPrompt.Close();
                ToHost(GroupTalkWire.Ans(join, true));
                GuestGate.Notice(GuestGate.KindDialogue, "Joining the conversation");
                CoopLog.Log.Info("coop: group talk " + join + " joined by pressing the NPC");
                return false;
            }
            if (pending != null)
            {
                GuestGate.Notice(GuestGate.KindDialogue, pending.Npc == npc ? "Waiting for everyone to answer" : "Another group talk is being asked for");
                return false;
            }
            string title;
            if (!QuestTalkScan.IsQuestTalk(talk, out title)) return true;
            Pending entry = new Pending();
            entry.Id = ids.Next(1, 999999);
            entry.Npc = npc;
            entry.Talk = talk;
            entry.At = Time.unscaledTime;
            pending = entry;
            string label = talk.TalkerName;
            ToHost(GroupTalkWire.Req(entry.Id, npc, string.IsNullOrEmpty(label) || label == "???" ? "someone" : label));
            GuestGate.Notice(GuestGate.KindDialogue, "Quest talk: asking everyone to join");
            CoopLog.Log.Info("coop: group talk " + entry.Id + " requested on " + title);
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkClient.Gate", e);
            return true;
        }
    }

    public static void Started(string npc)
    {
        if (live == null || !live.IsStarter || live.Npc != npc) return;
        live.Started = true;
        CoopLog.Log.Info("coop: group talk " + live.Id + " opened for the starter");
    }

    public static void Ended(string npc)
    {
        if (live == null || !live.IsStarter || live.Npc != npc || !live.Started) return;
        EndAsStarter("the talk ended");
    }

    public static void Handle(ulong from, GroupTalkMsg m)
    {
        try
        {
            if (from != Session.HostId && !(Session.IsHost && from == Session.Me)) return;
            switch (m.Kind)
            {
                case "GTDENY":
                case "GTCANCEL":
                    if (pending != null && pending.Id == m.Id)
                    {
                        pending = null;
                        Say(m.Kind == "GTDENY" ? m.Reason : "No group talk: " + m.Reason);
                    }
                    if (GroupTalkPrompt.Showing(m.Id))
                    {
                        GroupTalkPrompt.Close();
                        Say("The group talk was cancelled: " + m.Reason);
                    }
                    break;
                case "GTASK":
                    Asked(m);
                    break;
                case "GTJOIN":
                    Invited(m);
                    break;
                case "GTGO":
                    Go(m);
                    break;
                case "GTLINE":
                    if (Watching(m.Id)) GroupTalkMirror.Line(m);
                    break;
                case "GTMENU":
                    if (Watching(m.Id)) GroupTalkMirror.Menu(m);
                    break;
                case "GTPICK":
                    if (Watching(m.Id)) GroupTalkMirror.Pick(m);
                    break;
                case "GTEND":
                    offer.Over(m.Id);
                    if (GroupTalkPrompt.Showing(m.Id)) GroupTalkPrompt.Close();
                    if (live != null && live.Id == m.Id)
                    {
                        if (live.IsStarter) starterGraceUntil = Time.unscaledTime + GroupTalkLive.StartGrace;
                        else GroupTalkMirror.Close("the talk ended");
                        live = null;
                    }
                    break;
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkClient.Handle", e);
        }
    }

    public static void Tick()
    {
        try
        {
            float now = Time.unscaledTime;
            if (pending != null && now - pending.At > PendingGiveUp)
            {
                CoopLog.Log.Info("coop: group talk " + pending.Id + " got no answer from the host");
                pending = null;
                Say("The group talk got no answer");
            }
            if (live != null && live.IsStarter && !live.Started && now > approvedUntil) EndAsStarter("the talk never opened");
            if (live != null && !live.IsStarter && !GroupTalkMirror.Active) live = null;
            GroupTalkPrompt.Tick();
            GroupTalkMirror.Tick();
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkClient.Tick", e);
        }
    }

    // Send a captured line, menu or pick from the starter's talk.
    public static void Send(string payload)
    {
        if (Capturing) ToHost(payload);
    }

    private static void Asked(GroupTalkMsg m)
    {
        if (Session.IsGuest && !GuestSession.InHostWorld)
        {
            ToHost(GroupTalkWire.Ans(m.Id, false));
            CoopLog.Log.Info("coop: group talk " + m.Id + " declined, this player is not in the shared world");
            return;
        }
        int id = m.Id;
        string who = Session.DisplayName(m.Starter);
        GroupTalkPrompt.Show(id, m.Starter, who, m.Label, true, delegate (bool yes)
        {
            ToHost(GroupTalkWire.Ans(id, yes));
            CoopLog.Log.Info("coop: group talk " + id + " answered " + (yes ? "yes" : "no"));
        });
    }

    private static void Invited(GroupTalkMsg m)
    {
        if ((Session.IsGuest && !GuestSession.InHostWorld) || (live != null && live.Id != m.Id) || GroupTalkMirror.Active)
        {
            ToHost(GroupTalkWire.Ans(m.Id, false));
            return;
        }
        int id = m.Id;
        string who = Session.DisplayName(m.Starter);
        offer.Note(id, m.Npc);
        CoopLog.Log.Info("coop: group talk " + id + " watch invite for " + m.Label);
        DialogueController own = DialogueController.instance;
        if (own != null && own.DialogueActive)
        {
            CoopLog.Log.Info("coop: group talk " + id + " is not asked about, this player is in a talk of their own");
            return;
        }
        // Standing right by the talker is as good as saying yes: the watch starts without asking.
        float near = GroupTalkBubble.DistanceTo(m.Starter);
        if (near <= GroupTalkBubble.AutoWatch)
        {
            ToHost(GroupTalkWire.Ans(id, true));
            CoopLog.Log.Info("coop: group talk " + id + " watched without asking, " + who + " is " + near.ToString("0.0") + " m away");
            return;
        }
        GroupTalkPrompt.Show(id, m.Starter, who, m.Label, false, delegate (bool yes)
        {
            ToHost(GroupTalkWire.Ans(id, yes));
            CoopLog.Log.Info("coop: group talk " + id + " invite answered " + (yes ? "yes" : "no"));
        });
    }

    // Capture actual dialogue starts even when the quest scanner found no relay.
    // Approved votes already have a live session and must not send a second invitation.
    public static void NpcStarted(InteractableTalk talk, string npc, string dialogue)
    {
        try
        {
            if (talk == null || npc == null || !Session.IsInLobby || Session.Peers.Count == 0) return;
            if (live != null || pending != null || GroupTalkMirror.Active) return;
            if (approvedNpc == npc && Time.unscaledTime < approvedUntil) return;
            if (GuestSession.InHostWorld && GuestSession.Following) return;
            string title;
            bool recognized = QuestTalkScan.IsQuestTalk(talk, out title, dialogue);
            Live entry = new Live();
            entry.Id = ids.Next(1, 999999);
            entry.Npc = npc;
            entry.IsStarter = true;
            entry.Started = true;
            live = entry;
            string label = talk.TalkerName;
            if (string.IsNullOrEmpty(label) || label == "???") label = "someone";
            ToHost(GroupTalkWire.NpcLive(entry.Id, npc, label, recognized));
            CoopLog.Log.Info("coop: group talk " + entry.Id + " opened on " + title + ", recognized quest relay " + recognized);
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkClient.NpcStarted", e);
        }
    }

    private static void Go(GroupTalkMsg m)
    {
        GroupTalkPrompt.Close();
        Live entry = new Live();
        entry.Id = m.Id;
        entry.Npc = m.Npc;
        if (m.Starter == Session.Me)
        {
            if (pending == null || pending.Id != m.Id) return;
            InteractableTalk talk = pending.Talk;
            pending = null;
            entry.IsStarter = true;
            live = entry;
            approvedNpc = m.Npc;
            approvedUntil = Time.unscaledTime + ApprovedSeconds;
            CoopLog.Log.Info("coop: group talk " + m.Id + " approved, opening the talk");
            if (talk == null) return;
            talk.Interact();
            return;
        }
        offer.Clear();
        live = entry;
        GroupTalkMirror.Open(m.Id, m.Npc, Session.DisplayName(m.Starter));
    }

    private static void EndAsStarter(string why)
    {
        if (live == null || !live.IsStarter) return;
        CoopLog.Log.Info("coop: group talk " + live.Id + " over for the starter: " + why);
        ToHost(GroupTalkWire.End(live.Id));
        starterGraceUntil = Time.unscaledTime + GroupTalkLive.StartGrace;
        approvedNpc = null;
        live = null;
    }

    private static bool Watching(int id)
    {
        return live != null && !live.IsStarter && live.Id == id;
    }

    // Not rate limited like GuestGate.Notice: a result must show even right after the "asking" notice.
    private static void Say(string text)
    {
        CoopLog.Log.Info("coop: group talk: " + text);
        try
        {
            Notifications panel = Notifications.instance;
            if (panel != null)
            {
                panel.CreateNotification("Co-op", text);
                return;
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkClient.Say", e);
        }
        Session.SetNotice(text);
    }

    private static void ToHost(string payload)
    {
        if (Session.IsHost)
        {
            GroupTalkMsg msg;
            if (GroupTalkWire.TryParse(payload, out msg)) GroupTalkHost.Handle(Session.Me, msg);
            return;
        }
        Session.Send(Session.HostId, GroupTalkWire.Channel, payload, true);
    }
}
