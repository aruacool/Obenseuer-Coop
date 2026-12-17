using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// The baked animations in the mod file (emotes/), each read once. Null when one cannot be read; the log says why.
internal static class FigureClips
{
    internal const string Twerk = "twerk", Sit = "sit", GuitarHold = "guitar_hold", GuitarPlay = "guitar_play", Swing = "swing", Sleep = "sleep", SleepArm = "sleep_arm";
    // The guitar hangs on the chest the two guitar clips were made around: where its mesh is, from that bone.
    internal const string GuitarBone = "spine.003";
    internal static readonly Vector3 GuitarAt = new Vector3(-0.034394f, -0.070754f, 0.132672f);
    internal static readonly Quaternion GuitarTurn = new Quaternion(0.0656766f, 0.1458938f, 0.5265367f, 0.8349615f);
    // A swing waits here, the tool raised, for as long as the button is held.
    internal const int SwingRaised = 9;
    private static readonly Dictionary<string, EmoteClip> clips = new Dictionary<string, EmoteClip>();

    internal static EmoteClip Get(string name)
    {
        EmoteClip clip;
        if (clips.TryGetValue(name, out clip)) return clip;
        try
        {
            using (Stream s = typeof(FigureClips).Assembly.GetManifestResourceStream(name + ".emote"))
            {
                if (s == null) throw new FileNotFoundException(name + ".emote is not in the mod file");
                clip = EmoteClip.Read(s);
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("FigureClips." + name, e);
        }
        clips[name] = clip;
        return clip;
    }
}
