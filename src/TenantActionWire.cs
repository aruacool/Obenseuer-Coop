using System;
using System.Globalization;

internal sealed class TenantActionMessage
{
    public string Action;
    public int Sequence;
    public int Apartment;
    public int Resident;
}

internal static class TenantRemoteScope
{
    private static int depth;
    public static bool Active { get { return depth > 0; } }
    public static T Run<T>(Func<T> action)
    {
        depth++;
        try { return action(); }
        finally { depth--; }
    }
}

internal static class TenantActionWire
{
    public const string Channel = "tenant-action";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Request(string action, int sequence, int apartment, int resident)
    {
        return string.Format(Inv, "TA1|{0}|{1}|{2}|{3}", action, sequence, apartment, resident);
    }

    public static string Response(int sequence, bool accepted)
    {
        return string.Format(Inv, "TAR|{0}|{1}", sequence, accepted ? 1 : 0);
    }

    public static bool TryResponse(string text, out int sequence, out bool accepted)
    {
        sequence = 0;
        accepted = false;
        if (string.IsNullOrEmpty(text) || text.Length > 32) return false;
        string[] parts = text.Split('|');
        if (parts.Length != 3 || parts[0] != "TAR" || (parts[2] != "0" && parts[2] != "1")) return false;
        if (!int.TryParse(parts[1], NumberStyles.None, Inv, out sequence) || sequence <= 0) return false;
        accepted = parts[2] == "1";
        return true;
    }

    public static bool TryParse(string text, out TenantActionMessage message)
    {
        message = null;
        if (string.IsNullOrEmpty(text) || text.Length > 80) return false;
        string[] parts = text.Split('|');
        if (parts.Length != 5 || parts[0] != "TA1") return false;
        if (parts[1] != "R" && parts[1] != "E" && parts[1] != "C") return false;
        int sequence, apartment, resident;
        if (!int.TryParse(parts[2], NumberStyles.None, Inv, out sequence) || sequence <= 0) return false;
        if (!int.TryParse(parts[3], NumberStyles.None, Inv, out apartment) || apartment < 2 || apartment > 10000) return false;
        if (!int.TryParse(parts[4], NumberStyles.None, Inv, out resident) || resident <= 0) return false;
        message = new TenantActionMessage { Action = parts[1], Sequence = sequence, Apartment = apartment, Resident = resident };
        return true;
    }
}
