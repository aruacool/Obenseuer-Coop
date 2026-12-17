using System;
using System.Collections.Generic;
using UnityEngine;

// Plays an emote on a body: every frame, after the Animator has posed it, the clip's bones are written over that pose,
// faded in and out.
internal sealed class EmotePose : MonoBehaviour
{
    private const float FadeIn = 0.35f;
    private const float FadeOut = 0.3f;
    private EmoteClip clip;
    private Transform[] bones;
    private Quaternion[] under;
    private Quaternion[] wrote;
    private Vector3 hipsUnder, hipsWrote;
    private bool any;
    private float weight;
    private bool ending;
    internal float Seconds;

    internal static EmotePose On(Animator anim)
    {
        foreach (EmotePose p in anim.GetComponents<EmotePose>()) if (!p.ending) return p;
        return null;
    }

    // Null when this body does not have the clip's bones.
    internal static EmotePose Play(Animator anim, EmoteClip clip, float seconds)
    {
        Dictionary<string, Transform> byName = new Dictionary<string, Transform>();
        foreach (Transform t in anim.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName[t.name] = t;
        Transform[] found = new Transform[clip.Bones.Length];
        for (int i = 0; i < found.Length; i++) if (!byName.TryGetValue(clip.Bones[i], out found[i])) return null;
        foreach (EmotePose old in anim.GetComponents<EmotePose>()) DestroyImmediate(old);
        EmotePose p = anim.gameObject.AddComponent<EmotePose>();
        p.clip = clip;
        p.bones = found;
        p.under = new Quaternion[found.Length];
        p.wrote = new Quaternion[found.Length];
        p.Seconds = seconds;
        return p;
    }

    internal void End()
    {
        ending = true;
        if (!isActiveAndEnabled) Destroy(this);
    }

    private void LateUpdate()
    {
        try
        {
            float dt = Time.unscaledDeltaTime;
            Seconds += dt;
            weight = Mathf.Clamp01(weight + (ending ? -dt / FadeOut : dt / FadeIn));
            if (ending && weight <= 0f)
            {
                PutBack();
                Destroy(this);
                return;
            }
            Pose(Smoking.Smooth(weight));
        }
        catch (Exception e)
        {
            CoopLog.Once("EmotePose", e);
            Destroy(this);
        }
    }

    private void Pose(float w)
    {
        int a, b;
        float f;
        clip.At(Seconds, out a, out b, out f);
        for (int i = 0; i < bones.Length; i++)
        {
            if (bones[i] == null) continue;
            // A bone that still has what was written last frame was not posed by the Animator since (it is paused): its
            // own pose is the one from before, or the fade would add up on itself.
            Quaternion now = bones[i].localRotation;
            if (!any || now != wrote[i]) under[i] = now;
            bones[i].localRotation = Quaternion.Slerp(under[i], Quaternion.Slerp(Rotation(a, i), Rotation(b, i), f), w);
            wrote[i] = bones[i].localRotation;
        }
        Transform hips = bones[0];
        if (hips != null)
        {
            if (!any || hips.localPosition != hipsWrote) hipsUnder = hips.localPosition;
            hips.localPosition = Vector3.Lerp(hipsUnder, Vector3.Lerp(Hips(a), Hips(b), f), w);
            hipsWrote = hips.localPosition;
        }
        any = true;
    }

    private void PutBack()
    {
        if (!any) return;
        for (int i = 0; i < bones.Length; i++) if (bones[i] != null && bones[i].localRotation == wrote[i]) bones[i].localRotation = under[i];
        if (bones[0] != null && bones[0].localPosition == hipsWrote) bones[0].localPosition = hipsUnder;
    }

    private Quaternion Rotation(int frame, int bone)
    {
        int k = (frame * bones.Length + bone) * 4;
        float[] r = clip.Rotations;
        return new Quaternion(r[k], r[k + 1], r[k + 2], r[k + 3]).normalized;
    }

    private Vector3 Hips(int frame)
    {
        return new Vector3(clip.Hips[frame * 3], clip.Hips[frame * 3 + 1], clip.Hips[frame * 3 + 2]);
    }
}
