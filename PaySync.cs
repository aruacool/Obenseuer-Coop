using System;
using System.Collections.Generic;
using ObenseuerCore;
using UnityEngine;

// /pay: send money to another player. Everything goes through the host, like chat:
// the payer takes the money first, the recipient adds it once per payment id and answers OK,
// and the payer refunds when no OK arrives after PayLedger.MaxAttempts sends or the recipient leaves.
internal static class PaySync
{
    public const string Channel = "pay";
    private const string MainMenu = "Main Menu";
    private static readonly PayLedger ledger = new PayLedger();
    private static readonly Dictionary<string, string> outgoing = new Dictionary<string, string>();

    public static void Command(string rest)
    {
        try
        {
            string who;
            double amount;
            bool real;
            string error;
            if (!PayCommand.TryParse(rest, out who, out amount, out real, out error))
            {
                CoopChat.Note(error);
                return;
            }
            Money money = Money.instance;
            if (!Session.IsInLobby || !Ready())
            {
                CoopChat.Note("You can only pay someone while you are in the world.");
                return;
            }
            int matches;
            ulong to = CoopChat.FindPeer(who, out matches);
            if (matches == 0)
            {
                CoopChat.Note("No player called " + who + " is in the lobby.");
                return;
            }
            if (matches > 1)
            {
                CoopChat.Note("More than one player matches " + who + ". Use the last digits of their id, like #1234.");
                return;
            }
            if (to == Session.Me)
            {
                CoopChat.Note("You cannot pay yourself.");
                return;
            }
            string area = Session.AreaOf(to);
            if (string.IsNullOrEmpty(area) || area == MainMenu)
            {
                CoopChat.Note(Session.DisplayName(to) + " is not in the world right now.");
                return;
            }
            double have = real ? money.RMoneyAmount : money.OCMoneyAmount;
            if (have < amount)
            {
                CoopChat.Note("You do not have " + PayCommand.Format(amount, real) + ".");
                return;
            }
            // Send what the wallet really lost: the game keeps OC whole and RM in tenths.
            double before = real ? money.RMoneyAmount : money.OCMoneyAmount;
            money.RemoveMoney((float)amount, real);
            double after = real ? money.RMoneyAmount : money.OCMoneyAmount;
            amount = Math.Round(before - after, 1);
            if (amount <= 0)
            {
                CoopChat.Note("Nothing was taken from your wallet, so nothing was sent.");
                return;
            }
            string id = ledger.Begin(Session.Me, to, amount, real, Time.unscaledTime, Context());
            string text = PayWire.Pay(id, Session.Me, to, amount, real);
            outgoing[id] = text;
            CoopLog.Log.Info("coop: pay: sent " + PayCommand.Format(amount, real) + " to " + to + " (" + id + ")");
            GuestProfile.AfterTransfer();
            Route(to, text);
        }
        catch (Exception e)
        {
            CoopLog.Once("PaySync.Command", e);
        }
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.IsInLobby || !Session.Peers.Contains(from)) return;
            PayMsg m;
            if (!PayWire.TryParse(text, out m)) return;
            if (!Session.IsHost)
            {
                if (from != Session.HostId) return;
                Process(m);
                return;
            }
            if (m.Kind == "PAY")
            {
                if (m.From != from) return;
                if (m.To == Session.Me) Process(m);
                else if (Session.Peers.Contains(m.To)) Session.Send(m.To, Channel, text, true);
                return;
            }
            if (m.To != from) return;
            if (m.From == Session.Me) Process(m);
            else if (Session.Peers.Contains(m.From)) Session.Send(m.From, Channel, text, true);
        }
        catch (Exception e)
        {
            CoopLog.Once("PaySync.Handle", e);
        }
    }

    public static void Tick()
    {
        try
        {
            if (!Ready()) return;
            float now = Time.unscaledTime;
            string here = Context();
            foreach (PayPending p in ledger.Resend(now))
            {
                string text;
                if (p.Context != here || !outgoing.TryGetValue(p.Id, out text)) continue;
                CoopLog.Log.Info("coop: pay: no answer to " + p.Id + ", sending again (attempt " + p.Attempts + ")");
                Route(p.To, text);
            }
            foreach (PayPending p in ledger.Expired(now)) Refund(p, "no answer");
            if (!Session.IsInLobby) return;
            List<ulong> members = Session.Peers;
            foreach (ulong peer in ledger.PendingPeers())
            {
                if (members.Contains(peer)) continue;
                foreach (PayPending p in ledger.DropFor(peer)) Refund(p, "the player left");
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("PaySync.Tick", e);
        }
    }

    private static void Process(PayMsg m)
    {
        if (m.Kind == "PAY") Receive(m);
        else Answered(m);
    }

    private static void Receive(PayMsg m)
    {
        if (m.To != Session.Me) return;
        Money money = Money.instance;
        if (!Ready()) return;
        if (ledger.FirstTime(m.Id))
        {
            money.AddMoney((float)m.Amount, m.Real);
            CoopChat.Note(Session.DisplayName(m.From) + " paid you " + PayCommand.Format(m.Amount, m.Real) + ".");
            CoopLog.Log.Info("coop: pay: received " + PayCommand.Format(m.Amount, m.Real) + " from " + m.From + " (" + m.Id + ")");
            GuestProfile.AfterTransfer();
        }
        else
        {
            CoopLog.Log.Info("coop: pay: " + m.Id + " arrived again, answered without paying twice");
        }
        Route(m.From, PayWire.Ok(m.Id, m.From, m.To));
    }

    private static void Answered(PayMsg m)
    {
        if (m.From != Session.Me) return;
        PayPending p;
        if (!ledger.Ack(m.Id, out p)) return;
        outgoing.Remove(p.Id);
        CoopChat.Note("You paid " + Session.DisplayName(p.To) + " " + PayCommand.Format(p.Amount, p.Real) + ".");
        CoopLog.Log.Info("coop: pay: " + p.Id + " confirmed");
    }

    private static void Refund(PayPending p, string why)
    {
        outgoing.Remove(p.Id);
        if (p.Context != Context())
        {
            // The money was taken in another world (the payer left that session); refunding here would
            // put it in the wrong save or duplicate it if the recipient already has it.
            CoopLog.Log.Info("coop: pay: " + p.Id + " (" + PayCommand.Format(p.Amount, p.Real) + " to " + p.To + ") is unresolved, it was paid from another world, not refunded here (" + why + ")");
            return;
        }
        Money money = Money.instance;
        if (money != null) money.AddMoney((float)p.Amount, p.Real);
        CoopChat.Note("Payment to " + Session.DisplayName(p.To) + " failed, refunded.");
        CoopLog.Log.Info("coop: pay: refunded " + PayCommand.Format(p.Amount, p.Real) + " of " + p.Id + ", " + why);
        GuestProfile.AfterTransfer();
    }

    // Money can be applied only in a loaded world: during a load the save would overwrite the wallet.
    private static bool Ready()
    {
        if (Money.instance == null || !Session.LocalInWorld) return false;
        if (SaveData.Busy || SaveController.Loading) return false;
        return !GuestSession.InHostWorld || GuestSession.Loaded;
    }

    // Which world the wallet belongs to right now: the lobby host plus our role in it.
    private static string Context()
    {
        string role = GuestSession.InHostWorld ? "guest" : (Session.IsHost ? "host" : "own");
        return Session.HostId.ToString() + ":" + role;
    }

    // Guests talk only to the host; the host sends straight to the target.
    private static void Route(ulong target, string text)
    {
        if (Session.IsHost)
        {
            Session.Send(target, Channel, text, true);
            return;
        }
        Session.Send(Session.HostId, Channel, text, true);
    }
}
