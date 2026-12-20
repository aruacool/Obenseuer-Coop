using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

// A death in co-op costs a share of the wallet (OC and RM) and a few random inventory stacks (pockets and bags, not
// worn clothes; quest items live in the journal, not in these slots). It is taken the moment the player dies, so
// waking at home or a guest rejoining the host does not undo it; a host who loads a save goes back to that save
// anyway. The host's settings apply to everyone and are sent like the timer speed.
internal static class DeathPenalty
{
    public const string Channel = "dpen";
    private const float HostInterval = 30f;
    private const float PresenceInterval = 5f;
    private const float Repeat = 5f;

    private static ConfigEntry<float> moneyPercent;
    private static ConfigEntry<int> itemsLost;
    private static readonly System.Random random = new System.Random();
    private static bool hostKnown;
    private static double hostPercent;
    private static int hostItems;
    private static float nextSend;
    private static float nextPresence;
    private static int knownPeers = -1;
    private static float appliedAt = -100f;

    public static void Install(ConfigFile config)
    {
        moneyPercent = config.Bind("Co-op", "DeathMoneyPercent", 20f, new ConfigDescription(
            "Share of your wallet (OC and RM) lost when you die in co-op. The host's value applies to everyone. 0 turns it off.",
            new AcceptableValueRange<float>(0f, (float)DeathPenaltyRule.MaxPercent)));
        itemsLost = config.Bind("Co-op", "DeathItemsLost", 2, new ConfigDescription(
            "Random inventory stacks (pockets and bags, not worn clothes) lost when you die in co-op. The host's value applies to everyone. 0 turns it off.",
            new AcceptableValueRange<int>(0, DeathPenaltyRule.MaxItems)));
    }

    private static double Percent
    {
        get { return Session.IsInLobby && !Session.IsHost && hostKnown ? hostPercent : DeathPenaltyRule.Clamp(moneyPercent == null ? 0 : moneyPercent.Value); }
    }

    private static int Items
    {
        get { return Session.IsInLobby && !Session.IsHost && hostKnown ? hostItems : DeathPenaltyRule.Clamp(itemsLost == null ? 0 : itemsLost.Value); }
    }

    public static void Tick(float now)
    {
        try
        {
            if (!Session.IsInLobby || !Session.IsHost) return;
            if (now >= nextPresence)
            {
                nextPresence = now + PresenceInterval;
                int peers = Session.Peers.Count;
                if (peers != knownPeers)
                {
                    knownPeers = peers;
                    nextSend = 0f;
                }
            }
            if (now < nextSend) return;
            nextSend = now + HostInterval;
            Session.SendAll(Channel, DeathPenaltyRule.Format(Percent, Items), true);
        }
        catch (Exception e)
        {
            CoopLog.Once("DeathPenalty.Tick", e);
        }
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            if (!Session.IsInLobby || Session.IsHost || from != Session.HostId) return;
            double percent;
            int items;
            if (!DeathPenaltyRule.TryParse(text, out percent, out items)) return;
            if (!hostKnown || percent != hostPercent || items != hostItems) CoopLog.Log.Info("coop: the host's death penalty is " + percent + "% of the wallet and " + items + " stacks");
            hostKnown = true;
            hostPercent = percent;
            hostItems = items;
        }
        catch (Exception e)
        {
            CoopLog.Once("DeathPenalty.Handle", e);
        }
    }

    public static void Reset()
    {
        hostKnown = false;
        knownPeers = -1;
        nextSend = 0f;
        nextPresence = 0f;
    }

    // Called once as the local player dies in co-op.
    public static void Apply()
    {
        try
        {
            float now = Time.realtimeSinceStartup;
            if (now - appliedAt < Repeat) return;
            appliedAt = now;
            List<string> lost = new List<string>();
            TakeMoney(lost);
            TakeItems(lost);
            if (lost.Count == 0)
            {
                CoopLog.Log.Info("coop: death penalty: nothing to lose");
                return;
            }
            string text = "You died and lost " + Join(lost) + ".";
            CoopLog.Log.Info("coop: death penalty: " + text);
            CoopNotice.Show("death|loss", text, 10f);
            CoopChat.Note(text);
            if (Session.IsGuest) GuestProfile.FlushNow("death penalty");
        }
        catch (Exception e)
        {
            CoopLog.Once("DeathPenalty.Apply", e);
        }
    }

    private static void TakeMoney(List<string> lost)
    {
        Money money = Money.instance;
        double percent = Percent;
        if (money == null || percent <= 0) return;
        foreach (bool rm in new[] { false, true })
        {
            double have = rm ? money.RMoneyAmount : money.OCMoneyAmount;
            double loss = DeathPenaltyRule.MoneyLoss(have, percent, rm);
            if (loss <= 0) continue;
            money.RemoveMoney((float)loss, rm);
            double after = rm ? money.RMoneyAmount : money.OCMoneyAmount;
            double taken = Math.Round(have - after, 1);
            if (taken > 0) lost.Add(PayCommand.Format(taken, rm));
        }
    }

    private static void TakeItems(List<string> lost)
    {
        Inventory inventory = Inventory.instance;
        int count = Items;
        if (inventory == null || count <= 0) return;
        SlotController[] slots = inventory.AllSlots(false, true);
        if (slots == null) return;
        List<SlotController> candidates = new List<SlotController>();
        for (int i = 0; i < slots.Length; i++)
        {
            SlotController slot = slots[i];
            ItemStack stack = slot == null ? null : slot.itemStack;
            if (stack == null || stack.itemAmount <= 0 || stack.itemId < 2 || Kept(stack.itemId)) continue;
            candidates.Add(slot);
        }
        foreach (int at in DeathPenaltyRule.Pick(candidates.Count, count, random))
        {
            SlotController slot = candidates[at];
            ItemStack stack = slot.itemStack;
            if (stack == null || stack.itemAmount <= 0) continue;
            int amount = stack.itemAmount;
            string name = NameOf(stack.itemId);
            slot.TakeItem(amount);
            lost.Add(amount > 1 ? amount + " " + name : name);
        }
    }

    // Keys stay: losing one could lock a player out of their own apartment or a quest.
    private static bool Kept(int itemId)
    {
        Item item = ItemDatabase.instance == null ? null : ItemDatabase.instance.FetchItemByID(itemId);
        if (item == null || item.Categories == null) return false;
        foreach (string category in item.Categories)
        {
            if (category != null && category.IndexOf("key", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    private static string NameOf(int itemId)
    {
        Item item = ItemDatabase.instance == null ? null : ItemDatabase.instance.FetchItemByID(itemId);
        return item == null || string.IsNullOrEmpty(item.Title) ? "item " + itemId : item.Title;
    }

    private static string Join(List<string> parts)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0) text.Append(i == parts.Count - 1 ? " and " : ", ");
            text.Append(parts[i]);
        }
        return text.ToString();
    }
}
