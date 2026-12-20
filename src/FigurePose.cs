using System;
using System.Collections.Generic;
using UnityEngine;

// Baked animations on a figure. Every frame, after the Animator has posed the body, the running clips are written over
// that pose in the order of the layers, each faded in and out, so a seated figure can play the guitar. Then the head and
// upper back bend to where the player looks, and whatever hangs on the body is moved along: the smoking arm,
// and the held items.
internal sealed class FigurePose : MonoBehaviour
{
    internal enum Layer { Sit, GuitarHold, GuitarPlay, Swing, Emote, Sleep, SleepArm }

    private const string Hips = "spine";
    private static readonly float[] FadeIn = { 0.35f, 0.3f, 0.25f, 0.08f, 0.35f, 0.5f, 0.8f };
    private static readonly float[] FadeOut = { 0.3f, 0.3f, 0.35f, 0.2f, 0.3f, 0.4f, 0.6f };

    // How much of the view's angle each bone takes, parents first: the rest is left to the eyes. The arms do not swing
    // along with the back, except with a guitar, which hangs on the chest.
    private static readonly string[] LookBones = { "spine.002", "spine.003", "spine.005", "spine.006", "upper_arm.L", "upper_arm.R" };
    private static readonly float[] BendShare = { 0.08f, 0.12f, 0.2f, 0.35f };
    private static readonly float[] TurnShare = { 0.06f, 0.1f, 0.3f, 0.44f };
    private const int Chest = 1, FirstArm = 4;
    private const float MostTurn = 90f;
    private const float LookSpeed = 12f;
    private const float LookLeast = 0.2f;
    private int[] lookAt;
    private bool noLook;
    // Degrees: x to the right, y down.
    private Vector2 look, lookGoal;

    private sealed class Slot
    {
        public EmoteClip Clip;
        // Where each bone of the clip is in the figure's bone list.
        public int[] Bones;
        public float Weight, Seconds;
        public bool On;
        // Played once, waiting at HoldAt while Held.
        public bool Once, Held;
        public float HoldAt;
    }

    private readonly Slot[] slots = new Slot[FadeIn.Length];
    private readonly List<Transform> bones = new List<Transform>();
    private readonly List<string> names = new List<string>();
    private readonly List<HeldFollow> held = new List<HeldFollow>();
    private Dictionary<string, Transform> byName;
    private Quaternion[] under = new Quaternion[0], wrote = new Quaternion[0], pose = new Quaternion[0];
    private bool[] any = new bool[0];
    private int hips = -1;
    private Vector3 hipsUnder, hipsWrote;

    private static FigurePose On(Animator anim, bool make)
    {
        if (anim == null) return null;
        FigurePose p = anim.GetComponent<FigurePose>();
        return p != null || !make ? p : anim.gameObject.AddComponent<FigurePose>();
    }

    internal static bool Running(Animator anim)
    {
        FigurePose p = On(anim, false);
        return p != null && p.enabled;
    }

    // Null when this body does not have the clip's bones. A clip that already runs on the layer goes on.
    internal static FigurePose Play(Animator anim, Layer layer, EmoteClip clip, float seconds)
    {
        if (anim == null || clip == null) return null;
        FigurePose p = On(anim, true);
        Slot s = p.slots[(int)layer];
        if (s == null || s.Clip != clip)
        {
            int[] map = p.Map(clip);
            if (map == null) return null;
            p.slots[(int)layer] = s = new Slot { Clip = clip, Bones = map };
        }
        if (!s.On)
        {
            s.On = true;
            s.Once = s.Held = false;
            s.Seconds = seconds;
        }
        p.enabled = true;
        return p;
    }

    internal static void Stop(Animator anim, Layer layer)
    {
        FigurePose p = On(anim, false);
        if (p != null) p.Stop(layer);
    }

    internal void Stop(Layer layer)
    {
        Slot s = slots[(int)layer];
        if (s != null) s.On = s.Held = false;
    }

    internal float Seconds(Layer layer)
    {
        Slot s = slots[(int)layer];
        return s == null ? 0f : s.Seconds;
    }

    internal void Seek(Layer layer, float seconds)
    {
        Slot s = slots[(int)layer];
        if (s != null) s.Seconds = seconds;
    }

