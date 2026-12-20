// Rent amounts are expressed in the game's smallest currency unit: OC or tenths of RM.
internal static class RentSplit
{
    public static bool IsRentCredit(int call, bool real)
    {
        return (call == 0 && !real) || (call == 1 && real);
    }

    public static long Share(long total, int players, int index)
    {
        if (total < 0 || players <= 0 || index < 0 || index >= players) return -1;
        return total / players + (index < total % players ? 1 : 0);
    }
}
