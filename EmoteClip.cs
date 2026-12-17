using System;
using System.IO;
using System.Text;

// A baked, looping body animation for the game's player skeleton (emotes/pack_emote.py writes the file). Every frame
// holds the hips' local position and one local rotation per bone.
internal sealed class EmoteClip
{
    private const string Magic = "OCEM1";
    private const int MaxFrames = 2000;
    private const int MaxBones = 60;
    internal float Fps;
    internal int Frames;
    internal string[] Bones;
    // [frame * 3 + axis]
    internal float[] Hips;
    // [(frame * bones + bone) * 4 + x, y, z, w]
    internal float[] Rotations;

    internal float Length { get { return Frames / Fps; } }

    internal static EmoteClip Read(Stream from)
    {
        using (BinaryReader r = new BinaryReader(from, Encoding.UTF8))
        {
            if (Encoding.ASCII.GetString(r.ReadBytes(Magic.Length)) != Magic) throw new InvalidDataException("not an emote file");
            EmoteClip c = new EmoteClip();
            c.Fps = r.ReadSingle();
            c.Frames = r.ReadInt32();
            int bones = r.ReadInt32();
            if (!(c.Fps > 0f) || c.Frames < 2 || c.Frames > MaxFrames || bones < 1 || bones > MaxBones) throw new InvalidDataException("bad emote header");
            c.Bones = new string[bones];
            for (int i = 0; i < bones; i++) c.Bones[i] = r.ReadString();
            c.Hips = new float[c.Frames * 3];
            c.Rotations = new float[c.Frames * bones * 4];
            for (int f = 0; f < c.Frames; f++)
            {
                for (int i = 0; i < 3; i++) c.Hips[f * 3 + i] = r.ReadSingle();
                for (int i = 0; i < bones * 4; i++) c.Rotations[f * bones * 4 + i] = r.ReadInt16() / 32767f;
            }
            return c;
        }
    }

    // The same for a clip that is played once: it stays on its last frame.
    internal void AtOnce(float seconds, out int a, out int b, out float blend)
    {
        float at = Math.Max(0f, Math.Min(seconds * Fps, Frames - 1));
        a = (int)at;
        b = Math.Min(a + 1, Frames - 1);
        blend = at - a;
    }

    // The two frames around a time in the loop, and how far between them it is.
    internal void At(float seconds, out int a, out int b, out float blend)
    {
        double at = (double)seconds * Fps % Frames;
        if (at < 0) at += Frames;
        a = (int)at;
        if (a >= Frames) a = Frames - 1;
        b = (a + 1) % Frames;
        blend = (float)(at - a);
    }
}
