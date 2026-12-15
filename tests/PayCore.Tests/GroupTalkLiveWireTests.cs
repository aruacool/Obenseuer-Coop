using System;

internal static class GroupTalkLiveWireTests
{
    public static void Run()
    {
        GroupTalkMsg m;
        GroupTalkLive live = new GroupTalkLive(12, 5, "market", 0);
        live.Record("GTLINE", 1, "Welcome");
        live.Record("GTMENU", 2, "Yes or no");
        Assert(string.Join("/", live.Replay()) == "Welcome/Yes or no", "a late watcher missed the current question");
        live.Record("GTPICK", 3, "Yes");
        Assert(string.Join("/", live.Replay()) == "Welcome/Yes or no/Yes", "a watcher missed the selected response");
        live.Record("GTLINE", 4, "Thanks");
        Assert(!live.Record("GTMENU", 2, "Old menu"), "an old response menu replaced the current line");
        Assert(string.Join("/", live.Replay()) == "Thanks", "a new line must clear the previous choices");
        live.Ended(2);
        Assert(string.Join("/", live.Replay()) == "", "a closed talk replayed dialogue");
        Assert(GroupTalkWire.TryParse(GroupTalkWire.NpcLive(12, "Tenement/Tatyana", "Tatyana"), out m), "an NPC-started talk did not parse");
        Assert(m.Kind == "GTLIVE" && m.Id == 12 && m.Npc == "Tenement/Tatyana" && m.Title == "Tatyana", "the NPC-started talk changed");
        Assert(GroupTalkWire.TryParse(GroupTalkWire.Invite(12, 76561198043679121UL, "Tenement/Tatyana", "Tatyana"), out m), "a join invite did not parse");
        Assert(m.Kind == "GTJOIN" && m.Id == 12 && m.Starter == 76561198043679121UL && m.Npc == "Tenement/Tatyana" && m.Label == "Tatyana", "the join invite changed");
        Assert(GroupTalkWire.TryParse(GroupTalkWire.NpcLive(20, "n-1", "Malone Petronis", false), out m)
            && m.Kind == "GTWATCH" && m.Title == "Malone Petronis", "an unrecognized conversation lost its watch request");
        Assert(GroupTalkWire.TryParse(GroupTalkWire.Invite(m.Id, 5, m.Npc, m.Title), out m)
            && m.Id == 20 && m.Label == "Malone Petronis", "watch invite lost its NPC");
        Assert(!GroupTalkWire.TryParse("GTWATCH|20||x", out m), "watch request without NPC accepted");
        Assert(!GroupTalkWire.TryParse("GTLIVE|12||x", out m), "an NPC-started talk without an NPC was accepted");
        Assert(!GroupTalkWire.TryParse("GTJOIN|12|abc|npc|x", out m), "a join invite with a broken starter was accepted");
        WatchOffer offer = new WatchOffer();
        Assert(offer.For("n-1") == 0, "an NPC joined a talk nobody offered");
        offer.Note(31, "n-1");
        Assert(offer.For("n-1") == 31, "pressing the NPC of an offered talk did not join it");
        Assert(offer.For("n-2") == 0 && offer.For(null) == 0, "another NPC joined the offered talk");
        offer.Over(30);
        Assert(offer.For("n-1") == 31, "the end of another talk took the offer away");
        offer.Over(31);
        Assert(offer.For("n-1") == 0, "a finished talk could still be joined");
    }

    private static void Assert(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
