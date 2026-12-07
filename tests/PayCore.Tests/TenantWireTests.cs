using System;

internal static class TenantWireTests
{
    public static void Run()
    {
        TenantActionMessage message;
        Check(TenantActionWire.TryParse(TenantActionWire.Request("R", 123, 2, 7), out message) && message.Action == "R" && message.Sequence == 123 && message.Apartment == 2 && message.Resident == 7, "rent round trip");
        Check(TenantActionWire.TryParse("TA1|E|1|3|7", out message) && message.Action == "E", "eviction parses");
        Check(TenantActionWire.TryParse("TA1|C|1|3|7", out message) && message.Action == "C", "cancel parses");
        Check(!TenantActionWire.TryParse("TA1|R|0|2|7", out message), "invalid sequence");
        Check(!TenantActionWire.TryParse("TA1|E|1|1|7", out message), "player apartment");
        Check(!TenantActionWire.TryParse("TA1|X|1|2|7", out message), "unknown operation");
        Check(!TenantActionWire.TryParse("TA1|R|1|2|7|x", out message), "extra field");
        int sequence;
        bool accepted;
        Check(TenantActionWire.TryResponse(TenantActionWire.Response(123, true), out sequence, out accepted) && sequence == 123 && accepted, "success response correlates");
        Check(TenantActionWire.TryResponse(TenantActionWire.Response(42, false), out sequence, out accepted) && sequence == 42 && !accepted, "failure response correlates");
        Check(!TenantActionWire.TryResponse("TAR|0|1", out sequence, out accepted), "zero response refused");
        Check(!TenantActionWire.TryResponse("TAR|3|2", out sequence, out accepted), "invalid response refused");
        Check(!TenantRemoteScope.Active, "initial scope clear");
        try
        {
            TenantRemoteScope.Run<int>(delegate { Check(TenantRemoteScope.Active, "scope active"); throw new Exception("expected"); });
        }
        catch (Exception e) { Check(e.Message == "expected", "exception preserved"); }
        Check(!TenantRemoteScope.Active, "scope cleared after exception");
    }

    private static void Check(bool condition, string why)
    {
        if (!condition) throw new Exception(why);
    }
}
