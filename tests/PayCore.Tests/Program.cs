using System;
using System.Collections.Generic;

// Console tests for PayCore.cs (/pay parsing, wire format and retry ledger). Exit code 1 on any failure.
internal static class Program
{
    private static int failed;

    private static int Main()
    {
        Run("ProfileReceipts_Checkpoints", ProfileReceiptsTests.Run);
        Run("RenovationLedger_Transitions", RenovationLedgerTests.Run);
        Run("TenementWire_Snapshots", TenementWireTests.Run);
        Run("RentSplit_OnlyRentCredits", RentSplit_OnlyRentCredits);
        Run("RentWire_ValidatesMessages", RentWire_ValidatesMessages);
        Run("RentLedger_DeduplicatesAndAuthenticates", RentLedger_DeduplicatesAndAuthenticates);
        Run("RentBatch_StableAndConserving", RentBatch_StableAndConserving);
        Run("RentBatch_RejectsInvalid", RentBatch_RejectsInvalid);
        Run("RentSplit_ConservesAndRejectsInvalid", RentSplit_ConservesAndRejectsInvalid);
        Run("TenantWireTests", TenantWireTests.Run);
        Run("RenovationWireTests", RenovationWireTests.Run);
        Run("RenovationGuestJournalTests", RenovationGuestJournalTests.Run);
        Run("RentJournalTests", RentJournalTests.Run);
        Run("LendWireTests", LendWireTests.Run);
        Run("GroupTalkLiveWireTests", GroupTalkLiveWireTests.Run);
        Run("LightDamperTests", LightDamperTests.Run);
        Run("PredictionBookTests", PredictionBookTests.Run);
        Run("DeathPenaltyRuleTests", DeathPenaltyRuleTests.Run);
        Run("RelayAllowTests", RelayAllowTests.Run);
        Run("ClockStepTests", ClockStepTests.Run);
        Run("LeaveConfirmTests", LeaveConfirmTests.Run);
        Run("RestRuleTests", RestRuleTests.Run);
        Run("BedPlaceTests", BedPlaceTests.Run);
        Run("EmoteTests", EmoteTests.Run);
        Run("NpcGlideTests", NpcGlideTests.Run);
        Run("MailWireTests", MailWireTests.Run);
        Run("TalkScriptTests", TalkScriptTests.Run);
        Run("ContainerBudgetTests", ContainerBudgetTests.Run);
        Run("JoinRuleTests", JoinRuleTests.Run);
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
        Run("GroupTalkWire_RoundTrips", GroupTalkWire_RoundTrips);
        Run("GroupTalkWire_CleansAndCaps", GroupTalkWire_CleansAndCaps);
        Run("GroupTalkWire_RejectsBad", GroupTalkWire_RejectsBad);
        Run("GroupTalkVote_AllYesGoes", GroupTalkVote_AllYesGoes);
        Run("GroupTalkVote_NoCancels", GroupTalkVote_NoCancels);
        Run("GroupTalkVote_TimeoutCancels", GroupTalkVote_TimeoutCancels);
        Run("GroupTalkVote_LeaverCancels", GroupTalkVote_LeaverCancels);
        Run("GroupTalkVote_IgnoresStrangers", GroupTalkVote_IgnoresStrangers);
        Run("GroupTalkVote_StarterGrace", GroupTalkVote_StarterGrace);
        Run("GroupTalkVote_ApprovedPassWindow", GroupTalkVote_ApprovedPassWindow);
        Run("GroupTalkGate_Missing", GroupTalkGate_Missing);
        Run("QuestTalkRules_Counts", QuestTalkRules_Counts);
        Run("StashWire_RoundTrips", StashWire_RoundTrips);
        Run("StashWire_RejectsBad", StashWire_RejectsBad);
        Run("StashWire_HashStable", StashWire_HashStable);
        Run("StashDiff_PlainAmounts", StashDiff_PlainAmounts);
        Run("StashDiff_IgnoresStored", StashDiff_IgnoresStored);
        Run("StashDiff_StoredKeys", StashDiff_StoredKeys);
        Run("StashWire_StoredAnswer", StashWire_StoredAnswer);
        Run("StoreWire_RoundTrips", StoreWire_RoundTrips);
        Run("StoreWire_RejectsBad", StoreWire_RejectsBad);
        Run("StoreWire_BlobNames", StoreWire_BlobNames);
        Run("NpcLookText_RoundTrips", NpcLookText_RoundTrips);
        Run("NpcLookText_RejectsBad", NpcLookText_RejectsBad);
        Run("BodyChoices_RoundTrips", BodyChoices_RoundTrips);
        Run("BodyChoices_SkipsBad", BodyChoices_SkipsBad);
        Run("NpcList_Filter", NpcList_Filter);
        Run("PlantWire_RoundTrips", PlantWire_RoundTrips);
        Run("PlantWire_RejectsBad", PlantWire_RejectsBad);
        Run("MachineWire_RoundTrips", MachineWire_RoundTrips);
        Run("MachineWire_RejectsBad", MachineWire_RejectsBad);
        Console.WriteLine(failed == 0 ? "ALL PASS" : failed + " FAILED");
        return failed == 0 ? 0 : 1;
    }

