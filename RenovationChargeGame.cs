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
        RenovationMessage request, quote;
        if (!RenovationWire.TryParse(requestText, out request) || !RenovationWire.TryParse(quoteText, out quote) || !RenovationCost.MatchesStage(request, quote)) return RenovationChargeOutcome.Refused;
        if (!Session.IsGuest || !GuestSession.Loaded || !GuestSession.InHostWorld || !TenementState.Healthy || request.Actor != Session.Me || SaveData.Busy || SaveController.Loading) return RenovationChargeOutcome.Refused;
        if (GuestProfile.Receipts.Contains(request.Id) || !GuestProfile.Receipts.CanAdd(request.Id)) return RenovationChargeOutcome.Refused;
        Inventory inventory = Inventory.instance;
        Money wallet = Money.instance;
        if (inventory == null || wallet == null || !PlayerInventory.IsAvailable) return RenovationChargeOutcome.Refused;
        string folder;
        if (!GuestWorld.PathOk(GuestSession.Folder, out folder)) return RenovationChargeOutcome.Refused;
        string path = Path.Combine(folder, "renovation-guest.pending");
        if (File.Exists(path)) return RenovationChargeOutcome.Refused;
        if (wallet.OCMoneyAmount < quote.Oc || wallet.RMoneyAmount < quote.RmTenths / 10.0) return RenovationChargeOutcome.Refused;
        foreach (KeyValuePair<int, int> item in quote.Items)
            if (!PlayerInventory.Has(item.Key, item.Value)) return RenovationChargeOutcome.Refused;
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
            return RenovationChargeOutcome.Refused;
        }
        if (string.IsNullOrEmpty(beforeInventory) || string.IsNullOrEmpty(beforeMoney) || (backpack != null && string.IsNullOrEmpty(beforeBackpack))) return RenovationChargeOutcome.Refused;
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
