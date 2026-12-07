using System;

// The renovation channel: the host's half answers guests, a guest's half answers the host.
internal static class RenovationSync
{
    public static bool Install()
    {
        RenovationHostFlow.Install();
        return RenovationGuestFlow.Install();
    }

    public static bool Register()
    {
        return Session.Register(RenovationWire.Channel, Handle);
    }

    public static void Handle(ulong from, string text)
    {
        try
        {
            RenovationMessage message;
            if (!RenovationWire.TryParse(text, out message)) return;
            if (Session.IsHost) RenovationHostFlow.Handle(from, message);
            else RenovationGuestFlow.Handle(from, message, text);
        }
        catch (Exception e) { CoopLog.Once("RenovationSync.Handle", e); }
    }

    public static void Tick()
    {
        RenovationHostFlow.Tick();
        RenovationGuestFlow.Tick();
    }

    public static void Reset()
    {
        RenovationHostFlow.Reset();
        RenovationGuestFlow.Reset();
    }
}
