using System;
using System.IO;

internal static class EmoteTests
{
    internal static void Run()
    {
        string name;
        float at;
        foreach (string dance in EmoteWire.Twerks)
            Assert(EmoteWire.Parse(EmoteWire.Dance(dance, 12.34f), out name, out at) && name == dance && Math.Abs(at - 12.34f) < 0.001f, "a dance round-trips: " + dance);
        foreach (double roll in new[] { 0.0, 0.2, 0.34, 0.5, 0.67, 0.99, 0.999999 })
        {
            Assert(Array.IndexOf(EmoteWire.Twerks, EmoteWire.Pick(null, roll)) >= 0, "a first dance is one of the three");
            foreach (string last in EmoteWire.Twerks) Assert(EmoteWire.Pick(last, roll) != last && Array.IndexOf(EmoteWire.Twerks, EmoteWire.Pick(last, roll)) >= 0, "the next dance is another one");
        }
        Assert(EmoteWire.Pick(null, 0.0) == "twerk_a" && EmoteWire.Pick(null, 0.5) == "twerk_b" && EmoteWire.Pick(null, 0.99) == "twerk_c", "each dance can come first");
        Assert(EmoteWire.Pick("twerk_b", 0.0) == "twerk_a" && EmoteWire.Pick("twerk_b", 0.9) == "twerk_c", "and each can follow");
        Assert(EmoteWire.Parse(EmoteWire.Stop(), out name, out at) && name == null, "a stop round-trips");
        foreach (string bad in new[] { null, "", "EMO|", "EMO|twerk", "EMO|other|1", "EMO|twerk|-1", "EMO|twerk|NaN", "EMO|twerk|1e9", "EMO|twerk|1", "EMO|twerk_d|1", "EMO|twerk|99999999", "EMO|twerk|1|2", "SMK|1" })
            Assert(!EmoteWire.Parse(bad, out name, out at), "refused: " + bad);

        EmoteClip clip = null;
        foreach (string dance in EmoteWire.Twerks)
        {
            clip = Smooth(dance, 22, true);
            Assert(clip.Bones[0] == "spine", "the hips first");
        }
        Smooth("sit", 22, true);
        EmoteClip sleep = Smooth("sleep", 22, true), arm = Smooth("sleep_arm", 3, true);
        Assert(sleep.Bones[0] == "spine" && sleep.Frames == arm.Frames && sleep.Fps == arm.Fps, "the arm over a friend keeps time with the sleeper");
        for (int i = 0; i < 3; i++) Assert(arm.Bones[i].EndsWith(".R") && Array.IndexOf(sleep.Bones, arm.Bones[i]) >= 0, "it moves the upper arm only");
        EmoteClip hold = Smooth("guitar_hold", 13, true), play = Smooth("guitar_play", 13, true), swing = Smooth("swing", 13, false);
        for (int i = 0; i < 13; i++) Assert(hold.Bones[i] == play.Bones[i] && hold.Bones[i] == swing.Bones[i] && hold.Bones[i] != "spine", "the upper body clips leave the legs alone");

        int a, c;
        float blend;
        clip.At(clip.Length * 3f + 0.5f / clip.Fps, out a, out c, out blend);
        Assert(a == 0 && c == 1 && Math.Abs(blend - 0.5f) < 0.02f, "time wraps around the loop");
        clip.At(clip.Length - 0.25f / clip.Fps, out a, out c, out blend);
        Assert(a == clip.Frames - 1 && c == 0, "the last frame blends into the first");
        swing.AtOnce(swing.Length * 2f, out a, out c, out blend);
        Assert(a == swing.Frames - 1 && c == a && blend == 0f, "a clip played once stays on its last frame");
        swing.AtOnce(9.5f / swing.Fps, out a, out c, out blend);
        Assert(a == 9 && c == 10 && Math.Abs(blend - 0.5f) < 0.01f, "and runs frame by frame before that");
    }

    private static EmoteClip Smooth(string name, int bones, bool loops)
    {
        EmoteClip clip;
        using (Stream s = typeof(EmoteTests).Assembly.GetManifestResourceStream(name + ".emote")) clip = EmoteClip.Read(s);
        Assert(clip.Bones.Length == bones, name + " has " + bones + " bones");
        Assert(clip.Length >= 0.5f && clip.Length <= 8f, name + " is " + clip.Length + " s long");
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
        Assert(!loops || seam <= inside + 1e-4 && hipsSeam <= hipsInside + 1e-5, name + " closes without a jump");
        // A real glitch (a bone flipping round) is far beyond this; the dances snap up to about 41 degrees in a frame on purpose.
        Assert(inside < (loops ? 0.75 : 1.4), "no bone of " + name + " snaps: " + inside);
        return clip;
    }

    private static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception("Emote: " + what);
    }
}
