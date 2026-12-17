using System;
using System.Collections.Generic;
using System.Globalization;

// JoinRule.cs: the host ready rule, the HST line with its old forms, refusal classification and the guest's automatic
// join, with a replay of the two attempts in the guest logs of 2026-12-14.
internal static class JoinRuleTests
{
    public static void Run()
    {
        for (int rest = 1; rest <= 12; rest++) Assert(HostReadyRule.RestAllowsSave(rest) == (rest != 9), "a sleeping, passed out or waiting host can still ship its world, an arrested one cannot: " + rest);
        Assert(!HostReadyRule.RestAllowsSave(0), "awake needs no exception");
        Assert(HostReadyRule.CardsAllowSave(1, 1, false), "a host at cards can still ship its world");
        Assert(!HostReadyRule.CardsAllowSave(0, 0, false) && !HostReadyRule.CardsAllowSave(2, 1, false), "anything else that blocks saving still does");
        Assert(!HostReadyRule.CardsAllowSave(1, 1, true), "a difficulty without saves stays without saves");
        Ready();
        Hst();
        Refusals();
        Window();
        ReplayAttemptB();
        ReplayAttemptA();
        ReplayManualPress();
        ReplayFinalRefusal();
        ReplayNeverReady();
    }

    private static void Ready()
    {
        Assert(HostReadyRule.Reason(true, false, false, null, true) == "", "a settled host is ready");
        Assert(HostReadyRule.Reason(false, false, false, null, true).Length > 0, "a host in no world is not ready");
        Assert(HostReadyRule.Reason(true, true, false, null, true).Contains("loading"), "a host loading is not ready");
        Assert(HostReadyRule.Reason(true, false, true, null, true).Contains("changing area"), "a host changing area is not ready");
        Assert(HostReadyRule.Reason(true, false, false, "the host is in a conversation", true) == "the host is in a conversation", "the game's own reason is passed on");
        Assert(HostReadyRule.Reason(true, false, false, null, false).Contains("busy loading or saving"), "a host that cannot save is not ready");
        Assert(HostReadyRule.Reason(true, true, true, "x", false).Contains("loading"), "loading is named first");
    }

    private static void Hst()
    {
        string line = HstWire.Format(true, "Interior Player Tenement", "0.5.19", false, "1.000", "");
        Assert(line == "HST|1|Interior Player Tenement|0.5.19|0|1.000|1|", "new form: " + line);
        HstInfo h;
        Assert(HstWire.TryParse(line, out h) && h.InWorld && h.Ready && h.Scene == "Interior Player Tenement" && h.Scale == "1.000" && !h.SavesOff, "new form parses");
        Assert(HstWire.TryParse(HstWire.Format(true, "A", "b", true, "1.000", "the host is in a conversation"), out h) && h.InWorld && !h.Ready && h.SavesOff && h.Why == "the host is in a conversation", "in a world but not ready");
        Assert(HstWire.Format(false, "A", "b", false, "1.000", "") == "HST|0||b|0|1.000|0|", "not in a world is never ready");
        Assert(HstWire.TryParse("HST|1|Scene|0.5.19|0|1.000", out h) && h.Ready && h.Scale == "1.000", "six fields: ready when in a world");
        Assert(HstWire.TryParse("HST|1|Scene|0.5.19|1", out h) && h.Ready && h.SavesOff && h.Scale == null, "five fields");
        Assert(HstWire.TryParse("HST|1|Scene|0.5.19", out h) && h.Ready && !h.SavesOff, "four fields");
        Assert(HstWire.TryParse("HST|0||0.5.19|0|1.000", out h) && !h.InWorld && !h.Ready, "six fields, no world, not ready");
        Assert(HstWire.TryParse("HST|1||0.5.19|0|1.000|1", out h) && !h.InWorld && !h.Ready, "a world with no scene name is no world");
        Assert(!HstWire.TryParse("HST|1|Scene|0.5.19|0|1.000|2", out h), "bad ready flag");
        Assert(HstWire.TryParse("HST|1|Scene|0.5.19|0|1.000|0", out h) && !h.Ready && h.Why == "", "seven fields: not ready, no reason");
        Assert(HstWire.TryParse(HstWire.Format(true, "A", "b", false, "1.000", "a|b" + new string('x', 200)), out h) && !h.Ready && h.Why.Length == 120 && h.Why.StartsWith("a/b"), "a reason with a bar or too long still parses");
        Assert(!HstWire.TryParse("HST|1|Scene|0.5.19|0|1.000|1|x|y", out h), "nine fields");
        Assert(!HstWire.TryParse("HST|1|Scene", out h), "three fields");
        Assert(!HstWire.TryParse("HST|2|Scene|0.5.19", out h), "bad world flag");
        Assert(!HstWire.TryParse("HST|1|" + new string('x', 65) + "|0.5.19", out h), "scene too long");
    }

