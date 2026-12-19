using System;
using System.Collections.Generic;

internal static class RenovationWireTests
{
    public static void Run()
    {
        const string id = "0123456789abcdef0123456789abcdef";
        RenovationMessage m;
        Check(RenovationWire.TryParse(RenovationWire.Request(id, 42, "2/electric", "contractor/a", false), out m) && m.Kind == "REQ" && m.Actor == 42 && m.Target == "2/electric" && m.Contractor == "contractor/a" && !m.Final, "request round trip");
        List<KeyValuePair<int, int>> items = new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(7, 2), new KeyValuePair<int, int>(8, 4) };
        Check(RenovationWire.TryParse(RenovationWire.Quote(id, 42, 9, 12, items), out m) && m.Kind == "QUOTE" && m.Oc == 9 && m.RmTenths == 12 && m.Items.Count == 2, "quote round trip");
        Check(RenovationWire.TryParse(RenovationWire.Paid(id, 42, new string('a', 64)), out m) && m.Kind == "PAID", "paid round trip");
        Check(RenovationWire.TryParse(RenovationWire.Result(id, 42, false), out m) && m.Kind == "RESULT" && !m.Accepted, "result round trip");
        Check(RenovationWire.TryParse(RenovationWire.Result(id, 42, false, "on the host this renovation is Locked"), out m) && m.Kind == "RESULT" && !m.Accepted && m.Reason == "on the host this renovation is Locked", "a refusal carries its reason");
        Check(RenovationWire.TryParse(RenovationWire.Result(id, 42, true), out m) && m.Accepted && m.Reason == "", "an answer without a reason");
        Check(!RenovationWire.TryParse(RenovationWire.Result(id, 42, false) + "|not base64!", out m), "a broken reason is refused");
        Check(!RenovationWire.TryParse("REN1|REQ|bad|42|YQ==|Yg==|0", out m), "bad id");
        Check(!RenovationWire.TryParse("REN1|REQ|" + id + "|0|YQ==|Yg==|0", out m), "bad actor");
        Check(!RenovationWire.TryParse("REN1|QUOTE|" + id + "|42|0|0|7:1,7:2", out m), "duplicate item");
        Check(!RenovationWire.TryParse("REN1|QUOTE|" + id + "|42|-1|0|", out m), "negative cost");
        Check(!RenovationWire.TryParse("REN1|PAID|" + id + "|42|abc", out m), "short hash");
        Check(!RenovationWire.TryParse("REN1|RESULT|" + id + "|42|1|extra", out m), "extra data");
        Check(RenovationWire.TryParse(RenovationWire.Verified(id, 42), out m) && m.Kind == "VERIFIED", "verification round trip");
        Check(RenovationWire.TryParse(RenovationWire.Cancel(id, 42), out m) && m.Kind == "CANCEL", "cancellation round trip");
        List<KeyValuePair<int, int>> merged;
        Check(RenovationCost.TryMerge(new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(7, 2), new KeyValuePair<int, int>(7, 3) }, out merged) && merged.Count == 1 && merged[0].Value == 5, "duplicate ingredients aggregate");
        Check(!RenovationCost.TryMerge(new List<KeyValuePair<int, int>> { new KeyValuePair<int, int>(7, 1000000000), new KeyValuePair<int, int>(7, 1) }, out merged), "ingredient overflow rejected");
        RenovationMessage request, quote;
        Check(RenovationWire.TryParse(RenovationWire.Request(id, 42, "2/electric", "contractor", true), out request), "final request parses");
        Check(RenovationWire.TryParse(RenovationWire.Quote(id, 42, 1, 0, items), out quote) && !RenovationCost.MatchesStage(request, quote), "final payment rejects OC and items");
        Check(RenovationWire.TryParse(RenovationWire.Quote(id, 42, 0, 12, null), out quote) && RenovationCost.MatchesStage(request, quote), "final payment accepts RM only");
    }

    private static void Check(bool condition, string why)
    {
        if (!condition) throw new Exception(why);
    }
}
