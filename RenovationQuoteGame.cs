using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using ObenseuerCore;
using UnityEngine;

// Read-only host quote. Refuses ambiguous assets and unsupported game states.
internal static class RenovationQuoteGame
{
    public static bool TryQuote(string id, ulong actor, string target, string contractorId, bool final, out string quote)
    {
        string why;
        bool wait;
        return TryQuote(id, actor, target, contractorId, final, out quote, out why, out wait);
    }

    // why: the reason in words when there is no quote; wait: the reason passes by itself (a save, a menu), ask again.
    public static bool TryQuote(string id, ulong actor, string target, string contractorId, bool final, out string quote, out string why, out bool wait)
    {
        quote = null;
        wait = false;
        why = "";
        try
        {
            TenementController controller = TenementController.instance;
            if (!Session.IsHost) { why = "this game is not the host"; return false; }
            if (controller == null) { why = "the host's game has no tenement loaded"; return false; }
            if (controller.completeUpgradesInstantly) { why = "the host's tenement is in instant-renovation mode"; return false; }
            wait = true;
            if (SaveData.Busy) { why = "the host's game is saving"; return false; }
            if (controller.contractorOpen) { why = "the host has a contractor's menu open"; return false; }
            if (controller.residentOpen) { why = "the host has a tenant's menu open"; return false; }
            wait = false;
            int slash = target == null ? -1 : target.IndexOf('/');
            int number;
            if (slash <= 0 || slash == target.Length - 1 || !int.TryParse(target.Substring(0, slash), NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < 0) { why = "the renovation's name is not valid (" + target + ")"; return false; }
            string upgradeId = target.Substring(slash + 1);
            TenementApartment apartment = number == 0 ? null : controller.GetApartmentFromNumber(number);
            if (number != 0 && (apartment == null || apartment.type == null)) { why = "the host has no apartment " + number; return false; }
            TenementUpgrade upgrade = FindUpgrade(controller, apartment, upgradeId);
            TenementContractor contractor = FindContractor(contractorId);
            if (upgrade == null) { why = "the host's game does not know the renovation " + upgradeId; return false; }
            if (contractor == null) { why = "the host's game could not load the contractor " + contractorId; return false; }
            RenovationInfo info = Renovations.Get(target);
            if (info == null || info.ApartmentId != number) { why = "the host's tenement has no renovation " + target; return false; }
            if (info.State != (final ? RenovationState.AwaitingFinalPayment : RenovationState.Available)) { why = "on the host this renovation is " + info.State + ", not " + (final ? "waiting for its final payment" : "available"); return false; }
            UpgradeType.ApartmentType size = apartment == null ? UpgradeType.ApartmentType.Large : apartment.type.size;
            if (!contractor.CanUpgrade(upgrade, size)) { why = "this contractor does not do this renovation"; return false; }
            if (!final && !upgrade.CanUpgrade(apartment, false, contractor)) { why = "on the host a renovation it needs first is missing"; return false; }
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
                        if (DifficultyController.instance == null || DifficultyController.instance.currentDifficultyInfo == null || upgrade.requiredItems == null) { why = "the host's game has no difficulty settings loaded"; return false; }
                        foreach (TenementUpgrade.UpgradeItem item in upgrade.requiredItems)
                        {
                            if (item == null || item.Item == null) { why = "a material of this renovation is missing from the host's game"; return false; }
                            int count = DifficultyController.instance.currentDifficultyInfo.GetRenovationResourceCost(item.itemAmount);
                            if (count < 0) { why = "a material amount is not valid"; return false; }
                            if (count > 0) costs.Add(new KeyValuePair<int, int>(item.Item.ID, count));
                        }
                    }
                }
            }
            List<KeyValuePair<int, int>> merged;
            if (!RenovationCost.TryMerge(costs, out merged)) { why = "the materials list is not valid"; return false; }
            string text = RenovationWire.Quote(id, actor, oc, rm, merged);
            RenovationMessage check;
            if (!RenovationWire.TryParse(text, out check)) { why = "the price could not be written"; return false; }
            quote = text;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationQuoteGame.TryQuote", e);
            why = "the host's game failed: " + e.GetType().Name;
            return false;
        }
    }

    // The renovation as the tenement itself lists it: the groups of the apartment's type, or of the building for
    // number 0, the way the framework's renovation list finds them. A guest asks from wherever its contractor is,
    // so the asset need not be loaded on the host, and a loaded copy can exist twice.
    internal static TenementUpgrade FindUpgrade(TenementController controller, TenementApartment apartment, string id)
    {
        if (string.IsNullOrEmpty(id) || controller == null) return null;
        object owner = apartment == null ? (object)controller.general : apartment.type;
        TenementUpgrade found = null;
        if (owner != null)
        {
            foreach (FieldInfo field in owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.FieldType != typeof(TenementUpgradeGroup)) continue;
                TenementUpgradeGroup group = field.GetValue(owner) as TenementUpgradeGroup;
                if (group == null || group.updateGroup == null) continue;
                foreach (TenementUpgrade upgrade in group.updateGroup)
                {
                    if (upgrade == null || upgrade.Id != id) continue;
                    if (found != null && found != upgrade) return null;
                    found = upgrade;
                }
            }
        }
        return found ?? FindLoaded(id);
    }

    private static TenementUpgrade FindLoaded(string id)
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
