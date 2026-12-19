using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using ObenseuerCore;

internal enum RenovationApplyOutcome { Refused, Applied, Uncertain }

// Invoked only after a guest's exact charged profile and host ledger are durably recorded.
// A failure after entering game code is ambiguous and must never trigger an automatic refund.
internal static class RenovationApplyGame
{
    public static RenovationApplyOutcome Apply(string id, ulong actor, string target, string contractorId, bool final, string quoted)
    {
        string current;
        if (!RenovationQuoteGame.TryQuote(id, actor, target, contractorId, final, out current) || current != quoted) return RenovationApplyOutcome.Refused;
        TenementController controller = TenementController.instance;
        int slash = target.IndexOf('/');
        int number;
        if (controller == null || slash <= 0 || !int.TryParse(target.Substring(0, slash), NumberStyles.None, CultureInfo.InvariantCulture, out number)) return RenovationApplyOutcome.Refused;
        TenementApartment apartment = number == 0 ? null : controller.GetApartmentFromNumber(number);
        TenementUpgrade upgrade = RenovationQuoteGame.FindUpgrade(controller, apartment, target.Substring(slash + 1));
        TenementContractor contractor = RenovationQuoteGame.FindContractor(contractorId);
        if (upgrade == null || contractor == null || (number != 0 && apartment == null) || controller.completeUpgradesInstantly) return RenovationApplyOutcome.Refused;
        TenementUpgradeProgress progress = final ? FindProgress(controller, apartment, upgrade, number) : null;
        if (final && progress == null) return RenovationApplyOutcome.Refused;

        bool ignored = controller.ignoreUpgradePricesAndItems;
        TenementContractor oldContractor = controller.currentContractor;
        try
        {
            // Preserve all normal non-silent effects while preventing a second charge to the host.
            controller.ignoreUpgradePricesAndItems = true;
            controller.currentContractor = contractor;
            if (final) progress.FinishUpgrade(false);
            else progress = apartment == null ? controller.general.StartUpdate(upgrade, -1, false) : apartment.StartUpdate(upgrade, -1, false);
            if (progress == null) return RenovationApplyOutcome.Uncertain;
            TenementState.Touch();
            return RenovationApplyOutcome.Applied;
        }
        catch (Exception e)
        {
            CoopLog.Once("RenovationApplyGame.Apply", e);
            return RenovationApplyOutcome.Uncertain;
        }
        finally
        {
            controller.currentContractor = oldContractor;
            controller.ignoreUpgradePricesAndItems = ignored;
        }
    }

    private static TenementUpgradeProgress FindProgress(TenementController controller, TenementApartment apartment, TenementUpgrade upgrade, int number)
    {
        List<TenementUpgradeProgress> all = new List<TenementUpgradeProgress>();
        if (apartment != null) all.AddRange(apartment.GetApartmentProgresses());
        else if (controller.general != null)
        {
            foreach (FieldInfo field in typeof(TenementGeneral).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (field.FieldType == typeof(TenementUpgradeProgress)) all.Add(field.GetValue(controller.general) as TenementUpgradeProgress);
            }
        }
        TenementUpgradeProgress found = null;
        foreach (TenementUpgradeProgress candidate in all)
        {
            if (candidate == null || !candidate.upgradeReady || candidate.upgrade == null || !TenementUpgrade.IsSameUpgrade(candidate.upgrade, upgrade)) continue;
            if ((number == 0 && !candidate.generalUpgrade) || (number != 0 && (!candidate.apartmentUpgrade || candidate.apartmentNumber != number))) continue;
            if (found != null && found != candidate) return null;
            found = candidate;
        }
        return found;
    }
}
