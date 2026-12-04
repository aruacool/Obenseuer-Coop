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
        Run("Backstory_WalksTheChosenAnswers", Backstory_WalksTheChosenAnswers);
        Run("Backstory_RandomAddictionGoesToThePickedOne", Backstory_RandomAddictionGoesToThePickedOne);
        Run("Backstory_StartingAddictionsOff_SkipsRemovableAnswers", Backstory_StartingAddictionsOff_SkipsRemovableAnswers);
        Run("Backstory_LoopStops", Backstory_LoopStops);
        Run("Backstory_NoQuestions_OneRandomAddiction", Backstory_NoQuestions_OneRandomAddiction);
        Run("Pause_InCoop_TimeKeepsRunning", Pause_InCoop_TimeKeepsRunning);
        Run("OwnBody_HiddenInFirstPerson", OwnBody_HiddenInFirstPerson);
        Run("TradeSnapshot_RoundTrip", TradeSnapshot_RoundTrip);
        Run("TradeSnapshot_RejectsBadText", TradeSnapshot_RejectsBadText);
        Run("TradeSnapshot_WrapsStorage", TradeSnapshot_WrapsStorage);
        Run("TradeSnapshot_HashPart", TradeSnapshot_HashPart);
        Run("TradeSnapshot_ProgressNames", TradeSnapshot_ProgressNames);
        Run("JournalWire_NoteRoundTrip", JournalWire_NoteRoundTrip);
        Run("JournalWire_RecipeRoundTrip", JournalWire_RecipeRoundTrip);
        Run("JournalWire_RejectsBadText", JournalWire_RejectsBadText);
        Run("JournalWire_RecentKeys", JournalWire_RecentKeys);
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
    // A guest who joins on a fresh character gets the addictions of a random new-game backstory.
    private static BackstoryAnswer Answer(int alcohol, int mushroom, int smoking, int gambling, int random, bool canBeDisabled, int next)
    {
        BackstoryAnswer a = new BackstoryAnswer();
        a.Addictions[0] = alcohol;
        a.Addictions[1] = mushroom;
        a.Addictions[2] = smoking;
        a.Addictions[3] = gambling;
        a.Random = random;
        a.CanBeDisabled = canBeDisabled;
        a.Next = next;
        return a;
    }

    private static BackstoryQuestion Question(params BackstoryAnswer[] answers)
    {
        BackstoryQuestion q = new BackstoryQuestion();
        q.Answers.AddRange(answers);
        return q;
    }

    private static void Backstory_WalksTheChosenAnswers()
    {
        List<BackstoryQuestion> qs = new List<BackstoryQuestion>();
        qs.Add(Question(Answer(10, 0, 0, 0, 0, false, -1), Answer(0, 0, 25, 0, 0, false, 1)));
        qs.Add(Question(Answer(0, 0, 0, 40, 0, false, -1)));
        Queue<int> picks = new Queue<int>(new[] { 1, 0 });
        float[] got = Backstory.Roll(qs, false, n => picks.Dequeue());
        Check(got[0] == 0 && got[2] == 25 && got[3] == 40, "totals " + string.Join(",", got));
        Check(picks.Count == 0, "not every question on the path was answered");
    }

    private static void Backstory_RandomAddictionGoesToThePickedOne()
    {
        List<BackstoryQuestion> qs = new List<BackstoryQuestion>();
        qs.Add(Question(Answer(5, 0, 0, 0, 30, false, -1)));
        Queue<int> picks = new Queue<int>(new[] { 0, 3 });
        float[] got = Backstory.Roll(qs, false, n => picks.Dequeue());
        Check(got[0] == 5 && got[3] == 30 && got[1] == 0 && got[2] == 0, "totals " + string.Join(",", got));
    }

    private static void Backstory_StartingAddictionsOff_SkipsRemovableAnswers()
    {
        List<BackstoryQuestion> qs = new List<BackstoryQuestion>();
        qs.Add(Question(Answer(50, 0, 0, 0, 30, true, 1)));
        qs.Add(Question(Answer(0, 20, 0, 0, 0, false, -1)));
        float[] got = Backstory.Roll(qs, true, n => 0);
        Check(got[0] == 0 && got[1] == 20, "the host's Starting Addictions off was not honoured: " + string.Join(",", got));
    }

    private static void Backstory_LoopStops()
    {
        List<BackstoryQuestion> qs = new List<BackstoryQuestion>();
        qs.Add(Question(Answer(1, 0, 0, 0, 0, false, 1)));
        qs.Add(Question(Answer(1, 0, 0, 0, 0, false, 0)));
        float[] got = Backstory.Roll(qs, false, n => 0);
        Check(got[0] == 2, "a question chain that loops was not walked exactly once per question: " + got[0]);
    }

    private static void Backstory_NoQuestions_OneRandomAddiction()
    {
        float[] got = Backstory.Roll(new List<BackstoryQuestion>(), false, n => 2);
        Check(got[2] == Backstory.FallbackLevel && got[0] == 0 && got[1] == 0 && got[3] == 0, "fallback " + string.Join(",", got));
        float[] off = Backstory.Roll(new List<BackstoryQuestion>(), true, n => 2);
        Check(off[2] == 0, "the fallback ignored the host's Starting Addictions off");
    }
    // In co-op the ESC menu must not stop this game's world: the others keep playing.
    private static void Pause_InCoop_TimeKeepsRunning()
    {
        Check(PausePolicy.AfterOpen(true, 1f, 0f) == 1f, "the ESC menu stopped time in co-op");
        Check(PausePolicy.AfterOpen(true, 3f, 0f) == 3f, "a faster game speed was not kept in co-op");
        Check(PausePolicy.AfterOpen(false, 1f, 0f) == 0f, "single player no longer pauses");
    }
    // The game hides the player's own body in first person once, when the view changes; a look written to
    // the body later (the co-op look pin) rebuilds its parts visible, so players saw their own model.
    private static void TradeSnapshot_RoundTrip()
    {
        TradeSnapshot plain = new TradeSnapshot { Money = 1234.57f, Balance = -310 };
        TradeSnapshot back = TradeSnapshot.Decode(plain.Encode());
        Check(back != null, "a valid snapshot did not decode");
        Check(back.Money == 1234.57f, "the trader cash changed on the way: " + back.Money);
        Check(back.Balance == -310, "the trade balance changed on the way: " + back.Balance);
        Check(!back.HasFurniture, "a counter with no furniture shop came back with one");
        TradeSnapshot furn = new TradeSnapshot { Money = 0f, Balance = 7, HasFurniture = true, FurnitureOc = 450, FurnitureRm = 12 };
        TradeSnapshot furnBack = TradeSnapshot.Decode(furn.Encode());
        Check(furnBack != null && furnBack.HasFurniture && furnBack.FurnitureOc == 450 && furnBack.FurnitureRm == 12, "the furniture shop cash was lost");
    }

    private static void TradeSnapshot_RejectsBadText()
    {
        Check(TradeSnapshot.Decode(null) == null, "null decoded");
        Check(TradeSnapshot.Decode("") == null, "empty text decoded");
        Check(TradeSnapshot.Decode("v2|1|0|0|0|0") == null, "an unknown version decoded");
        Check(TradeSnapshot.Decode("v1|1|0|0|0") == null, "a short snapshot decoded");
        Check(TradeSnapshot.Decode("v1|NaN|0|0|0|0") == null, "NaN cash decoded");
        Check(TradeSnapshot.Decode("v1|Infinity|0|0|0|0") == null, "infinite cash decoded");
        Check(TradeSnapshot.Decode("v1|-5|0|0|0|0") == null, "negative cash decoded");
        Check(TradeSnapshot.Decode("v1|5|0|0|-1|0") == null, "negative furniture cash decoded");
        Check(TradeSnapshot.Decode("v1|5|x|0|0|0") == null, "a broken balance decoded");
    }

    private static void TradeSnapshot_WrapsStorage()
    {
        string json = "{\"slots\":[1,2,3]}\nline two";
        string snap = new TradeSnapshot { Money = 50f, Balance = 3 }.Encode();
        string wrapped = TradeSnapshot.Wrap(json, snap);
        Check(TradeSnapshot.IsWrapped(wrapped), "a wrapped state was not recognised");
        string outSnap;
        string outJson = TradeSnapshot.Unwrap(wrapped, out outSnap);
        Check(outJson == json, "the storage json changed in the wrap");
        Check(outSnap == snap, "the snapshot changed in the wrap");
        string plainSnap;
        Check(TradeSnapshot.Unwrap(json, out plainSnap) == json && plainSnap == null, "a plain storage state was not passed through");
        string badSnap;
        Check(TradeSnapshot.Unwrap(TradeSnapshot.Mark + "!!notbase64", out badSnap) == null, "a broken wrap was accepted");
    }

    private static void TradeSnapshot_HashPart()
    {
        Check(new TradeSnapshot { Money = 12.345f, Balance = 4 }.HashPart() == "|T:1235:4", "the hash part was " + new TradeSnapshot { Money = 12.345f, Balance = 4 }.HashPart());
        Check(new TradeSnapshot { Money = 1f, Balance = 0, HasFurniture = true, FurnitureOc = 9, FurnitureRm = 2 }.HashPart() == "|T:100:0:9:2", "the furniture cash is not in the hash part");
        Check(new TradeSnapshot { Money = 1f }.HashPart() != new TradeSnapshot { Money = 1.01f }.HashPart(), "a cash change of one cent did not change the hash part");
    }

    private static void TradeSnapshot_ProgressNames()
    {
        string name = TradeSnapshot.ProgressName("coopc-abc-1f2e");
        Check(TradeSnapshot.IsProgressName(name), "a progress blob name was not recognised");
        Check(!TradeSnapshot.IsProgressName("coopc-abc-1f2e"), "a final state blob name was taken for progress");
        Check(!TradeSnapshot.IsProgressName(null), "null was taken for progress");
    }

    private static void JournalWire_NoteRoundTrip()
    {
        string text = JournalWire.Note("Assets/Notes/Deekula/Letter 3.asset");
        JournalMsg m;
        Check(JournalWire.TryParse(text, out m), "a note message did not parse");
        Check(m.Kind == JournalWire.KindNote && m.Path == "Assets/Notes/Deekula/Letter 3.asset", "the note path changed on the way: " + m.Path);
        Check(JournalWire.Note("a|b") == null && JournalWire.Note("") == null && JournalWire.Note(null) == null, "a note path that cannot travel was built");
    }

    private static void JournalWire_RecipeRoundTrip()
    {
        JournalMsg m;
        Check(JournalWire.TryParse(JournalWire.Recipe(412, false), out m) && m.Kind == JournalWire.KindRecipe && m.RecipeId == 412 && !m.Learned, "a collected recipe did not travel");
        Check(JournalWire.TryParse(JournalWire.Recipe(0, true), out m) && m.RecipeId == 0 && m.Learned, "a learned recipe with id 0 did not travel");
    }

    private static void JournalWire_RejectsBadText()
    {
        JournalMsg m;
        Check(!JournalWire.TryParse(null, out m), "null parsed");
        Check(!JournalWire.TryParse("N|", out m), "an empty note path parsed");
        Check(!JournalWire.TryParse("N|" + new string('x', 400), out m), "an over-long note path parsed");
        Check(!JournalWire.TryParse("R|-1|0", out m), "a negative recipe id parsed");
        Check(!JournalWire.TryParse("R|12|2", out m), "a bad learned flag parsed");
        Check(!JournalWire.TryParse("R|12", out m), "a short recipe message parsed");
        Check(!JournalWire.TryParse("X|1", out m), "an unknown kind parsed");
    }

    private static void JournalWire_RecentKeys()
    {
        RecentKeys keys = new RecentKeys(5f, 3);
        Check(!keys.Seen("a", 0f), "a new key was taken as seen");
        Check(keys.Seen("a", 4f), "a key inside the window was not seen");
        Check(!keys.Seen("a", 10f), "a key past the window was still seen");
        keys.Seen("b", 10f);
        keys.Seen("c", 10f);
        keys.Seen("d", 10f);
        Check(keys.Count <= 3, "the recent keys grew past their cap: " + keys.Count);
    }

    private static void OwnBody_HiddenInFirstPerson()
    {
        Check(OwnBodyPolicy.ShouldHide(true, false, 12), "a visible own body in first person was left visible");
        Check(!OwnBodyPolicy.ShouldHide(true, false, 0), "an already hidden body was hidden again");
        Check(!OwnBodyPolicy.ShouldHide(false, false, 12), "the body was hidden in third person");
        Check(!OwnBodyPolicy.ShouldHide(true, true, 12), "the body was hidden while the game had taken the controls (chair, ladder)");
    }
}
