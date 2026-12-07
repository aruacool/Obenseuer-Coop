using System;
using System.Collections.Generic;
using System.Globalization;
using ObenseuerCore;
using UnityEngine;

// Read-only host quote. Refuses ambiguous assets and unsupported game states.
internal static class RenovationQuoteGame
{
    public static bool TryQuote(string id, ulong actor, string target, string contractorId, bool final, out string quote)
    {
        quote = null;
        try
        {
            TenementController controller = TenementController.instance;
            if (!Session.IsHost || controller == null || SaveData.Busy || controller.contractorOpen || controller.residentOpen || controller.completeUpgradesInstantly) return false;
            int slash = target == null ? -1 : target.IndexOf('/');
            int number;
            if (slash <= 0 || slash == target.Length - 1 || !int.TryParse(target.Substring(0, slash), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 0) return false;
            string upgradeId = target.Substring(slash + 1);
            TenementApartment apartment = number == 0 ? null : controller.GetApartmentFromNumber(number);
            if (number != 0 && (apartment == null || apartment.type == null)) return false;
            TenementUpgrade upgrade = FindUpgrade(upgradeId);
            TenementContractor contractor = FindContractor(contractorId);
            if (upgrade == null || contractor == null) return false;
            RenovationInfo info = Renovations.Get(target);
            if (info == null || info.ApartmentId != number || info.State != (final ? RenovationState.AwaitingFinalPayment : RenovationState.Available)) return false;
            UpgradeType.ApartmentType size = apartment == null ? UpgradeType.ApartmentType.Large : apartment.type.size;
            if (!contractor.CanUpgrade(upgrade, size)) return false;
            if (!final && !upgrade.CanUpgrade(apartment, false, contractor)) return false;
            int oc = 0;
            long rm = 0;
            List<KeyValuePair<int, int>> costs = new List<KeyValuePair<int, int>>();
            if (!controller.ignoreUpgradePricesAndItems)
            {
                if (final) rm = (long)upgrade.GetPriceFinalRM() * 10L;
                else
                {
                    oc = upgrade.GetPriceStartOC();
                    if (!TweakState.RenovationsMoneyOnly)
                    {
                        if (DifficultyController.instance == null || DifficultyController.instance.currentDifficultyInfo == null || upgrade.requiredItems == null) return false;
                        foreach (TenementUpgrade.UpgradeItem item in upgrade.requiredItems)
                        {
                            if (item == null || item.Item == null) return false;
                            int count = DifficultyController.instance.currentDifficultyInfo.GetRenovationResourceCost(item.itemAmount);
                            if (count < 0) return false;
                            if (count > 0) costs.Add(new KeyValuePair<int, int>(item.Item.ID, count));
                        }
                    }
                }
            }
            List<KeyValuePair<int, int>> merged;
            if (!RenovationCost.TryMerge(costs, out merged)) return false;
            string text = RenovationWire.Quote(id, actor, oc, rm, merged);
            RenovationMessage check;
            if (!RenovationWire.TryParse(text, out check)) return false;
            quote = text;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationQuoteGame.TryQuote", e);
            return false;
        }
    }

    internal static TenementUpgrade FindUpgrade(string id)
    {
        TenementUpgrade found = null;
        foreach (TenementUpgrade upgrade in Resources.FindObjectsOfTypeAll<TenementUpgrade>())
        {
            if (upgrade == null || upgrade.Id != id) continue;
            if (found != null && found != upgrade) return null;
            found = upgrade;
        }
        return found;
    }

    internal static TenementContractor FindContractor(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Length > 200) return null;
        TenementContractor found = SavableScriptableObject.LoadFromPath(path) as TenementContractor;
        return found != null && string.Equals(found.addressableAssetPath, path, StringComparison.Ordinal) ? found : null;
    }
}