    private static void Refusals()
    {
        Assert(JoinRefusal.IsTransient("the host is changing area, try again in a moment"), "changing area is for now");
        Assert(JoinRefusal.IsTransient("the game refused the save"), "the generic refusal is for now");
        Assert(JoinRefusal.IsTransient("another ticket is still being made"), "a ticket in the making is for now");
        Assert(JoinRefusal.IsTransient("the host is not in a world"), "no world yet is for now");
        Assert(JoinRefusal.IsTransient("something nobody listed"), "an unknown reason is retried");
        Assert(!JoinRefusal.IsTransient("the host's difficulty has saving turned off"), "saving off is final");
        Assert(!JoinRefusal.IsTransient("this machine is not the host"), "not the host is final");
        Assert(!JoinRefusal.IsTransient("76561198030538857 is not a lobby member"), "not a member is final");
        string kind, reason;
        Assert(JoinRefusal.TryParseAck(JoinRefusal.Ack(JoinRefusal.AckKind(true), "the game refused the save"), out kind, out reason) && kind == "2" && reason == "the game refused the save", "retry ack round trip");
        Assert(JoinRefusal.TryParseAck(JoinRefusal.Ack(JoinRefusal.AckKind(false), "a|b"), out kind, out reason) && kind == "0" && reason == "a|b", "final ack keeps a bar in the reason");
        Assert(JoinRefusal.TryParseAck("WACK|1|queued", out kind, out reason) && kind == "1" && reason == "queued", "accept ack");
        Assert(!JoinRefusal.TryParseAck("WACK|3|x", out kind, out reason) && !JoinRefusal.TryParseAck("WACK|1", out kind, out reason), "bad acks");
        bool armed, show;
        AckEffect.Of("2", false, true, out armed, out show);
        Assert(armed && !show, "a transient refusal after a manual press arms the auto join, silently");
        AckEffect.Of("2", true, true, out armed, out show);
        Assert(armed && !show, "a transient refusal keeps it armed");
        AckEffect.Of("2", false, false, out armed, out show);
        Assert(!armed && !show, "a transient refusal off the main menu arms nothing");
        AckEffect.Of("0", true, true, out armed, out show);
        Assert(!armed && show, "a final refusal stops the retries and shows its reason");
        AckEffect.Of("1", true, true, out armed, out show);
        Assert(armed && !show, "an accept leaves the flag for the tick to clear");
    }

    private static void Window()
    {
        float start = -1f;
        Assert(AutoJoinRule.Next(false, false, 10f, ref start, -1000f) == AutoJoinStep.Wait && start < 0f, "not ready: wait, no window");
        Assert(AutoJoinRule.Next(true, false, 20f, ref start, -1000f) == AutoJoinStep.Send && start == 20f, "the window starts at the first ready tick");
        Assert(AutoJoinRule.Next(true, true, 21f, ref start, 20f) == AutoJoinStep.Hold, "a pending request holds");
        Assert(AutoJoinRule.Next(true, false, 21f, ref start, 20f) == AutoJoinStep.Hold, "no new request within 2 s");
        Assert(AutoJoinRule.Next(true, false, 22f, ref start, 20f) == AutoJoinStep.Send, "a new request after 2 s");
        Assert(AutoJoinRule.Next(true, false, 35f, ref start, 34f) == AutoJoinStep.Hold && start == 20f, "15 s exactly is still inside the window");
        Assert(AutoJoinRule.Next(true, false, 35.01f, ref start, 33f) == AutoJoinStep.GiveUp, "after 15 s of being ready: give up");
        Assert(AutoJoinRule.Next(false, false, 36f, ref start, 33f) == AutoJoinStep.Wait && start < 0f, "ready dropping resets the window");
        Assert(AutoJoinRule.Next(true, false, 50f, ref start, 33f) == AutoJoinStep.Send && start == 50f, "a new window after ready returns");
    }

    // The simulated guest: ticks every 0.1 s like frames, the host answers 0.3 s after a request.
    private sealed class Sim
    {
        public bool Armed = true;
        public bool HostInWorld;
        public bool OldHost;            // no ready field: ready whenever in a world
        public float ReadyAt = 1e9f;    // the host can really ship from here
        public float ReadyUntil = 1e9f; // and stops being able to ship here
        public float WorldAt = 0f;
        public string FinalReason;
        public float Start = -1f, Last = -1000f;
        public float ReloadAt = 1e9f;   // the host's RELOAD arrives and the reload wait takes over
        public bool Reloaded, HandedOff;
        public bool Pending, Accepted, GaveUp, ShownReason;
        public float AnswerAt;
        public int Sent, Refused;
        public string Log = "";

        public bool HostCanShip(float t) { return t >= ReadyAt && t < ReadyUntil; }
        public bool Ready(float t) { return HostInWorld && (OldHost || HostCanShip(t)); }

