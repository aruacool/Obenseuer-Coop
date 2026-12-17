using System;

internal static class MailWireTests
{
    public static void Run()
    {
        MailMsg m;
        Assert(MailWire.TryParse(MailWire.Count(3), out m) && m.Kind == 'C' && m.Count == 3, "the amount round-trips");
        Assert(MailWire.TryParse(MailWire.Count(-1), out m) && m.Count == 0, "no negative amount is sent");
        Assert(MailWire.TryParse(MailWire.Take(), out m) && m.Kind == 'T', "a take round-trips");
        Assert(MailWire.TryParse(MailWire.Letter(15090, 2, "Lifehack|Pekka\n", "A,b=1"), out m) && m.Kind == 'L' && m.ItemId == 15090 && m.Amount == 2 && m.Name == "Lifehack/Pekka " && m.Meta == "A,b=1", "a letter round-trips, its name cleaned");
        Assert(MailWire.TryParse(MailWire.Post(11530, 1, null, null), out m) && m.Kind == 'P' && m.Name == "" && m.Meta == "", "a posted letter round-trips without a name");
        Assert(MailWire.TryParse(MailWire.Money(12.5f, 40, "Wages"), out m) && m.Kind == 'M' && m.RM == 12.5f && m.OC == 40 && m.Name == "Wages", "money round-trips");
        Assert(MailWire.TryParse(MailWire.Done(new string('x', 500)), out m) && m.Kind == 'X' && m.Name.Length == 120, "a long name is cut");
        foreach (string bad in new[] { null, "", "C", "C|-1", "C|99999999", "T|1", "L|1|0|a|", "L|x|1|a|", "L|1|1|a", "M|-1|0|a", "M|NaN|0|a", "M|1|-5|a", "Z|1", "CC|1" })
            Assert(!MailWire.TryParse(bad, out m), "refused: " + bad);
    }

    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception("MailWire: " + what);
    }
}
