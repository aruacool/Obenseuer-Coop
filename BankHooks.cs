using System;
using System.Reflection;
using HarmonyLib;

// Guests may use the bank's currency exchange on their own copy of the bank (per-player).
// Accounts, deposits, withdrawals and loans live in the bank object of the host's world
// (Bank.accountData), not in the guest's profile, so they stay blocked for guests.
internal static class BankHooks
{
    public const string Blocked = "Bank accounts are not in co-op yet";
    private static bool installed;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".bank");
        try
        {
            Patch(harmony, typeof(BankPanel), "EnterBank", new[] { typeof(Bank), typeof(BankPanel.Mode) }, "PanelEnterPrefix", null);
            Patch(harmony, typeof(Bank), "DepositWithdraw", new[] { typeof(int), typeof(float) }, "RefuseBoolPrefix", null);
            Patch(harmony, typeof(Bank), "TakeLoan", new[] { typeof(Money.money) }, "RefusePrefix", null);
            Patch(harmony, typeof(Bank), "TakeRMLoan", new[] { typeof(int) }, "RefusePrefix", null);
            Patch(harmony, typeof(Bank), "TakeOCLoan", new[] { typeof(int) }, "RefusePrefix", null);
            Patch(harmony, typeof(Bank), "PayLoan", new[] { typeof(int) }, "RefusePrefix", null);
            Patch(harmony, typeof(Bank), "CreateAccount", Type.EmptyTypes, "RefusePrefix", null);
            Patch(harmony, typeof(Bank), "CreateAccountWithMoney", new[] { typeof(int), typeof(int) }, "RefusePrefix", null);
            Patch(harmony, typeof(Bank), "Exchange", new[] { typeof(int), typeof(bool) }, null, "ExchangePostfix");
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("BankHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    private static void Patch(Harmony harmony, Type type, string name, Type[] args, string prefix, string postfix)
    {
        MethodBase original = AccessTools.Method(type, name, args);
        if (original == null) throw new MissingMethodException(type.Name, name);
        harmony.Patch(original,
            prefix: prefix == null ? null : new HarmonyMethod(typeof(BankHooks), prefix),
            postfix: postfix == null ? null : new HarmonyMethod(typeof(BankHooks), postfix));
    }

    // Without the panel and refusal hooks a guest would get the full bank, so entry is refused then too.
    public static bool BlocksGuestEntry(Bank bank)
    {
        if (!installed) return true;
        return bank != null && (bank.mode == BankPanel.Mode.Deposit || bank.mode == BankPanel.Mode.WithdrawOnly);
    }

    public static void PanelEnterPrefix(ref BankPanel.Mode mode)
    {
        try
        {
            if (GuestSession.InHostWorld && mode == BankPanel.Mode.Both) mode = BankPanel.Mode.Exchange;
        }
        catch (Exception e)
        {
            CoopLog.Once("BankHooks.PanelEnter", e);
        }
    }

    public static bool RefusePrefix()
    {
        if (!GuestSession.InHostWorld) return true;
        GuestGate.Notice(GuestGate.KindBank, Blocked);
        return false;
    }

    public static bool RefuseBoolPrefix(ref bool __result)
    {
        if (!GuestSession.InHostWorld) return true;
        __result = false;
        GuestGate.Notice(GuestGate.KindBank, Blocked);
        return false;
    }

    public static void ExchangePostfix(bool __result)
    {
        try
        {
            if (__result && GuestSession.InHostWorld) GuestProfile.AfterTransfer();
        }
        catch (Exception e)
        {
            CoopLog.Once("BankHooks.Exchange", e);
        }
    }
}