    private static void RentSplit_OnlyRentCredits()
    {
        Check(RentSplit.IsRentCredit(0, false) && RentSplit.IsRentCredit(1, true), "rent OC and RM credits");
        Check(!RentSplit.IsRentCredit(2, false), "utility payment must not be split");
        Check(!RentSplit.IsRentCredit(0, true) && !RentSplit.IsRentCredit(1, false), "unexpected call order refused");
    }

    private static void RentWire_ValidatesMessages()
    {
        RentMessage msg;
        Check(RentWire.TryParse(RentWire.Payment("123abc", 42, 3, 7), out msg), "payment parses");
        Check(msg.Id == "123abc" && msg.Peer == 42 && msg.Oc == 3 && msg.RmTenths == 7 && !msg.Ack, "payment fields");
        Check(RentWire.TryParse(RentWire.Ack("123abc", 42), out msg) && msg.Ack, "ack parses");
        Check(!RentWire.TryParse("RENT|id|42|-1|0", out msg), "negative rejected");
        Check(!RentWire.TryParse("RENT|a|0|1|0", out msg), "invalid peer rejected");
        Check(!RentWire.TryParse("RENT|a|42|0|0", out msg), "empty payment rejected");
        Check(!RentWire.TryParse("ACK|bad id|42", out msg), "bad id rejected");
    }

    private static void RentLedger_DeduplicatesAndAuthenticates()
    {
        RentLedger l = new RentLedger();
        Check(l.Add("abc", 7, 5, 1), "payment enqueued");
        Check(!l.Add("abc", 7, 5, 1), "duplicate id refused");
        Check(!l.Acknowledge("abc", 8) && l.PendingCount == 1, "wrong peer cannot acknowledge");
        Check(l.Acknowledge("abc", 7) && l.PendingCount == 0, "recipient can acknowledge");
        Check(l.FirstDelivery("abc") && !l.FirstDelivery("abc"), "payment is applied once");
    }

    private static void RentBatch_StableAndConserving()
    {
        List<RentShare> shares = RentBatch.Plan(10, 7, new ulong[] { 7, 3, 5 });
        Check(shares != null && shares.Count == 3, "three shares");
        Check(shares[0].Peer == 3 && shares[0].Oc == 4 && shares[0].RmTenths == 3, "lowest id receives remainder");
        Check(shares[1].Peer == 5 && shares[1].Oc == 3 && shares[1].RmTenths == 2, "middle share");
        Check(shares[2].Peer == 7 && shares[2].Oc == 3 && shares[2].RmTenths == 2, "final share");
    }

    private static void RentBatch_RejectsInvalid()
    {
        Check(RentBatch.Plan(-1, 0, new ulong[] { 1 }) == null, "negative rent");
        Check(RentBatch.Plan(1, 0, new ulong[] { 1, 1 }) == null, "duplicate player");
        Check(RentBatch.Plan(1, 0, new ulong[] { 0 }) == null, "zero player id");
        Check(RentBatch.Plan(1, 0, new ulong[0]) == null, "no players");
    }