    // Once from the start, waiting at holdAt until Release.
    internal static void PlayHeld(Animator anim, Layer layer, EmoteClip clip, float holdAt)
    {
        FigurePose p = Play(anim, layer, clip, 0f);
        if (p == null) return;
        Slot s = p.slots[(int)layer];
        s.Once = s.Held = true;
        s.HoldAt = holdAt;
        s.Seconds = 0f;
    }

    internal static void Release(Animator anim, Layer layer)
    {
        FigurePose p = On(anim, false);
        if (p != null && p.slots[(int)layer] != null) p.slots[(int)layer].Held = false;
    }

    // Degrees from straight ahead: down and right are positive, as the camera counts.
    internal static void Look(Animator anim, float down, float right)
    {
        Vector2 goal = new Vector2(Mathf.Clamp(right, -MostTurn, MostTurn), down);
        bool any = goal.magnitude > LookLeast;
        FigurePose p = On(anim, any);
        if (p == null || p.noLook) return;
        p.lookGoal = goal;
        if (!any || (p.lookAt == null && !p.FindLook())) return;
        p.enabled = true;
    }

    // How far to the right the figure looks at the moment.
    internal static float Turned(Animator anim)
    {
        FigurePose p = On(anim, false);
        return p == null ? 0f : p.look.x;
    }

    private bool FindLook()
    {
        lookAt = Places(LookBones);
        noLook = lookAt == null;
        if (noLook) CoopLog.Once("FigurePose.look", "coop: a figure has other bones, its head does not follow the view");
        return !noLook;
    }

    internal static Transform Bone(Animator anim, string name)
    {
        FigurePose p = On(anim, true);
        Transform t;
        return p != null && p.Named(name, out t) ? t : null;
    }

    private bool Named(string name, out Transform t)
    {
        if (byName == null)
        {
            byName = new Dictionary<string, Transform>();
            foreach (Transform c in GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(c.name)) byName[c.name] = c;
        }
        return byName.TryGetValue(name, out t) && t != null;
    }

    private int[] Map(EmoteClip clip)
    {
        return Places(clip.Bones);
    }

    private int[] Places(string[] wanted)
    {
        Transform t;
        for (int i = 0; i < wanted.Length; i++) if (!Named(wanted[i], out t)) return null;
        int[] map = new int[wanted.Length];
        for (int i = 0; i < map.Length; i++)
        {
            map[i] = names.IndexOf(wanted[i]);
            if (map[i] >= 0) continue;
            Named(wanted[i], out t);
            map[i] = bones.Count;
            bones.Add(t);
            names.Add(wanted[i]);
            if (wanted[i] == Hips) hips = map[i];
        }
        Array.Resize(ref under, bones.Count);
        Array.Resize(ref wrote, bones.Count);
        Array.Resize(ref pose, bones.Count);
        Array.Resize(ref any, bones.Count);
        return map;
    }

    private void LateUpdate()
    {
        try
        {
            PuppetSmoke smoke = GetComponent<PuppetSmoke>();
            // The smoking hand finds the lips of a level head.
            Vector2 goal = smoke != null ? Vector2.zero : lookGoal;
            look = Vector2.Lerp(look, goal, 1f - Mathf.Exp(-LookSpeed * Time.unscaledDeltaTime));
            bool looking = look.magnitude > LookLeast || goal.magnitude > LookLeast;
            if (!Advance(Time.unscaledDeltaTime) && !looking)
            {
                look = Vector2.zero;
                PutBack();
                enabled = false;
                return;
            }
            Write();
            if (looking) Bend();
            if (smoke != null) smoke.Step();
            GetComponentsInChildren(false, held);
            for (int i = 0; i < held.Count; i++) held[i].Step();
        }
        catch (Exception e)
        {
            CoopLog.Once("FigurePose", e);
            enabled = false;
        }
    }

    // False once every clip has faded out.
    private bool Advance(float dt)
    {
        bool live = false;
        for (int i = 0; i < slots.Length; i++)
        {
            Slot s = slots[i];
            if (s == null) continue;
            s.Seconds += dt;
            if (s.Held && s.Seconds > s.HoldAt) s.Seconds = s.HoldAt;
            if (s.Once && s.Seconds >= s.Clip.Length - FadeOut[i]) s.On = false;
            s.Weight = Mathf.Clamp01(s.Weight + (s.On ? dt / FadeIn[i] : -dt / FadeOut[i]));
            if (s.On || s.Weight > 0f) live = true;
        }
        return live;
    }

