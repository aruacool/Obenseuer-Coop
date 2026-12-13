using System;
using System.Collections.Generic;
using System.Diagnostics;

// Diagnostics: a join loads at about one frame every 2.4 s. This times each co-op subsystem per frame, so a slow
// frame says whether the mod or the game took the time.
internal static class FrameProbe
{
    private const double SlowMs = 100.0;
    private const float LogEvery = 10f;
    private static readonly Stopwatch watch = new Stopwatch();
    private static readonly Dictionary<string, double> spent = new Dictionary<string, double>();
    private static double last;
    private static float nextLog;
    private static int slowFrames;
    private static double worstMs;
    private static string worstName = "";

    public static double ModMs { get; private set; }

    public static void Begin()
    {
        watch.Reset();
        watch.Start();
        last = 0.0;
    }

    public static void Mark(string name)
    {
        double now = watch.Elapsed.TotalMilliseconds;
        double used = now - last;
        last = now;
        if (used < SlowMs) return;
        double had;
        spent.TryGetValue(name, out had);
        spent[name] = had + used;
        if (used > worstMs) { worstMs = used; worstName = name; }
    }

    public static void End()
    {
        watch.Stop();
        ModMs = watch.Elapsed.TotalMilliseconds;
        float frame = UnityEngine.Time.unscaledDeltaTime;
        float now = UnityEngine.Time.unscaledTime;
        if (frame > 1f) slowFrames++;
        if (now < nextLog || (slowFrames == 0 && spent.Count == 0)) return;
        nextLog = now + LogEvery;
        string parts = "";
        foreach (KeyValuePair<string, double> e in spent) parts += (parts.Length > 0 ? ", " : "") + e.Key + " " + e.Value.ToString("0") + " ms";
        CoopLog.Log.Info("frames: " + slowFrames + " frame(s) over 1 s in the last " + LogEvery + " s (the last took " + frame.ToString("0.0") + " s, the co-op mod used "
            + (ModMs / 1000.0).ToString("0.00") + " s of it)" + (parts.Length > 0 ? "; slow co-op parts: " + parts + "; worst " + worstName + " " + worstMs.ToString("0") + " ms" : "; no co-op part was slow"));
        spent.Clear();
        slowFrames = 0;
        worstMs = 0.0;
        worstName = "";
    }
}
