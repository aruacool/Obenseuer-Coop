using System;

// Pure: which step of joining a host's world this guest is in, and how far the whole join is, for the join screen.
internal static class JoinStages
{
    internal enum Step { None = -1, Asking = 0, HostSaving = 1, Receiving = 2, Unpacking = 3, LoadingArea = 4, SettingUp = 5, Arriving = 6 }

    internal static readonly string[] Names =
    {
        "Asking the host",
        "The host saves the world",
        "Receiving the world",
        "Unpacking the world",
        "Loading the area",
        "Setting up the world",
        "Placing you",
    };

    // The share of the whole join each step takes, by how long they took in real joins.
    private static readonly float[] Weights = { 0.04f, 0.10f, 0.28f, 0.03f, 0.27f, 0.23f, 0.05f };
    // For a step with no measure of its own: how quickly the bar creeps on (seconds to about two thirds).
    private static readonly float[] Creep = { 1.5f, 4f, 6f, 0.5f, 5f, 6f, 1.5f };

    internal static Step Of(bool pending, bool accepted, bool sending, bool placing, bool loading, bool sceneDone, bool loaded, bool spawnPending, bool following)
    {
        if (following) return Step.None;
        if (loaded) return spawnPending ? Step.Arriving : Step.None;
        if (loading) return sceneDone ? Step.SettingUp : Step.LoadingArea;
        if (placing) return Step.Unpacking;
        if (pending) return !accepted ? Step.Asking : sending ? Step.Receiving : Step.HostSaving;
        return Step.None;
    }

    // part: how far the step is, 0 to 1, or below 0 when the step cannot tell; seconds: time in the step.
    internal static float Overall(Step step, float part, float seconds)
    {
        if (step == Step.None) return 0f;
        int i = (int)step;
        float start = 0f;
        for (int k = 0; k < i; k++) start += Weights[k];
        if (part < 0f || float.IsNaN(part)) part = Guess(seconds, Creep[i]);
        return Math.Min(1f, start + Weights[i] * Math.Min(1f, part));
    }

    // Never full: the step is not done until it says so.
    internal static float Guess(float seconds, float creep)
    {
        if (!(seconds > 0f)) return 0f;
        return 0.92f * (1f - (float)Math.Exp(-seconds / creep));
    }

    internal static string Megabytes(float part, int bytes)
    {
        if (bytes <= 0) return "";
        double all = bytes / 1048576.0;
        return (Math.Max(0f, Math.Min(1f, part)) * all).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " of "
            + all.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
    }

    internal static string Clock(float seconds)
    {
        if (seconds < 0f) seconds = 0f;
        int s = (int)seconds;
        return s < 60 ? s + " s" : (s / 60) + ":" + (s % 60).ToString("00");
    }
}