    private void Write()
    {
        // A bone that still has what was written last frame was not posed by the Animator since (it is paused): its own
        // pose is the one from before, or the fade would add up on itself.
        for (int i = 0; i < bones.Count; i++)
        {
            if (bones[i] == null) continue;
            Quaternion now = bones[i].localRotation;
            if (!any[i] || now != wrote[i]) under[i] = now;
            pose[i] = under[i];
        }
        Vector3 at = Vector3.zero;
        if (hips >= 0 && bones[hips] != null)
        {
            Vector3 now = bones[hips].localPosition;
            if (!any[hips] || now != hipsWrote) hipsUnder = now;
            at = hipsUnder;
        }
        for (int k = 0; k < slots.Length; k++)
        {
            Slot s = slots[k];
            if (s == null || s.Weight <= 0f) continue;
            int a, b;
            float f, w = Smoking.Smooth(s.Weight);
            if (s.Once) s.Clip.AtOnce(s.Seconds, out a, out b, out f);
            else s.Clip.At(s.Seconds, out a, out b, out f);
            for (int i = 0; i < s.Bones.Length; i++)
            {
                int n = s.Bones[i];
                pose[n] = Quaternion.Slerp(pose[n], Quaternion.Slerp(Rotation(s.Clip, a, i), Rotation(s.Clip, b, i), f), w);
                if (n == hips) at = Vector3.Lerp(at, Vector3.Lerp(HipsAt(s.Clip, a), HipsAt(s.Clip, b), f), w);
            }
        }
        for (int i = 0; i < bones.Count; i++)
        {
            if (bones[i] == null) continue;
            bones[i].localRotation = pose[i];
            wrote[i] = bones[i].localRotation;
            any[i] = true;
        }
        if (hips < 0 || bones[hips] == null) return;
        bones[hips].localPosition = at;
        hipsWrote = bones[hips].localPosition;
    }

    // Over whatever the figure does. Each bone takes its share of the turn and of the bend so that together they are one
    // turn and one bend, and the head never tips to the side.
    private void Bend()
    {
        if (lookAt == null) return;
        Quaternion body = transform.rotation, back = Quaternion.Inverse(body), turned = Quaternion.identity, chest = Quaternion.identity;
        float guitar = Mathf.Max(Share(Layer.GuitarHold), Share(Layer.GuitarPlay));
        for (int i = 0; i < lookAt.Length; i++)
        {
            Quaternion by;
            if (i < FirstArm)
            {
                Quaternion next = turned * Quaternion.AngleAxis(look.x * TurnShare[i], Vector3.up);
                by = next * Quaternion.AngleAxis(look.y * BendShare[i], Vector3.right) * Quaternion.Inverse(turned);
                turned = next;
                if (i <= Chest) chest = by * chest;
            }
            else by = Quaternion.Slerp(Quaternion.Inverse(chest), Quaternion.identity, guitar);
            int n = lookAt[i];
            if (bones[n] == null) continue;
            bones[n].rotation = body * by * back * bones[n].rotation;
            wrote[n] = bones[n].localRotation;
        }
    }

    private float Share(Layer layer)
    {
        Slot s = slots[(int)layer];
        return s == null ? 0f : Smoking.Smooth(s.Weight);
    }

    private void PutBack()
    {
        for (int i = 0; i < bones.Count; i++)
        {
            if (any[i] && bones[i] != null && bones[i].localRotation == wrote[i]) bones[i].localRotation = under[i];
            if (any[i] && i == hips && bones[i] != null && bones[i].localPosition == hipsWrote) bones[i].localPosition = hipsUnder;
            any[i] = false;
        }
    }

    private static Quaternion Rotation(EmoteClip clip, int frame, int bone)
    {
        int k = (frame * clip.Bones.Length + bone) * 4;
        float[] r = clip.Rotations;
        return new Quaternion(r[k], r[k + 1], r[k + 2], r[k + 3]).normalized;
    }

    private static Vector3 HipsAt(EmoteClip clip, int frame)
    {
        return new Vector3(clip.Hips[frame * 3], clip.Hips[frame * 3 + 1], clip.Hips[frame * 3 + 2]);
    }
}
