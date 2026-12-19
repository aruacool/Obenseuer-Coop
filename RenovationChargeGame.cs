using System;
using System.Collections.Generic;
using System.IO;
using ObenseuerCore;

internal enum RenovationChargeOutcome { Refused, Charged, Uncertain }

// Disconnected building block for a future coordinated transaction. A caller must first hold a
// host reservation, pin profile uploads and reconcile the host ledger/game save before enabling it.
internal static class RenovationChargeGame
{
    public static RenovationChargeOutcome Charge(string requestText, string quoteText, out RenovationGuestRecord record)
    {
        record = null;
        Why = "";
        RenovationMessage request, quote;
        if (!RenovationWire.TryParse(requestText, out request) || !RenovationWire.TryParse(quoteText, out quote) || !RenovationCost.MatchesStage(request, quote)) return No("the host's price does not match this renovation");
        if (!Session.IsGuest || !GuestSession.Loaded || !GuestSession.InHostWorld || !TenementState.Healthy || request.Actor != Session.Me || SaveData.Busy || SaveController.Loading) return No(SaveData.Busy || SaveController.Loading ? "your game is saving or loading, try again in a moment" : "you are not in the host's world right now");
        if (GuestProfile.Receipts.Contains(request.Id) || !GuestProfile.Receipts.CanAdd(request.Id)) return No("this renovation was already paid for");
        Inventory inventory = Inventory.instance;
        Money wallet = Money.instance;
        if (inventory == null || wallet == null || !PlayerInventory.IsAvailable) return No("your inventory is not ready");
        string folder;
        if (!GuestWorld.PathOk(GuestSession.Folder, out folder)) return No("your copy of the host's world has no save folder");
        string path = Path.Combine(folder, "renovation-guest.pending");
        if (File.Exists(path)) return No("an earlier renovation payment is still waiting for the host");
        // The wallet holds floats: a balance that shows the exact price may sit a hair under it.
        if (wallet.OCMoneyAmount + 0.001 < quote.Oc) return No("it costs " + quote.Oc + " OC and you have " + Math.Floor((double)wallet.OCMoneyAmount));
        if (wallet.RMoneyAmount + 0.001 < quote.RmTenths / 10.0) return No("it costs " + (quote.RmTenths / 10.0).ToString("0.0") + " R and you have " + wallet.RMoneyAmount.ToString("0.0"));
        foreach (KeyValuePair<int, int> item in quote.Items)
            if (!PlayerInventory.Has(item.Key, item.Value)) return No("it needs " + item.Value + " " + ItemTitle(item.Key) + " in your inventory");
        Storage backpack = BackpackStorage.instance == null ? null : BackpackStorage.instance.GetStorage();
        string beforeInventory, beforeMoney, beforeBackpack;
        try
        {
            beforeInventory = SaveData.Capture(inventory);
            beforeMoney = SaveData.Capture(wallet);
            beforeBackpack = backpack == null ? null : SaveData.Capture(backpack);
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationChargeGame.Capture", e);
            return No("your inventory could not be read");
        }
        if (string.IsNullOrEmpty(beforeInventory) || string.IsNullOrEmpty(beforeMoney) || (backpack != null && string.IsNullOrEmpty(beforeBackpack))) return No("your inventory could not be read");
        try
        {
            foreach (KeyValuePair<int, int> item in quote.Items)
                if (!PlayerInventory.Take(item.Key, item.Value)) return Rollback(inventory, wallet, backpack, beforeInventory, beforeMoney, beforeBackpack);
            double ocBefore = wallet.OCMoneyAmount;
            double rmBefore = wallet.RMoneyAmount;
            if (quote.Oc > 0) wallet.RemoveMoney((float)quote.Oc, false);
            if (quote.RmTenths > 0) wallet.RemoveMoney((float)(quote.RmTenths / 10.0), true);
            if (Math.Round(ocBefore - wallet.OCMoneyAmount) != quote.Oc || Math.Round((rmBefore - wallet.RMoneyAmount) * 10.0) != quote.RmTenths)
                return Rollback(inventory, wallet, backpack, beforeInventory, beforeMoney, beforeBackpack);
            if (!GuestProfile.Receipts.Add(request.Id)) return Rollback(inventory, wallet, backpack, beforeInventory, beforeMoney, beforeBackpack);
            string error;
            byte[] bytes = GuestProfile.Build(out error);
            if (bytes == null) return Rollback(inventory, wallet, backpack, beforeInventory, beforeMoney, beforeBackpack);
            RenovationGuestRecord result = new RenovationGuestRecord { Request = requestText, Quote = quoteText, ChargedProfile = bytes, Stage = RenovationGuestStage.Charged };
            if (!RenovationGuestJournal.Save(path, result)) return Rollback(inventory, wallet, backpack, beforeInventory, beforeMoney, beforeBackpack);
            record = result;
            return RenovationChargeOutcome.Charged;
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationChargeGame.Charge", e);
            return Rollback(inventory, wallet, backpack, beforeInventory, beforeMoney, beforeBackpack);
        }
    }

    // Why the last charge was refused, for the guest's notice.
    internal static string Why = "";

    private static RenovationChargeOutcome No(string why)
    {
        Why = why;
        return RenovationChargeOutcome.Refused;
    }

    private static string ItemTitle(int id)
    {
        try
        {
            Item item = ItemDatabase.instance == null ? null : ItemDatabase.instance.FetchItemByID(id);
            if (item != null && !string.IsNullOrEmpty(item.Title)) return item.Title;
        }
        catch (Exception e) { CoopLog.Once("RenovationChargeGame.ItemTitle", e); }
        return "of item " + id;
    }

    private static RenovationChargeOutcome Rollback(Inventory inventory, Money wallet, Storage backpack, string beforeInventory, string beforeMoney, string beforeBackpack)
    {
        try
        {
            bool items = SaveData.Apply(inventory, beforeInventory);
            bool money = SaveData.Apply(wallet, beforeMoney);
            bool bag = backpack == null || SaveData.Apply(backpack, beforeBackpack);
            GuestProfile.FlushNow("renovation charge rollback");
            if (!items || !money || !bag) CoopLog.Log.Error("coop: renovation charge rollback did not restore all player snapshots");
            // Inventory events may already have fired even if the snapshots were restored.
            return RenovationChargeOutcome.Uncertain;
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationChargeGame.Rollback", e);
            return RenovationChargeOutcome.Uncertain;
        }
    }
}
