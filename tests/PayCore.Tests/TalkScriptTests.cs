using System;
using System.Collections.Generic;

internal static class TalkScriptTests
{
    public static void Run()
    {
        One("Variable[\"PassmoreKnowsPassword\"] = true", "Variable", "PassmoreKnowsPassword", null);
        One("Actor[\"Tenement_Deekula_Hank_M\u00f6belmann\"].AskedPassport = true", "Actor", "Tenement_Deekula_Hank_M\u00f6belmann", "AskedPassport");
        One("Actor[\"Tenement_Pia\"].Points = Actor[\"Tenement_Pia\"].Points + 1", "Actor", "Tenement_Pia", "Points");
        One("Actor[\"A\"].B  = 1;\nActor[\"A\"].B = 2", "Actor", "A", "B");
        List<TalkScript.Target> two = TalkScript.Targets("Variable[\"A\"] = 1;\nRelay_trade();\nActor[\"B\"].Start = 0");
        Assert(two.Count == 2 && two[0].Name == "A" && two[1].Field == "Start", "every assignment in a script is found");
        foreach (string none in new[] { null, "", "Relay_furnitures();", "Variable[\"A\"] == true", "Actor[\"A\"].Start == 2", "ObjectiveActive(\"a\", \"b\") == false", "AddItemDialogue(1, 2)" })
            Assert(TalkScript.Targets(none).Count == 0, "sets nothing: " + none);
    }

    private static void One(string script, string table, string name, string field)
    {
        List<TalkScript.Target> t = TalkScript.Targets(script);
        Assert(t.Count == 1 && t[0].Table == table && t[0].Name == name && t[0].Field == field, script);
    }

    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception("TalkScript: " + what);
    }
}
