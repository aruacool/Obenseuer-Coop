using System;
using System.Collections.Generic;

// The host's yes/no round for one group talk request, and the running group talk after it. Pure.
internal enum VoteState
{
    Pending,
    Go,
    Cancel
}

internal sealed class GroupTalkVote
{
    private readonly Dictionary<ulong, bool> answers = new Dictionary<ulong, bool>();
    private readonly List<ulong> voters;
    private readonly Func<ulong, string> nameOf;
    private readonly float deadline;

    public int Id { get; private set; }
    public ulong Starter { get; private set; }
    public string Npc { get; private set; }
    public VoteState State { get; private set; }
    public string Reason { get; private set; }

    public IList<ulong> Voters
    {
        get { return voters; }
    }

    public GroupTalkVote(int id, ulong starter, string npc, IList<ulong> voters, float now, float answerSeconds, Func<ulong, string> nameOf)
    {
        Id = id;
        Starter = starter;
        Npc = npc;
        this.voters = new List<ulong>(voters);
        this.voters.Remove(starter);
        this.nameOf = nameOf;
        deadline = now + answerSeconds;
        State = this.voters.Count == 0 ? VoteState.Go : VoteState.Pending;
        Reason = "";
    }

    public void Answer(ulong who, bool yes)
    {
        if (State != VoteState.Pending || !voters.Contains(who)) return;
        if (!yes)
        {
            Stop(Name(who) + " said no");
            return;
        }
        answers[who] = true;
        if (answers.Count == voters.Count) State = VoteState.Go;
    }

    public void Left(ulong who)
    {
        if (State != VoteState.Pending) return;
        if (who == Starter || voters.Contains(who)) Stop(Name(who) + " left");
    }

    public void Tick(float now)
    {
        if (State != VoteState.Pending || now < deadline) return;
        for (int i = 0; i < voters.Count; i++)
        {
            if (!answers.ContainsKey(voters[i]))
            {
                Stop(Name(voters[i]) + " didn't answer");
                return;
            }
        }
        State = VoteState.Go;
    }

    private void Stop(string reason)
    {
        State = VoteState.Cancel;
        Reason = reason;
    }

    private string Name(ulong who)
    {
        string name = nameOf == null ? null : nameOf(who);
        return string.IsNullOrEmpty(name) ? "Someone" : name;
    }
}

internal sealed class GroupTalkLive
{
    public const float StartGrace = 15f;
    private float lastHeard;
    private float endedAt = -1f;

    public int Id { get; private set; }
    public ulong Starter { get; private set; }
    public string Npc { get; private set; }

    public bool IsEnded
    {
        get { return endedAt >= 0f; }
    }

    public GroupTalkLive(int id, ulong starter, string npc, float now)
    {
        Id = id;
        Starter = starter;
        Npc = npc;
        lastHeard = now;
    }

    public void Touch(float now)
    {
        lastHeard = now;
    }

    // Retain only the visible turn. Replaying a menu or pick never runs its game scripts.
    private int sequence;
    private string line, menu, pick;

    public bool Record(string kind, int seq, string payload)
    {
        if (IsEnded || seq <= sequence) return false;
        switch (kind)
        {
            case "GTLINE": line = payload; menu = pick = null; break;
            case "GTMENU": menu = payload; pick = null; break;
            case "GTPICK": pick = payload; break;
            default: return false;
        }
        sequence = seq;
        return true;
    }

    public IEnumerable<string> Replay()
    {
        if (IsEnded) yield break;
        if (line != null) yield return line;
        if (menu != null) yield return menu;
        if (menu != null && pick != null) yield return pick;
    }

    public bool Stale(float now, float silence)
    {
        return now - lastHeard > silence;
    }

    public void Ended(float now)
    {
        if (endedAt < 0f) endedAt = now;
    }

    public bool LetsStart(ulong who, float now)
    {
        if (who != Starter) return false;
        return endedAt < 0f || now - endedAt <= StartGrace;
    }
}
