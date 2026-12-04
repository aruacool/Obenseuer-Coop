using System;
using System.Collections.Generic;

// Console tests for PayCore.cs (/pay parsing, wire format and retry ledger). Exit code 1 on any failure.
internal static class Program
{
    private static int failed;

    private static int Main()
    {
        Run("Parse_Oc", Parse_Oc);
        Run("Parse_Rm", Parse_Rm);
        Run("Parse_SpacedName", Parse_SpacedName);
        Run("Parse_Rejects", Parse_Rejects);
        Run("Wire_RoundTrip", Wire_RoundTrip);
        Run("Ledger_Ack_ClearsPending", Ledger_Ack_ClearsPending);
        Run("Ledger_NoAck_RefundsAfterThreeRetries", Ledger_NoAck_RefundsAfterThreeRetries);
        Run("Ledger_DropFor_ReturnsPending", Ledger_DropFor_ReturnsPending);
        Run("Ledger_DuplicateIncoming_AppliesOnce", Ledger_DuplicateIncoming_AppliesOnce);
        Run("Ledger_Begin_KeepsContext", Ledger_Begin_KeepsContext);
        Run("Background_ForcedInLobby_RestoredAfter", Background_ForcedInLobby_RestoredAfter);
        Run("Background_AlreadyOn_LeftAlone", Background_AlreadyOn_LeftAlone);
        Run("Stall_NotCountedAsHostSilence", Stall_NotCountedAsHostSilence);
        Run("Trip_DoorIntoHostScene_UsesTheDoor", Trip_DoorIntoHostScene_UsesTheDoor);
        Console.WriteLine(failed == 0 ? "ALL PASS" : failed + " FAILED");
        return failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e)
        {
            failed++;
            Console.WriteLine("FAIL " + name + ": " + e.Message);
        }
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception(what);
    }

    private static void Parse_Oc()
    {
        string name, error; double amount; bool real;
        Check(PayCommand.TryParse("Jeff 50", out name, out amount, out real, out error), "parse failed: " + error);
        Check(name == "Jeff", "name " + name);
        Check(amount == 50, "amount " + amount);
        Check(!real, "should be OC");
    }

    private static void Parse_Rm()
    {
        string name, error; double amount; bool real;
        Check(PayCommand.TryParse("Jeff 2.5 rm", out name, out amount, out real, out error), "parse failed: " + error);
        Check(name == "Jeff", "name " + name);
        Check(amount == 2.5, "amount " + amount);
        Check(real, "should be RM");
        Check(PayCommand.TryParse("Jeff 1.2 RM", out name, out amount, out real, out error) && amount == 1.2, "RM in tenths, got " + amount);
        Check(PayCommand.TryParse("Jeff 0.1 rm", out name, out amount, out real, out error) && amount == 0.1, "RM minimum 0.1, got " + amount);
        Check(PayCommand.Format(1.2, true) == "1.2 RM" && PayCommand.Format(3, true) == "3 RM" && PayCommand.Format(50, false) == "50 OC", "format");
    }

    private static void Parse_SpacedName()
    {
        string name, error; double amount; bool real;
        Check(PayCommand.TryParse("Lord Boi 10", out name, out amount, out real, out error), "parse failed: " + error);
        Check(name == "Lord Boi", "name '" + name + "'");
        Check(amount == 10 && !real, "amount/currency");
        Check(PayCommand.TryParse("Lord Boi 3 rm", out name, out amount, out real, out error) && name == "Lord Boi" && real, "spaced name with rm");
    }

    private static void Parse_Rejects()
    {
        string[] bad = { "", "Jeff", "Jeff -5", "Jeff 0", "Jeff 1.5", "Jeff 1e9", "Jeff 2000000", "Jeff abc", "50", "Jeff 0.001 rm", "Jeff 200000 rm", "Jeff 0.05 rm", "Jeff 1.25 rm", "Jeff 1.234 rm" };
        foreach (string text in bad)
        {
            string name, error; double amount; bool real;
            bool ok = PayCommand.TryParse(text, out name, out amount, out real, out error);
            Check(!ok, "accepted '" + text + "'");
            Check(!string.IsNullOrEmpty(error), "no error text for '" + text + "'");
        }
    }

    private static void Wire_RoundTrip()
    {
        PayMsg m;
        string pay = PayWire.Pay("7:3", 76561198000000001UL, 76561198000000002UL, 2.5, true);
        Check(PayWire.TryParse(pay, out m), "PAY did not parse: " + pay);
        Check(m.Kind == "PAY" && m.Id == "7:3" && m.From == 76561198000000001UL && m.To == 76561198000000002UL && m.Amount == 2.5 && m.Real, "PAY fields: " + pay);
        string ok = PayWire.Ok("7:3", 1UL, 2UL);
        Check(PayWire.TryParse(ok, out m), "OK did not parse: " + ok);
        Check(m.Kind == "OK" && m.Id == "7:3" && m.From == 1UL && m.To == 2UL, "OK fields: " + ok);
        Check(!PayWire.TryParse("PAY|x", out m), "short PAY parsed");
        Check(!PayWire.TryParse("PAY|1:1|1|2|-5|O", out m), "negative amount parsed");
        Check(!PayWire.TryParse(null, out m), "null parsed");
    }

    private static void Ledger_Ack_ClearsPending()
    {
        PayLedger ledger = new PayLedger();
        string id = ledger.Begin(1UL, 2UL, 50, false, 0f, "c");
        PayPending p;
        Check(ledger.Ack(id, out p), "ack not matched");
        Check(p.To == 2UL && p.Amount == 50 && !p.Real, "pending fields");
        Check(!ledger.Ack(id, out p), "acked twice");
        Check(ledger.Expired(100f).Count == 0, "expired after ack");
    }

    private static void Ledger_NoAck_RefundsAfterThreeRetries()
    {
        PayLedger ledger = new PayLedger();
        ledger.Begin(1UL, 2UL, 50, false, 0f, "c");
        Check(ledger.Resend(5f).Count == 0, "resent too early");
        Check(ledger.Resend(10f).Count == 1, "no resend at 10 s");
        Check(ledger.Expired(10f).Count == 0, "expired at 10 s");
        Check(ledger.Resend(20f).Count == 1, "no resend at 20 s");
        Check(ledger.Resend(30f).Count == 0, "a 4th send at 30 s");
        List<PayPending> gone = ledger.Expired(30f);
        Check(gone.Count == 1 && gone[0].Attempts == 3, "not expired after 3 attempts");
        Check(ledger.Expired(40f).Count == 0, "expired twice");
    }

    private static void Ledger_DropFor_ReturnsPending()
    {
        PayLedger ledger = new PayLedger();
        ledger.Begin(1UL, 2UL, 50, false, 0f, "c");
        ledger.Begin(1UL, 3UL, 5, true, 0f, "c");
        List<PayPending> dropped = ledger.DropFor(2UL);
        Check(dropped.Count == 1 && dropped[0].To == 2UL, "drop for peer 2");
        Check(ledger.DropFor(2UL).Count == 0, "dropped twice");
        Check(ledger.Resend(10f).Count == 1, "the other payment is still pending");
    }

    private static void Ledger_Begin_KeepsContext()
    {
        PayLedger ledger = new PayLedger();
        string id = ledger.Begin(1UL, 2UL, 5, false, 0f, "host9:guest");
        PayPending p;
        Check(ledger.Ack(id, out p) && p.Context == "host9:guest", "context not kept");
    }

    private static void Ledger_DuplicateIncoming_AppliesOnce()
    {
        PayLedger ledger = new PayLedger();
        Check(ledger.FirstTime("9:1"), "first time");
        Check(!ledger.FirstTime("9:1"), "applied twice");
        Check(ledger.FirstTime("9:2"), "another id");
        string a = ledger.Begin(1UL, 2UL, 1, false, 0f, "c");
        string b = ledger.Begin(1UL, 2UL, 1, false, 0f, "c");
        Check(a != b && a.StartsWith("1:"), "ids unique and prefixed with the payer: " + a + " " + b);
    }
    // The game freezes while its window is not in front unless "run in background" is on, and a frozen
    // player sends nothing, so the others see the host leave and the frozen player's body vanish.
    private static void Background_ForcedInLobby_RestoredAfter()
    {
        BackgroundPolicy policy = new BackgroundPolicy();
        Check(policy.Next(false, false) == null, "touched outside a lobby");
        Check(policy.Next(true, false) == true, "not forced on when joining");
        Check(policy.Next(true, true) == null, "set again while already on");
        Check(policy.Next(true, false) == true, "the options menu turned it off and it was not forced back on");
        Check(policy.Next(false, true) == false, "the player's own setting was not restored on leaving");
        Check(policy.Next(false, false) == null, "touched again after leaving");
    }

    private static void Background_AlreadyOn_LeftAlone()
    {
        BackgroundPolicy policy = new BackgroundPolicy();
        Check(policy.Next(true, true) == null, "touched a setting that was already on");
        Check(policy.Next(false, true) == null, "changed on leaving although it was on before");
    }
    // A game that stood still for 22 s (paused while not in front, or a hitch) heard nothing in that time;
    // that is not the host going quiet, so the host's last packet moves forward by the stall.
    private static void Stall_NotCountedAsHostSilence()
    {
        Check(StallClock.Shift(100f, 108f, 130f) == 122f, "a 22 s stall was counted as host silence: " + StallClock.Shift(100f, 108f, 130f));
        Check(StallClock.Shift(100f, 108f, 108.5f) == 100f, "a normal frame moved the host's last packet");
        Check(StallClock.Shift(-1000f, 108f, 130f) == -1000f, "a host never heard from was marked as heard");
        Check(StallClock.Shift(100f, -1f, 130f) == 100f, "the first tick was treated as a stall");
    }
    // Leaving the O Market for the tenement the host stood in put the guest next to the host, not at the
    // market door: a trip into the host's own scene was always sent as "follow the host".
    private static void Trip_DoorIntoHostScene_UsesTheDoor()
    {
        Check(TripRoute.ByEntry("Open Sewer Tenement", "Open Sewer Tenement", "Market_Main"), "a door into the host's scene placed the guest at the host");
        Check(!TripRoute.ByEntry("Open Sewer Tenement", "Open Sewer Tenement", ""), "a trip with no door did not follow the host");
        Check(!TripRoute.ByEntry("Open Sewer Tenement", "Open Sewer Tenement", "NONE"), "the NONE entry was treated as a door");
        Check(!TripRoute.ByEntry("Open Sewer Tenement", "Open Sewer Tenement", null), "a missing entry was treated as a door");
        Check(TripRoute.ByEntry("Interior Tenement O Market", "Open Sewer Tenement", ""), "a trip to another scene did not use the scene's entry");
    }
}
