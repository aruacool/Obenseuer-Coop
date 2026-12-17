using System;

// Pure rules for joining a host's world, with no game types so tests/PayCore.Tests can run them: when the host's game
// can really ship its world, the HST line that tells the guests, how a refusal is classified and told, and when the
// guest's automatic join sends, waits or gives up.
internal static class HostReadyRule
{
    private const int Awake = 0;
    private const int Arrest = 9;

    // The game's kinds of rest (WaitingController.Type): asleep, passed out or any wait may be saved past, an arrest may not.
    internal static bool RestAllowsSave(int rest)
    {
        return rest > Awake && rest != Arrest;
    }

    // Only card tables hold the Save button back, and saving is not switched off by the difficulty.
    internal static bool CardsAllowSave(int blockers, int cardTables, bool byDifficulty)
    {
        return !byDifficulty && blockers > 0 && cardTables == blockers;
    }

    // Why the host cannot ship its world right now, in words for the log and for the waiting guest. Empty when it can.
    internal static string Reason(bool inWorld, bool loading, bool changeDelay, string saveRefusal, bool canSave)
    {
        if (!inWorld) return "the host is not in a world";
        if (loading) return "the host is loading a save";
        if (changeDelay) return "the host is changing area";
        if (!string.IsNullOrEmpty(saveRefusal)) return saveRefusal;
        if (!canSave) return "the host's game is still busy loading or saving";
        return "";
    }
}

internal struct HstInfo
{
    public bool InWorld;
    public string Scene;
    public string Build;
    public bool SavesOff;
    public string Scale;
    public bool Ready;
    public string Why;
}

internal static class HstWire
{
    internal const int MaxText = 64;
    internal const int MaxWhy = 120;

    internal static string Format(bool inWorld, string scene, string build, bool savesOff, string scale, string notReady)
    {
        return "HST|" + (inWorld ? "1" : "0") + "|" + (inWorld ? scene : "") + "|" + build + "|" + (savesOff ? "1" : "0") + "|" + scale + "|" + (inWorld && notReady.Length == 0 ? "1" : "0") + "|" + Why(notReady);
    }

    private static string Why(string text)
    {
        text = text.Replace('|', '/');
        return text.Length > MaxWhy ? text.Substring(0, MaxWhy) : text;
    }

    // Accepts four to eight fields. Without the seventh field the host is ready when it is in a world; the eighth says
    // why it is not ready.
    internal static bool TryParse(string text, out HstInfo info)
    {
        info = new HstInfo();
        if (text == null) return false;
        string[] parts = text.Split('|');
        int n = parts.Length;
        if (n < 4 || n > 8 || parts[0] != "HST") return false;
        if (parts[1] != "0" && parts[1] != "1") return false;
        if (n >= 5 && parts[4] != "0" && parts[4] != "1") return false;
        if (n >= 7 && parts[6] != "0" && parts[6] != "1") return false;
        if (parts[2].Length > MaxText || parts[3].Length > MaxText || (n == 8 && parts[7].Length > MaxWhy)) return false;
        info.InWorld = parts[1] == "1" && parts[2].Length > 0;
        info.Scene = parts[2];
        info.Build = parts[3];
        info.SavesOff = n >= 5 && parts[4] == "1";
        info.Scale = n >= 6 ? parts[5] : null;
        info.Ready = info.InWorld && (n < 7 || parts[6] == "1");
        info.Why = n == 8 && !info.Ready ? parts[7] : "";
        return true;
    }
}

internal static class JoinRefusal
{
    internal const string AckRefused = "0";
    internal const string AckAccepted = "1";
    internal const string AckRetry = "2";

    // A refusal that goes away by itself: the host's game is busy. Only these are listed as final, every other
    // reason is treated as one to retry, and the guest shows the last one if it gives up.
    internal static bool IsTransient(string reason)
    {
        if (string.IsNullOrEmpty(reason)) return true;
        if (reason.StartsWith("the host's difficulty has saving turned off", StringComparison.Ordinal)) return false;
        if (reason.StartsWith("this machine is not the host", StringComparison.Ordinal)) return false;
        if (reason.EndsWith("is not a lobby member", StringComparison.Ordinal)) return false;
        return true;
    }

    internal static string AckKind(bool transient)
    {
        return transient ? AckRetry : AckRefused;
    }

    internal static string Ack(string kind, string reason)
    {
        return "WACK|" + kind + "|" + reason;
    }

    // kind is "0" refused for good, "1" accepted, "2" refused for now. False for anything else.
    internal static bool TryParseAck(string text, out string kind, out string reason)
    {
        kind = "";
        reason = "";
        if (text == null) return false;
        string[] parts = text.Split(new char[] { '|' }, 3);
        if (parts.Length != 3 || parts[0] != "WACK") return false;
        if (parts[1] != AckRefused && parts[1] != AckAccepted && parts[1] != AckRetry) return false;
        kind = parts[1];
        reason = parts[2];
        return true;
    }
}

internal static class AckEffect
{
    // What an answer to a join request does to the guest: whether the automatic join stays armed, and whether the
    // reason is shown. A refusal that will pass arms it (a manual press included) and shows nothing, a refusal for
    // good shows its reason and disarms it. canArm: guest on the main menu, not in a world, no reload wait.
    internal static void Of(string kind, bool armed, bool canArm, out bool armedAfter, out bool showReason)
    {
        showReason = false;
        armedAfter = armed;
        if (kind == JoinRefusal.AckRetry) armedAfter = armed || canArm;
        else if (kind == JoinRefusal.AckRefused)
        {
            armedAfter = false;
            showReason = true;
        }
    }
}

internal enum AutoJoinStep { Wait, Hold, Send, GiveUp }

internal static class AutoJoinRule
{
    internal const float Retry = 2f;
    internal const float Window = 15f;

    // autoStart is -1 until the host first counts as ready, and goes back to -1 when it stops being ready.
    internal static AutoJoinStep Next(bool hostReady, bool requestPending, float now, ref float autoStart, float lastAttempt)
    {
        if (!hostReady)
        {
            autoStart = -1f;
            return AutoJoinStep.Wait;
        }
        if (autoStart < 0f) autoStart = now;
        if (now - autoStart > Window) return AutoJoinStep.GiveUp;
        if (requestPending || now - lastAttempt < Retry) return AutoJoinStep.Hold;
        return AutoJoinStep.Send;
    }
}