    private static void RentSplit_ConservesAndRejectsInvalid()
    {
        Check(RentSplit.Share(10, 3, 0) == 4, "first gets remainder");
        Check(RentSplit.Share(10, 3, 1) == 3 && RentSplit.Share(10, 3, 2) == 3, "all shares add to total");
        Check(RentSplit.Share(2, 4, 3) == 0, "small rent is shared without creating money");
        Check(RentSplit.Share(-1, 2, 0) == -1 && RentSplit.Share(1, 0, 0) == -1 && RentSplit.Share(1, 2, 2) == -1, "invalid input refused");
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
        // The framework refuses blob names over 32 characters, so the longest container name (a key tag of 16 hex
        // and a lock tag of 4) must still fit once it becomes a trade-progress name.
        string longest = ContainerBlobNames.Of("0123456789abcdef", "1f2e");
        Check(ContainerBlobNames.Fits(longest), "the longest container blob name does not fit: " + longest);
        Check(ContainerBlobNames.Fits(TradeSnapshot.ProgressName(longest)), "the trade progress name does not fit: " + TradeSnapshot.ProgressName(longest));
        Check(!ContainerBlobNames.Fits("cont-state-0123456789abcdef-1f2e-p"), "a 34-character name was taken as fitting");
        Check(!ContainerBlobNames.Fits("bad name"), "a name with a space was taken as fitting");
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

    private static GroupTalkMsg ParseOk(string raw)
    {
        GroupTalkMsg m;
        Check(GroupTalkWire.TryParse(raw, out m), "did not parse: " + raw);
        return m;
    }

    private static void GroupTalkWire_RoundTrips()
    {
        GroupTalkMsg m = ParseOk(GroupTalkWire.Req(7, "npc:Jeff", "Jeff Intro"));
        Check(m.Kind == "GTREQ" && m.Id == 7 && m.Npc == "npc:Jeff" && m.Title == "Jeff Intro", "req");
        m = ParseOk(GroupTalkWire.Ask(8, 76561198043679121UL, "npc:Jeff", "Jeff"));
        Check(m.Kind == "GTASK" && m.Id == 8 && m.Starter == 76561198043679121UL && m.Npc == "npc:Jeff" && m.Label == "Jeff", "ask");
        m = ParseOk(GroupTalkWire.Ans(8, true));
        Check(m.Kind == "GTANS" && m.Yes, "ans yes");
        Check(!ParseOk(GroupTalkWire.Ans(8, false)).Yes, "ans no");
        m = ParseOk(GroupTalkWire.Go(9, 5UL, "npc:Jeff"));
        Check(m.Kind == "GTGO" && m.Id == 9 && m.Starter == 5UL && m.Npc == "npc:Jeff", "go");
        m = ParseOk(GroupTalkWire.Cancel(9, "Bob said no"));
        Check(m.Kind == "GTCANCEL" && m.Reason == "Bob said no", "cancel");
        m = ParseOk(GroupTalkWire.Deny(9, "busy"));
        Check(m.Kind == "GTDENY" && m.Reason == "busy", "deny");
        m = ParseOk(GroupTalkWire.Line(9, 3, "Jeff", "npc:Jeff", "Hello there, friend."));
        Check(m.Kind == "GTLINE" && m.Seq == 3 && m.Speaker == "Jeff" && m.Npc == "npc:Jeff" && m.Text == "Hello there, friend.", "line");
        m = ParseOk(GroupTalkWire.Menu(9, 4, new List<string> { "Yes", "No", "Maybe" }, new List<bool> { true, false, true }));
        Check(m.Kind == "GTMENU" && m.Seq == 4 && m.Answers.Count == 3 && m.Answers[2] == "Maybe", "menu answers");
        Check(m.Enabled[0] && !m.Enabled[1] && m.Enabled[2], "menu enabled");
        m = ParseOk(GroupTalkWire.Pick(9, 4, 2));
        Check(m.Kind == "GTPICK" && m.Seq == 4 && m.Index == 2, "pick");
        m = ParseOk(GroupTalkWire.End(9));
        Check(m.Kind == "GTEND" && m.Id == 9, "end");
        m = ParseOk(GroupTalkWire.Line(9, 5, "", "npc:Jeff", ""));
        Check(m.Speaker == "" && m.Text == "", "empty line");
    }

    private static void GroupTalkWire_CleansAndCaps()
    {
        GroupTalkMsg m = ParseOk(GroupTalkWire.Line(1, 1, "Je|ff", "npc:Jeff", "a|b\nc\rd"));
        Check(m.Speaker == "Je/ff", "speaker " + m.Speaker);
        Check(m.Text == "a/b c d", "text " + m.Text);
        m = ParseOk(GroupTalkWire.Line(1, 1, "Jeff", "npc:Jeff", new string('x', 500)));
        Check(m.Text.Length == GroupTalkWire.MaxText, "text cap " + m.Text.Length);
        List<string> many = new List<string>();
        List<bool> on = new List<bool>();
        for (int i = 0; i < 12; i++) { many.Add("a" + i); on.Add(true); }
        m = ParseOk(GroupTalkWire.Menu(1, 1, many, on));
        Check(m.Answers.Count == GroupTalkWire.MaxAnswers, "menu cap " + m.Answers.Count);
    }

    private static void GroupTalkWire_RejectsBad()
    {
        GroupTalkMsg m;
        Check(!GroupTalkWire.TryParse("", out m), "empty");
        Check(!GroupTalkWire.TryParse(null, out m), "null");
        Check(!GroupTalkWire.TryParse("GTGO", out m), "bare kind");
        Check(!GroupTalkWire.TryParse("GTGO|x|1|n", out m), "bad id");
        Check(!GroupTalkWire.TryParse("NOPE|1", out m), "unknown kind");
        Check(!GroupTalkWire.TryParse("GTMENU|1|1|3|a|1|b|1", out m), "menu count mismatch");
        Check(!GroupTalkWire.TryParse("GTANS|1|2", out m), "bad yes flag");
        Check(!GroupTalkWire.TryParse("GTPICK|1|1|-1", out m), "negative pick");
    }

    private static string NameOf(ulong id)
    {
        return id == 2UL ? "Bob" : id == 3UL ? "Cat" : "P" + id;
    }

    private static GroupTalkVote NewVote()
    {
        return new GroupTalkVote(1, 1UL, "npc:Jeff", new List<ulong> { 2UL, 3UL }, 100f, 30f, NameOf);
    }

    private static void GroupTalkVote_AllYesGoes()
    {
        GroupTalkVote v = NewVote();
        Check(v.State == VoteState.Pending, "pending at start");
        v.Answer(2UL, true);
        Check(v.State == VoteState.Pending, "pending after one yes");
        v.Answer(3UL, true);
        Check(v.State == VoteState.Go, "go after all yes");
    }

    private static void GroupTalkVote_NoCancels()
    {
        GroupTalkVote v = NewVote();
        v.Answer(3UL, true);
        v.Answer(2UL, false);
        Check(v.State == VoteState.Cancel, "cancel");
        Check(v.Reason == "Bob said no", "reason " + v.Reason);
        v.Answer(2UL, true);
        Check(v.State == VoteState.Cancel, "a cancel is final");
    }

    private static void GroupTalkVote_TimeoutCancels()
    {
        GroupTalkVote v = NewVote();
        v.Answer(3UL, true);
        v.Tick(129.9f);
        Check(v.State == VoteState.Pending, "still pending before 30s");
        v.Tick(130.1f);
        Check(v.State == VoteState.Cancel, "cancel after 30s");
        Check(v.Reason == "Bob didn't answer", "reason " + v.Reason);
    }

    private static void GroupTalkVote_LeaverCancels()
    {
        GroupTalkVote v = NewVote();
        v.Left(2UL);
        Check(v.State == VoteState.Cancel && v.Reason == "Bob left", "reason " + v.Reason);
        GroupTalkVote s = NewVote();
        s.Left(1UL);
        Check(s.State == VoteState.Cancel && s.Reason == "P1 left", "starter left: " + s.Reason);
    }

    private static void GroupTalkVote_IgnoresStrangers()
    {
        GroupTalkVote v = NewVote();
        v.Answer(9UL, false);
        v.Left(9UL);
        Check(v.State == VoteState.Pending, "a stranger changes nothing");
    }

    private static void GroupTalkVote_StarterGrace()
    {
        GroupTalkLive live = new GroupTalkLive(1, 1UL, "npc:Jeff", 100f);
        Check(live.LetsStart(1UL, 101f), "live starter");
        Check(!live.LetsStart(2UL, 101f), "not a watcher");
        live.Ended(200f);
        Check(live.LetsStart(1UL, 210f), "10s after end");
        Check(!live.LetsStart(1UL, 216f), "16s after end");
    }

    private static void GroupTalkVote_ApprovedPassWindow()
    {
        GroupTalkLive live = new GroupTalkLive(1, 1UL, "npc:Jeff", 100f);
        live.Touch(200f);
        Check(!live.Stale(319f, 120f), "119s silent is not stale");
        Check(live.Stale(321f, 120f), "121s silent is stale");
    }

    private static void GroupTalkGate_Missing()
    {
        List<KeyValuePair<string, string>> all = new List<KeyValuePair<string, string>>();
        all.Add(new KeyValuePair<string, string>("LordBoi", "OMarket"));
        all.Add(new KeyValuePair<string, string>("Bob", "OMarket"));
        Check(GroupTalkGate.Missing("OMarket", all) == null, "all here");
        all.Add(new KeyValuePair<string, string>("Cat", "Tenement"));
        all.Add(new KeyValuePair<string, string>("Dan", null));
        string text = GroupTalkGate.Missing("OMarket", all);
        Check(text == "Everyone needs to be in OMarket. Missing: Cat (Tenement), Dan (somewhere else)", "text " + text);
    }

    private static void QuestTalkRules_Counts()
    {
        Check(!QuestTalkRules.Counts(true, false, true, true, true), "done never counts");
        Check(QuestTalkRules.Counts(true, true, false, false, false), "active counts");
        Check(QuestTalkRules.Counts(false, false, false, true, false), "a new start counts");
        Check(QuestTalkRules.Counts(true, false, false, false, true), "activating a known task counts");
        Check(!QuestTalkRules.Counts(false, false, false, false, false), "nothing happens");
        Check(!QuestTalkRules.Counts(true, false, false, true, false), "createNewTask on a known inactive task does nothing");
    }

    private static StashEntry Plain(string id, int amount)
    {
        return StashEntry.Plain(id, 0, 0, amount);
    }

    private static StashMsg StashOk(string raw)
    {
        StashMsg m;
        Check(StashWire.TryParse(raw, out m), "did not parse: " + raw);
        return m;
    }

    private static void StashWire_RoundTrips()
    {
        StashMsg m = StashOk(StashWire.Add(StashEntry.Plain("chair_01", 2, 1, 3)));
        Check(m.Kind == "SADD" && m.Entry.Id == "chair_01" && m.Entry.Skin == 2 && m.Entry.Alt == 1 && m.Entry.Amount == 3, "add");
        m = StashOk(StashWire.Remove(Plain("chair_01", 1)));
        Check(m.Kind == "SREM" && m.Entry.Amount == 1, "remove");
        List<StashEntry> all = new List<StashEntry> { Plain("chair_01", 2), StashEntry.Stored("fridge", 1, 0, "guid-1") };
        m = StashOk(StashWire.Snap(7, all));
        Check(m.Kind == "SSNAP" && m.Rev == 7 && m.Entries.Count == 2, "snap count");
        Check(!m.Entries[0].IsStored && m.Entries[0].Amount == 2, "snap plain");
        Check(m.Entries[1].IsStored && m.Entries[1].Key == "guid-1" && m.Entries[1].Skin == 1, "snap stored");
        Check(StashOk(StashWire.Hello()).Kind == "SHELLO", "hello");
        m = StashOk(StashWire.Place(5, "guid-1", "mgr-9", new float[] { 1.5f, -2f, 3f }, new float[] { 0f, 0.7071f, 0f, 0.7071f }, new float[] { 0f, 0f, 0f, 1f }));
        Check(m.Kind == "SPLACE" && m.ReqId == 5 && m.Key == "guid-1" && m.Manager == "mgr-9", "place ids");
        Check(m.Pos[0] == 1.5f && m.Pos[1] == -2f && m.Rot[1] == 0.7071f && m.Child[3] == 1f, "place numbers");
        m = StashOk(StashWire.Ack(5, false, "not in the stash"));
        Check(m.Kind == "SACK" && m.ReqId == 5 && !m.Ok && m.Reason == "not in the stash", "ack");
        Check(StashOk(StashWire.Snap(1, new List<StashEntry>())).Entries.Count == 0, "empty snap");
    }

    private static void StashWire_RejectsBad()
    {
        StashMsg m;
        Check(!StashWire.TryParse("", out m), "empty");
        Check(!StashWire.TryParse("SADD|chair|0|0|0", out m), "zero amount");
        Check(!StashWire.TryParse("SADD|chair|x|0|1", out m), "bad skin");
        Check(!StashWire.TryParse("SADD||0|0|1", out m), "empty id");
        Check(!StashWire.TryParse("SSNAP|1|2|P|a|0|0|1", out m), "snap count mismatch");
        Check(!StashWire.TryParse("SSNAP|1|1|Q|a|0|0|1", out m), "bad entry kind");
        Check(!StashWire.TryParse("SPLACE|1|k|m|1|2|3|0|0|0|1|0|0|0", out m), "short place");
        Check(!StashWire.TryParse("SPLACE|1|k|m|NaN|2|3|0|0|0|1|0|0|0|1", out m), "NaN place");
        Check(!StashWire.TryParse("NOPE|1", out m), "unknown");
    }

    private static void StashWire_HashStable()
    {
        List<StashEntry> a = new List<StashEntry> { Plain("b", 1), Plain("a", 2), StashEntry.Stored("f", 0, 0, "k") };
        List<StashEntry> b = new List<StashEntry> { StashEntry.Stored("f", 0, 0, "k"), Plain("a", 2), Plain("b", 1) };
        Check(StashWire.Hash(a) == StashWire.Hash(b), "order does not matter");
        b[1] = Plain("a", 3);
        Check(StashWire.Hash(a) != StashWire.Hash(b), "amount matters");
    }

    private static void StashDiff_PlainAmounts()
    {
        List<StashEntry> local = new List<StashEntry> { Plain("a", 2), Plain("b", 1) };
        List<StashEntry> host = new List<StashEntry> { Plain("a", 1), Plain("c", 3) };
        List<StashEntry> add, remove;
        StashDiff.Plain(local, host, out add, out remove);
        Check(add.Count == 1 && add[0].Id == "c" && add[0].Amount == 3, "add c:3");
        Check(remove.Count == 2, "two removes, got " + remove.Count);
        Check(remove.Exists(e => e.Id == "a" && e.Amount == 1) && remove.Exists(e => e.Id == "b" && e.Amount == 1), "remove a:1 b:1");
        List<StashEntry> twice = new List<StashEntry> { Plain("a", 1), Plain("a", 2) };
        StashDiff.Plain(twice, new List<StashEntry> { Plain("a", 3) }, out add, out remove);
        Check(add.Count == 0 && remove.Count == 0, "split local entries are summed");
        StashDiff.Plain(local, new List<StashEntry> { StashEntry.Plain("a", 1, 0, 2), Plain("b", 1) }, out add, out remove);
        Check(add.Count == 1 && add[0].Skin == 1 && remove.Count == 1 && remove[0].Skin == 0, "skin is part of the key");
    }

    private static void StashDiff_IgnoresStored()
    {
        List<StashEntry> local = new List<StashEntry> { Plain("a", 1), StashEntry.Stored("a", 0, 0, "k1") };
        List<StashEntry> host = new List<StashEntry> { Plain("a", 1), StashEntry.Stored("a", 0, 0, "k2") };
        List<StashEntry> add, remove;
        StashDiff.Plain(local, host, out add, out remove);
        Check(add.Count == 0 && remove.Count == 0, "stored entries are not plain");
    }

    private static void StashDiff_StoredKeys()
    {
        List<string> drop;
        List<StashEntry> add;
        StashDiff.Stored(new List<string> { "k1", "k2" }, new List<StashEntry> { Plain("x", 1), StashEntry.Stored("f", 0, 0, "k2"), StashEntry.Stored("g", 1, 0, "k3") }, out drop, out add);
        Check(drop.Count == 1 && drop[0] == "k1", "drop k1");
        Check(add.Count == 1 && add[0].Key == "k3" && add[0].Id == "g", "add k3");
    }

    private static void StashWire_StoredAnswer()
    {
        StashMsg m = StashOk(StashWire.Stored(4, true, ""));
        Check(m.Kind == "SSTORED" && m.ReqId == 4 && m.Ok && m.Reason == "", "ok");
        m = StashOk(StashWire.Stored(9, false, "a|b"));
        Check(m.Kind == "SSTORED" && m.ReqId == 9 && !m.Ok && m.Reason == "a/b", "refused");
        StashMsg bad;
        Check(!StashWire.TryParse("SSTORED|x|1|", out bad), "bad req");
        Check(!StashWire.TryParse("SSTORED|1|2|", out bad), "bad flag");
    }

    private static StorePackage Package()
    {
        StorePackage p = new StorePackage();
        p.Id = "Furniture/Storage/shelf_01";
        p.Skin = 2;
        p.Alt = 1;
        p.Parts.Add(new StorePart { Type = "Storage", Guid = "g-1", Json = "{\"a\":\"x|y\nz\",\"n\":3}" });
        p.Parts.Add(new StorePart { Type = "LiquidStorage", Guid = "g-2", Json = "äא | done" });
        return p;
    }

    private static void StoreWire_RoundTrips()
    {
        StorePackage p = Package();
        StorePackage back;
        Check(StoreWire.TryDecode(StoreWire.Encode(p), out back), "decodes");
        Check(back.Id == p.Id && back.Skin == 2 && back.Alt == 1 && back.Parts.Count == 2, "header");
        for (int i = 0; i < 2; i++)
        {
            Check(back.Parts[i].Type == p.Parts[i].Type && back.Parts[i].Guid == p.Parts[i].Guid && back.Parts[i].Json == p.Parts[i].Json, "part " + i);
        }
        StorePackage empty = new StorePackage { Id = "x", Skin = 0, Alt = 0 };
        Check(StoreWire.TryDecode(StoreWire.Encode(empty), out back) && back.Parts.Count == 0, "no parts");
    }

    private static void StoreWire_RejectsBad()
    {
        string good = StoreWire.Encode(Package());
        StorePackage back;
        Check(!StoreWire.TryDecode(null, out back), "null");
        Check(!StoreWire.TryDecode("", out back), "empty");
        Check(!StoreWire.TryDecode(good.Substring(0, good.Length - 3), out back), "truncated");
        Check(!StoreWire.TryDecode(good + "x", out back), "trailing");
        Check(!StoreWire.TryDecode(good.Replace("|2\n", "|3\n"), out back), "count mismatch");
        Check(!StoreWire.TryDecode("PKG1||0|0|0\n", out back), "empty id");
        Check(!StoreWire.TryDecode("PKG1|x|0|0|65\n", out back), "too many parts");
        Check(!StoreWire.TryDecode("PKG2|x|0|0|0\n", out back), "unknown version");
        Check(!StoreWire.TryDecode("PKG1|x|0|0|1\nStorage|g|-5\n", out back), "negative length");
    }

    private static void StoreWire_BlobNames()
    {
        int req;
        Check(StoreWire.BlobName(12) == "stash.store.12", "name");
        Check(StoreWire.TryReqId(StoreWire.BlobName(12), out req) && req == 12, "round trip");
        Check(!StoreWire.TryReqId("coop.container.x", out req), "other blob");
        Check(!StoreWire.TryReqId("stash.store.", out req), "no number");
        Check(!StoreWire.TryReqId("stash.store.-1", out req), "negative");
    }

    private static void NpcLookText_RoundTrips()
    {
        string key;
        Check(NpcLookText.Text("Veikko_Bartender") == "NPC|Veikko_Bartender", "text");
        Check(NpcLookText.TryParse("NPC|Veikko_Bartender", out key) && key == "Veikko_Bartender", "parse");
        Check(NpcLookText.Text("a|b") == "NPC|a/b", "pipe cleaned");
    }

    private static void NpcLookText_RejectsBad()
    {
        string key;
        Check(!NpcLookText.TryParse(null, out key), "null");
        Check(!NpcLookText.TryParse("APP|1|0", out key), "player look");
        Check(!NpcLookText.TryParse("NPC|", out key), "empty");
        Check(!NpcLookText.TryParse("NPC|4|5", out key), "extra field");
        Check(!NpcLookText.TryParse("NPC|" + new string('x', 200), out key), "too long");
    }

    private static void BodyChoices_RoundTrips()
    {
        Dictionary<string, string> all = new Dictionary<string, string>();
        all["../Coop/7656_abc"] = "npc:Anna";
        all["C:/Saves/Me/Slot1"] = "own";
        Dictionary<string, string> back = BodyChoices.Parse(BodyChoices.Format(all));
        Check(back.Count == 2 && back["../Coop/7656_abc"] == "npc:Anna" && back["C:/Saves/Me/Slot1"] == "own", "round trip");
        string key;
        Check(BodyChoices.NpcOf("npc:Anna", out key) && key == "Anna", "npc of");
        Check(!BodyChoices.NpcOf("own", out key), "own is no npc");
    }

    private static void BodyChoices_SkipsBad()
    {
        Dictionary<string, string> back = BodyChoices.Parse("a\tnpc:Bo\nbroken line\nb\tnpc:\nc\tbanana\n\td\nd\town\r\n");
        Check(back.Count == 2 && back["a"] == "npc:Bo" && back["d"] == "own", "only good lines");
        Check(BodyChoices.Parse(null).Count == 0, "null text");
        Check(!BodyChoices.IsValid("npc:"), "empty key");
        Check(BodyChoices.IsValid(BodyChoices.Npc("Bo")) && BodyChoices.IsValid(BodyChoices.Own), "builders");
    }

    private static void NpcList_Filter()
    {
        List<NpcEntry> all = new List<NpcEntry>
        {
            new NpcEntry("c3", "Veikko Rantanen", "Bartender"),
            new NpcEntry("c1", "Anna Aho", ""),
            new NpcEntry("c2", "Pekka Virta", "Police"),
        };
        List<NpcEntry> sorted = NpcList.Filter(all, "");
        Check(sorted.Count == 3 && sorted[0].Key == "c1" && sorted[1].Key == "c2" && sorted[2].Key == "c3", "sorted by name");
        List<NpcEntry> hit = NpcList.Filter(all, "  police ");
        Check(hit.Count == 1 && hit[0].Key == "c2", "job match, trimmed, any case");
        hit = NpcList.Filter(all, "AN");
        Check(hit.Count == 2 && hit[0].Key == "c1" && hit[1].Key == "c3", "name match");
        Check(NpcList.Filter(all, "zzz").Count == 0, "no match");
    }

    private static void PlantWire_RoundTrips()
    {
        PlantMsg m;
        Check(PlantWire.TryParse(PlantWire.Pick("Interior Tenement Kolhola", "9f0fcd94-0e22_plant", 2, 7, 41.5f), out m), "pick parses");
        Check(m.Kind == PlantWire.KindPick && m.Area == "Interior Tenement Kolhola" && m.Key == "9f0fcd94-0e22_plant" && m.Index == 2 && m.Skill == 7 && Math.Abs(m.Effect - 41.5f) < 0.01f, "pick fields");
        Check(PlantWire.TryParse(PlantWire.Pick("A", "k", PlantWire.WholePlant, 0, 0f), out m) && m.Index == -1, "whole plant");
        Check(PlantWire.TryParse(PlantWire.No("A", "k", PlantWire.ReasonBusy), out m) && m.Kind == PlantWire.KindNo && m.Reason == PlantWire.ReasonBusy, "no");
        Check(PlantWire.TryParse(PlantWire.Gone("A", "k"), out m) && m.Kind == PlantWire.KindGone && m.Key == "k", "gone");
        string area, key;
        Check(PlantWire.TryBlobName(PlantWire.BlobName("Open Sewer Mines", "abc_plant"), out area, out key) && area == "Open Sewer Mines" && key == "abc_plant", "blob name");
        Check(PlantWire.ReasonText(PlantWire.ReasonBusy).Length > 0 && PlantWire.ReasonText(PlantWire.ReasonNotReady).Length > 0 && PlantWire.ReasonText(PlantWire.ReasonGone).Length > 0, "reason texts");
    }

    private static void MachineWire_RoundTrips()
    {
        MachineMsg m;
        Check(MachineWire.TryParse(MachineWire.Select("Interior Mines Market", "p12ab", 3), out m) && m.Kind == MachineWire.KindSelect && m.Area == "Interior Mines Market" && m.Key == "p12ab" && m.Index == 3, "select");
        Check(MachineWire.TryParse(MachineWire.Fire("A", "k", MachineWire.FireMoney, null), out m) && m.Kind == MachineWire.KindFire && m.What == MachineWire.FireMoney && m.Names.Length == 0, "fire money");
        Check(MachineWire.TryParse(MachineWire.Fire("A", "k", MachineWire.FireRelays, new[] { "onInteract", "onItemRemoved" }), out m) && m.What == MachineWire.FireRelays && m.Names.Length == 2 && m.Names[1] == "onItemRemoved", "fire relays");
        Check(MachineWire.TryParse(MachineWire.Trap("A", "item-77"), out m) && m.Kind == MachineWire.KindTrap && m.Key == "item-77", "trap");
        Check(MachineWire.TryParse(MachineWire.Fuel("A", "guid-1", 2.5f), out m) && m.Kind == MachineWire.KindFuel && Math.Abs(m.Amount - 2.5f) < 0.001f, "fuel");
        Check(MachineWire.TryParse(MachineWire.Tank("A", "guid-1", 40f), out m) && m.Kind == MachineWire.KindTank && Math.Abs(m.Amount - 40f) < 0.001f, "tank");
        Check(MachineWire.TryParse(MachineWire.Pay("A", "k", 42), out m) && m.Kind == MachineWire.KindFire && m.What == MachineWire.FireMoney && m.Index == 42, "pay carries its id");
        Check(MachineWire.TryParse(MachineWire.Paid("A", "k", 42, true), out m) && m.Kind == MachineWire.KindPaid && m.Index == 42 && m.Amount == 1f, "paid ok");
        Check(MachineWire.TryParse(MachineWire.Paid("A", "k", 7, false), out m) && m.Index == 7 && m.Amount == 0f, "paid refused");
        Check(MachineWire.TryParse("MFIRE|A|k|money|", out m) && m.Index == 0, "a payment without id still parses (no answer expected)");
        Check(MachineWire.TryParse(MachineWire.Take("A", "k", true, new string[0]), out m) && m.Kind == MachineWire.KindTake && m.Index == 1 && m.Names.Length == 0, "take without relays");
        Check(MachineWire.TryParse(MachineWire.Take("A", "k", false, new[] { "onInteract" }), out m) && m.Index == 0 && m.Names[0] == "onInteract", "take with a relay");
        Check(!MachineWire.TryParse("MTAKE|A|k|0|", out m) && !MachineWire.TryParse("MTAKE|A|k|2|onInteract", out m), "a take that says nothing is refused");
        Check(MachineWire.TryParse(MachineWire.Giver("A", "k", 3, false), out m) && m.Kind == MachineWire.KindGiver && m.Index == 3 && m.What == "0", "giver state");
        Check(MachineWire.TryParse(MachineWire.Giver("A", "k", -1, true), out m) && m.Index == -1 && !MachineWire.TryParse("MGIVER|A|k|-2|1", out m), "giver state range");

        PendingPays pays = new PendingPays();
        PendingPays.Pay p1 = pays.Add(5, false, "k", 9UL, 0f);
        PendingPays.Pay p2 = pays.Add(3, true, "k", 9UL, 10f);
        Check(p1.Id != p2.Id && pays.Count == 2, "payment ids are distinct");
        Check(pays.Settle(p1.Id, 8UL) == null && pays.Count == 2, "an answer from another peer settled a payment");
        Check(pays.Settle(p1.Id, 9UL) == p1 && pays.Settle(p1.Id, 9UL) == null, "a payment settled twice");
        Check(pays.Expired(20f, 15f).Count == 0 && pays.Expired(25f, 15f).Count == 1 && pays.Count == 0, "an unanswered payment was not handed back for a refund");
    }

    private static void MachineWire_RejectsBad()
    {
        MachineMsg m;
        Check(!MachineWire.TryParse(null, out m), "null");
        Check(!MachineWire.TryParse("MSEL|A|k|-1", out m), "negative option");
        Check(!MachineWire.TryParse("MSEL|A|k|99", out m), "option too big");
        Check(!MachineWire.TryParse("MFIRE|A|k|banana|", out m), "unknown fire");
        Check(!MachineWire.TryParse("MFIRE|A|k|relays|on Interact", out m), "bad relay name");
        Check(!MachineWire.TryParse("MFIRE|A|k|relays|" + string.Join(",", new string[20]).Replace(",", "a,") + "a", out m), "too many relays");
        Check(!MachineWire.TryParse("MFUEL|A|g|-1", out m), "negative fuel");
        Check(!MachineWire.TryParse("MFUEL|A|g|NaN", out m), "nan fuel");
        Check(!MachineWire.TryParse("MFUEL|A|g|5000", out m), "huge fuel");
        Check(!MachineWire.TryParse("MTANK|A|g|-3", out m), "negative tank");
        Check(!MachineWire.TryParse("MTRAP||k", out m), "empty area");
        Check(!MachineWire.TryParse("MTRAP|A|" + new string('k', 300), out m), "long key");
        Check(!MachineWire.TryParse("MNOPE|A|k", out m), "unknown kind");
        Check(!MachineWire.TryParse("MPAID|A|k|0|1", out m) && !MachineWire.TryParse("MPAID|A|k|5|2", out m) && !MachineWire.TryParse("MPAID|A|k|-5|1", out m), "bad paid answers");
        Check(!MachineWire.TryParse("MFIRE|A|k|money|abc", out m) && !MachineWire.TryParse("MFIRE|A|k|money|0", out m), "bad payment ids");
        Check(MachineWire.Trap("A|B", "k|x").Split('|').Length == 3, "pipes cleaned");
    }

    private static void PlantWire_RejectsBad()
    {
        PlantMsg m;
        Check(!PlantWire.TryParse(null, out m), "null");
        Check(!PlantWire.TryParse("PICK|A|k|1|0", out m), "short");
        Check(!PlantWire.TryParse("PICK|A|k|64|0|1", out m), "index too big");
        Check(!PlantWire.TryParse("PICK|A|k|-2|0|1", out m), "index too small");
        Check(!PlantWire.TryParse("PICK|A|k|1|0|NaN", out m), "nan effect");
        Check(!PlantWire.TryParse("PICK|A|k|1|-1|1", out m), "bad skill");
        Check(!PlantWire.TryParse("PICK||k|1|0|1", out m), "empty area");
        Check(!PlantWire.TryParse("PICK|A|" + new string('k', 300) + "|1|0|1", out m), "long key");
        Check(!PlantWire.TryParse("PNO|A|k|banana", out m), "unknown reason");
        Check(!PlantWire.TryParse("NOPE|A|k", out m), "unknown kind");
        Check(!PlantWire.TryParse("PGONE|A|k|x", out m), "gone with extra");
        string area, key;
        Check(!PlantWire.TryBlobName("plant|A", out area, out key), "blob short");
        Check(!PlantWire.TryBlobName("stash|A|k", out area, out key), "blob other");
        Check(PlantWire.Pick("A|B", "k|x", 0, 0, 0f).Split('|').Length == 6, "pipes cleaned");
    }
}
