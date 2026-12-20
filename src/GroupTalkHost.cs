using System;
using System.Collections.Generic;
using UnityEngine;

// The host runs every group quest talk: it checks everyone is on the starter's map, asks them, and relays the
// starter's dialogue to the watchers. One vote or one talk at a time.
internal static class GroupTalkHost
{
    public const float AnswerSeconds = 30f;
    public const float SilenceSeconds = 120f;
    private static GroupTalkVote vote;
    private static GroupTalkLive live;
    private static readonly List<ulong> watchers = new List<ulong>();
    private static readonly List<ulong> invited = new List<ulong>();

    public static void Reset()
    {
        vote = null;
        live = null;
        watchers.Clear();
        invited.Clear();
    }

    // A guest who started the running (or just ended) group talk may start its quest.
    public static bool LetsStart(ulong guest)
    {
        return live != null && live.LetsStart(guest, Time.unscaledTime);
    }

    public static void Handle(ulong from, GroupTalkMsg m)
    {
        try
        {
            if (!Session.IsHost) return;
            if (from != Session.Me && !Session.Peers.Contains(from)) return;
            switch (m.Kind)
            {
                case "GTREQ":
                    Request(from, m);
                    break;
                case "GTWATCH":
                case "GTLIVE":
                    NpcLive(from, m);
                    break;
                case "GTANS":
                    if (vote != null && vote.Id == m.Id)
                    {
                        vote.Answer(from, m.Yes);
                        Resolve();
                    }
                    else if (live != null && !live.IsEnded && live.Id == m.Id && m.Yes && !Gone(from) && invited.Remove(from))
                    {
                        // A No keeps the invite: pressing the NPC later still joins.
                        if (AreaOf(from) == null || AreaOf(from) != AreaOf(live.Starter))
                        {
                            To(from, GroupTalkWire.End(m.Id));
                            return;
                        }
                        watchers.Add(from);
                        To(from, GroupTalkWire.Go(m.Id, live.Starter, live.Npc));
                        foreach (string part in live.Replay()) To(from, part);
                        CoopLog.Log.Info("coop: group talk " + m.Id + ": " + Session.DisplayName(from) + " joins to watch");
                    }
                    break;
                case "GTLINE":
                case "GTMENU":
                case "GTPICK":
                    if (!FromStarter(from, m)) return;
                    string payload = m.Kind == "GTLINE" ? GroupTalkWire.Line(m.Id, m.Seq, m.Speaker, m.Npc, m.Text)
                        : m.Kind == "GTMENU" ? GroupTalkWire.Menu(m.Id, m.Seq, m.Answers, m.Enabled)
                        : GroupTalkWire.Pick(m.Id, m.Seq, m.Index);
                    if (!live.Record(m.Kind, m.Seq, payload)) return;
                    live.Touch(Time.unscaledTime);
                    Relay(payload);
                    break;
                case "GTEND":
                    if (!FromStarter(from, m)) return;
                    Finish("the starter ended the talk");
                    break;
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkHost.Handle", e);
        }
    }

    public static void Tick()
    {
        try
        {
            if (!Session.IsHost)
            {
                if (vote != null || live != null) Reset();
                return;
            }
            float now = Time.unscaledTime;
            if (vote != null)
            {
                if (Gone(vote.Starter)) vote.Left(vote.Starter);
                for (int i = 0; i < vote.Voters.Count && vote.State == VoteState.Pending; i++)
                {
                    if (Gone(vote.Voters[i])) vote.Left(vote.Voters[i]);
                }
                vote.Tick(now);
                Resolve();
            }
            if (live != null && !live.IsEnded)
            {
                if (Gone(live.Starter)) Finish(Session.DisplayName(live.Starter) + " left");
                else if (live.Stale(now, SilenceSeconds)) Finish("nothing was heard for " + (int)SilenceSeconds + "s");
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("GroupTalkHost.Tick", e);
        }
    }

    private static void Request(ulong from, GroupTalkMsg m)
    {
        if (vote != null || (live != null && !live.IsEnded))
        {
            To(from, GroupTalkWire.Deny(m.Id, "Another group talk is already running"));
            return;
        }
        ulong holder = TalkHost.HeldBy(m.Npc);
        if (holder != 0 && holder != from)
        {
            To(from, GroupTalkWire.Deny(m.Id, "Someone else is talking to them"));
            return;
        }
        List<ulong> members = Members();
        string starterArea = AreaOf(from);
        List<KeyValuePair<string, string>> places = new List<KeyValuePair<string, string>>();
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i] == from) continue;
            places.Add(new KeyValuePair<string, string>(Session.DisplayName(members[i]), AreaOf(members[i])));
        }
        string missing = GroupTalkGate.Missing(starterArea, places);
        if (missing != null)
        {
            To(from, GroupTalkWire.Deny(m.Id, missing));
            CoopLog.Log.Info("coop: group talk refused to " + Session.DisplayName(from) + ": " + missing);
            return;
        }
        live = null;
        vote = new GroupTalkVote(m.Id, from, m.Npc, members, Time.unscaledTime, AnswerSeconds, Session.DisplayName);
        CoopLog.Log.Info("coop: group talk " + m.Id + " asked by " + Session.DisplayName(from) + " on " + m.Title + ", asking " + vote.Voters.Count);
        string label = string.IsNullOrEmpty(m.Title) ? "someone" : m.Title;
        for (int i = 0; i < vote.Voters.Count; i++) To(vote.Voters[i], GroupTalkWire.Ask(m.Id, from, m.Npc, label));
        Resolve();
    }

    // Same-area players may watch an already running conversation without delaying the speaker.
    private static void NpcLive(ulong from, GroupTalkMsg m)
    {
        if (vote != null || (live != null && !live.IsEnded))
        {
            To(from, GroupTalkWire.End(m.Id));
            return;
        }
        if (m.Kind == "GTWATCH" && from != Session.Me && TalkHost.HeldBy(m.Npc) != from)
        {
            CoopLog.Log.Info("coop: ignored watch request without a matching NPC lock " + m.Id);
            To(from, GroupTalkWire.End(m.Id));
            return;
        }
        live = new GroupTalkLive(m.Id, from, m.Npc, Time.unscaledTime);
        watchers.Clear();
        invited.Clear();
        string area = AreaOf(from);
        string label = string.IsNullOrEmpty(m.Title) ? "someone" : m.Title;
        List<ulong> members = Members();
        for (int i = 0; i < members.Count; i++)
        {
            if (members[i] == from || area == null || AreaOf(members[i]) != area) continue;
            invited.Add(members[i]);
            To(members[i], GroupTalkWire.Invite(m.Id, from, m.Npc, label));
        }
        CoopLog.Log.Info("coop: group talk " + m.Id + ": " + Session.DisplayName(from) + " is talking to " + label + ", " + invited.Count + " offered to watch");
    }

    private static void Resolve()
    {
        if (vote == null || vote.State == VoteState.Pending) return;
        GroupTalkVote done = vote;
        vote = null;
        if (done.State == VoteState.Cancel)
        {
            CoopLog.Log.Info("coop: group talk " + done.Id + " cancelled: " + done.Reason);
            string cancel = GroupTalkWire.Cancel(done.Id, done.Reason);
            To(done.Starter, cancel);
            for (int i = 0; i < done.Voters.Count; i++) To(done.Voters[i], cancel);
            return;
        }
        live = new GroupTalkLive(done.Id, done.Starter, done.Npc, Time.unscaledTime);
        watchers.Clear();
        watchers.AddRange(done.Voters);
        CoopLog.Log.Info("coop: group talk " + done.Id + " starts, " + watchers.Count + " watching");
        string go = GroupTalkWire.Go(done.Id, done.Starter, done.Npc);
        for (int i = 0; i < watchers.Count; i++) To(watchers[i], go);
        To(done.Starter, go);
    }

    private static void Finish(string why)
    {
        if (live == null || live.IsEnded) return;
        live.Ended(Time.unscaledTime);
        CoopLog.Log.Info("coop: group talk " + live.Id + " ended: " + why);
        Relay(GroupTalkWire.End(live.Id));
        for (int i = 0; i < invited.Count; i++)
        {
            if (!Gone(invited[i])) To(invited[i], GroupTalkWire.End(live.Id));
        }
        invited.Clear();
        if (Gone(live.Starter) || live.Starter == Session.Me) return;
        To(live.Starter, GroupTalkWire.End(live.Id));
    }

    private static bool FromStarter(ulong from, GroupTalkMsg m)
    {
        return live != null && !live.IsEnded && live.Id == m.Id && live.Starter == from;
    }

    private static void Relay(string payload)
    {
        for (int i = 0; i < watchers.Count; i++)
        {
            if (!Gone(watchers[i])) To(watchers[i], payload);
        }
    }

    private static List<ulong> Members()
    {
        List<ulong> all = new List<ulong>();
        all.Add(Session.Me);
        List<ulong> peers = Session.Peers;
        for (int i = 0; i < peers.Count; i++)
        {
            if (!all.Contains(peers[i])) all.Add(peers[i]);
        }
        return all;
    }

    private static bool Gone(ulong id)
    {
        return id != Session.Me && !Session.Peers.Contains(id);
    }

    private static string AreaOf(ulong id)
    {
        return id == Session.Me ? GameRefs.AreaId : Session.AreaOf(id);
    }

    private static void To(ulong peer, string payload)
    {
        if (peer == Session.Me)
        {
            GroupTalkMsg msg;
            if (GroupTalkWire.TryParse(payload, out msg)) GroupTalkClient.Handle(Session.Me, msg);
            return;
        }
        Session.Send(peer, GroupTalkWire.Channel, payload, true);
    }
}