        public void Tick(float t)
        {
            if (t >= WorldAt) HostInWorld = true;
            if (t >= ReloadAt && !Reloaded)
            {
                Reloaded = true;
                Armed = false;
                Pending = false;
            }
            if (Reloaded && !HandedOff)
            {
                // hostReload owns the join until the host's world is up and ready, then it arms the auto join
                if (t >= ReloadAt + 0.1f && Ready(t))
                {
                    HandedOff = true;
                    Armed = true;
                    Start = -1f;
                    Last = -1000f;
                }
                return;
            }
            if (Pending && t >= AnswerAt)
            {
                Pending = false;
                string kind = FinalReason != null ? "0" : HostCanShip(t) ? "1" : "2";
                bool armed, show;
                AckEffect.Of(kind, Armed, true, out armed, out show);
                if (kind == "1") { Accepted = true; Armed = false; return; }
                Refused++;
                Armed = armed;
                ShownReason |= show;
                if (kind == "2") Log += "retry@" + t.ToString("0.0", CultureInfo.InvariantCulture) + " ";
            }
            if (!Armed || Accepted || GaveUp || !HostInWorld) return;
            AutoJoinStep step = AutoJoinRule.Next(Ready(t), Pending, t, ref Start, Last);
            if (step == AutoJoinStep.GiveUp) { GaveUp = true; Armed = false; return; }
            if (step != AutoJoinStep.Send) return;
            Last = t;
            Pending = true;
            AnswerAt = t + 0.3f;
            Sent++;
        }

        public void Run(float seconds)
        {
            for (int i = 0; i <= (int)(seconds * 10f); i++) Tick(i / 10f);
        }
    }

    // 21:19 session: the host's first HST at 94.6 s, its game could ship from about 100.6 s. The guest in the log
    // asked at once and was refused three times. Here it waits quietly and asks once the host says ready.
    private static void ReplayAttemptB()
    {
        Sim s = new Sim { ReadyAt = 6f };
        s.Run(30f);
        Assert(s.Accepted && !s.GaveUp && !s.ShownReason, "attempt B joins by itself without a failure");
        Assert(s.Sent == 1 && s.Refused == 0, "attempt B asks once, when the host is ready: " + s.Sent + " sent");

        // The same host without the ready field (an older build): it asks at once, is told to retry, and joins.
        Sim old = new Sim { ReadyAt = 6f, OldHost = true };
        old.Run(30f);
        Assert(old.Accepted && !old.GaveUp && !old.ShownReason, "an old host: joins, no failure shown");
        Assert(old.Refused >= 2 && old.Sent == old.Refused + 1, "an old host: refusals were retried (" + old.Refused + ")");
        Assert(old.Start == 0f, "an old host: the window began with the first HST");
    }

    // 19:00 session (an older host, no ready field): refused twice, then the host's RELOAD arrived with no request
    // pending. The reload path asked once, was refused ("the game refused the save") and nothing asked again.
    // Now the hand-off arms the auto join, the refusal keeps it armed and the next attempt joins.
    private static void ReplayAttemptA()
    {
        Sim s = new Sim { OldHost = true, ReadyAt = 5.0f, ReloadAt = 3.5f };
        s.Run(30f);
        Assert(s.HandedOff, "attempt A: the reload wait handed over");
        Assert(s.Refused >= 3, "attempt A: refused before and after the hand-off (" + s.Refused + ")");
        Assert(s.Accepted && !s.ShownReason && !s.GaveUp, "attempt A ends in a join, no message");
        Assert(s.Log.Contains("retry@4.0"), "attempt A: the first request after the hand-off was refused and retried: " + s.Log);

        // With the ready field the hand-off waits for the host and asks once.
        Sim n = new Sim { ReadyAt = 5.0f, ReloadAt = 3.5f };
        n.Run(30f);
        Assert(n.HandedOff && n.Accepted && n.Sent == 1 && n.Refused == 0, "attempt A with a ready host: one request, no refusal");
    }

    private static void ReplayManualPress()
    {
        // The guest is not armed, presses Join world while the host can ship, is refused for now: armed, retries, joins.
        Sim s = new Sim { ReadyAt = 2.5f, OldHost = true, Armed = false };
        s.HostInWorld = true;
        bool armed, show;
        AckEffect.Of("2", s.Armed, true, out armed, out show);
        s.Armed = armed;
        Assert(s.Armed && !show, "the manual press's refusal arms the auto join");
        s.Run(20f);
        Assert(s.Accepted && !s.ShownReason, "the manual join goes on by itself");
    }

    private static void ReplayFinalRefusal()
    {
        Sim s = new Sim { ReadyAt = 0f, FinalReason = "the host's difficulty has saving turned off", OldHost = true };
        s.Run(20f);
        Assert(s.ShownReason && !s.Armed && !s.Accepted && !s.GaveUp && s.Sent == 1, "a final refusal shows its reason and stops after one request");
    }

    private static void ReplayNeverReady()
    {
        // Ready for 20 s of which the host never accepts: the guest gives up 15 s after the host became ready, not before.
        Sim s = new Sim { ReadyAt = 1e9f, OldHost = false };
        s.Run(60f);
        Assert(!s.GaveUp && s.Sent == 0, "a host that is never ready: quiet wait, no request, no failure");

        Sim t = new Sim { ReadyAt = 0f, ReadyUntil = 0f, OldHost = true };
        t.Run(40f);
        Assert(t.GaveUp && !t.Accepted && t.Sent >= 7, "an old host that never can ship: gives up after the window (" + t.Sent + " requests)");
        Assert(t.Start == 0f, "the window began at the first ready tick");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
