using System;
using System.IO;

internal static class EmoteTests
{
    internal static void Run()
    {
        string name;
        float at;
        Assert(EmoteWire.Parse(EmoteWire.Dance(EmoteWire.Twerk, 12.34f), out name, out at) && name == "twerk" && Math.Abs(at - 12.34f) < 0.001f, "a dance round-trips");
        Assert(EmoteWire.Parse(EmoteWire.Stop(), out name, out at) && name == null, "a stop round-trips");
        foreach (string bad in new[] { null, "", "EMO|", "EMO|twerk", "EMO|other|1", "EMO|twerk|-1", "EMO|twerk|NaN", "EMO|twerk|1e9", "EMO|twerk|99999999", "EMO|twerk|1|2", "SMK|1" })
            Assert(!EmoteWire.Parse(bad, out name, out at), "refused: " + bad);

        EmoteClip clip;
        using (Stream s = typeof(EmoteTests).Assembly.GetManifestResourceStream("twerk.emote")) clip = EmoteClip.Read(s);
        int bones = clip.Bones.Length;
        Assert(bones == 22 && clip.Bones[0] == "spine", "22 bones, the hips first");
        Assert(clip.Length >= 2f && clip.Length <= 6f, "a loop of 2 to 6 seconds: " + clip.Length);
        double inside = 0, seam = 0, hipsInside = 0, hipsSeam = 0;
        for (int f = 0; f < clip.Frames; f++)
        {
            int n = (f + 1) % clip.Frames;
            bool last = n == 0;
            for (int b = 0; b < bones; b++)
            {
                double dot = 0, length = 0;
                for (int i = 0; i < 4; i++)
                {
                    double v = clip.Rotations[(f * bones + b) * 4 + i];
                    dot += v * clip.Rotations[(n * bones + b) * 4 + i];
                    length += v * v;
                }
                Assert(Math.Abs(length - 1) < 0.001, "unit rotation, frame " + f + " " + clip.Bones[b]);
                double step = 2 * Math.Acos(Math.Min(1, Math.Abs(dot)));
                if (last) seam = Math.Max(seam, step);
                else inside = Math.Max(inside, step);
            }
            double move = 0;
            for (int i = 0; i < 3; i++) move += Math.Pow(clip.Hips[n * 3 + i] - clip.Hips[f * 3 + i], 2);
            if (last) hipsSeam = Math.Sqrt(move);
            else hipsInside = Math.Max(hipsInside, Math.Sqrt(move));
        }
        Assert(seam <= inside + 1e-4 && hipsSeam <= hipsInside + 1e-5, "the loop closes without a jump");
        Assert(inside < 0.7, "no bone snaps more than 40 degrees in one frame: " + inside);

        int a, c;
        float blend;
        clip.At(clip.Length * 3f + 0.5f / clip.Fps, out a, out c, out blend);
        Assert(a == 0 && c == 1 && Math.Abs(blend - 0.5f) < 0.02f, "time wraps around the loop");
        clip.At(clip.Length - 0.25f / clip.Fps, out a, out c, out blend);
        Assert(a == clip.Frames - 1 && c == 0, "the last frame blends into the first");
    }

    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception("Emote: " + what);
    }
}
