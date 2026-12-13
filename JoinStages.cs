// Pure: which step of joining a host's world this guest is in, for the join screen.
internal static class JoinStages
{
    internal enum Step { None = -1, Asking = 0, HostSending = 1, Placing = 2, Loading = 3, Arriving = 4 }

    internal static readonly string[] Names =
    {
        "Asking the host to join",
        "The host saves and sends its world",
        "Unpacking the world",
        "Loading the world",
        "Placing you in the world",
    };

    internal static Step Of(bool pending, bool accepted, bool placing, bool loading, bool loaded, bool spawnPending, bool following)
    {
        if (following) return Step.None;
        if (loaded) return spawnPending ? Step.Arriving : Step.None;
        if (loading) return Step.Loading;
        if (placing) return Step.Placing;
        if (pending) return accepted ? Step.HostSending : Step.Asking;
        return Step.None;
    }

    internal static string Clock(float seconds)
    {
        if (seconds < 0f) seconds = 0f;
        int s = (int)seconds;
        return s < 60 ? s + " s" : (s / 60) + ":" + (s % 60).ToString("00");
    }
}
