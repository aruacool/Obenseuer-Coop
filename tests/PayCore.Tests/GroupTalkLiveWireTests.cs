using System;

internal static class GroupTalkLiveWireTests
{
    public static void Run()
    {
        GroupTalkMsg m;
        Assert(GroupTalkWire.TryParse(GroupTalkWire.NpcLive(12, "Tenement/Tatyana", "Tatyana"), out m), "an NPC-started talk did not parse");
        Assert(m.Kind == "GTLIVE" && m.Id == 12 && m.Npc == "Tenement/Tatyana" && m.Title == "Tatyana", "the NPC-started talk changed");
        Assert(GroupTalkWire.TryParse(GroupTalkWire.Invite(12, 76561198043679121UL, "Tenement/Tatyana", "Tatyana"), out m), "a join invite did not parse");
        Assert(m.Kind == "GTJOIN" && m.Id == 12 && m.Starter == 76561198043679121UL && m.Npc == "Tenement/Tatyana" && m.Label == "Tatyana", "the join invite changed");
        Assert(!GroupTalkWire.TryParse("GTLIVE|12||x", out m), "an NPC-started talk without an NPC was accepted");
        Assert(!GroupTalkWire.TryParse("GTJOIN|12|abc|npc|x", out m), "a join invite with a broken starter was accepted");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
