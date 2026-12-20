using System;
using UnityEngine;

// Where on the bed this player lies. The game leaves a sleeping player standing beside the bed; in co-op the others
// see them in it, and so do they themselves while they wait for everyone to lie down.
internal static class BedSpot
{
    private const float Reach = 5f;
    private static Sleep bed;
    private static bool found;
    private static Vector3 at;
    private static float yaw;
    private static bool shown;

    // The bed's menu was opened.
    internal static void Used(Sleep which)
    {
        bed = which;
        found = false;
        try
        {
            found = which != null && Find(which, out at, out yaw);
            if (!found && which != null) CoopLog.Once("BedSpot." + which.name, "coop: no mattress found on " + which.name + ", whoever sleeps there is shown standing");
        }
        catch (Exception e)
        {
            CoopLog.Once("BedSpot.Used", e);
        }
    }

    // The middle of the mattress, on top of it, and the way to the pillow.
    internal static bool Local(out Vector3 pos, out float towards)
    {
        pos = at;
        towards = yaw;
        if (!found || bed == null || GameRefs.LocalPlayer == null) return false;
        WaitingController w = WaitingController.instance;
        bool asleep = w != null && w.IsSleeping && (!Solo.PassedOut || Solo.SleepingAlone);
        return (BedHold.Holding || asleep) && (GameRefs.LocalPlayer.position - at).sqrMagnitude < Reach * Reach;
    }

    // This player's own figure in the bed, for their own eyes.
    internal static void ShowSelf(bool lying)
    {
        if (!lying)
        {
            if (shown) Puppet.Remove(EmoteView.Self);
            shown = false;
            return;
        }
        bool dress = !shown || !Puppet.HasLook(EmoteView.Self);
        shown = true;
        Puppet.Target(EmoteView.Self, "", at, yaw);
        string look = dress ? AppearanceSync.Local() : null;
        if (look != null) Puppet.SetLook(EmoteView.Self, look);
        Puppet.SetVisible(EmoteView.Self, true);
    }

    private static bool Find(Sleep which, out Vector3 pos, out float towards)
    {
        pos = Vector3.zero;
        towards = 0f;
        MeshFilter best = null, pillow = null;
        int rank = 0, head = 1;
        float top = -1f;
        foreach (MeshFilter f in which.GetComponentsInChildren<MeshFilter>(true))
        {
            if (f.sharedMesh == null) continue;
            if (BedPlace.IsPillow(f.sharedMesh.name, f.name))
            {
                if (pillow == null) pillow = f;
                continue;
            }
            float t;
            int h, r = BedPlace.Rank(f.sharedMesh.name, f.name, out t, out h);
            if (r <= rank) continue;
            rank = r;
            best = f;
            top = t;
            head = h;
        }
        if (best == null) return false;
        Bounds b = best.sharedMesh.bounds;
        Vector3[] axis = new Vector3[3];
        int up = 0;
        for (int i = 0; i < 3; i++)
        {
            Vector3 e = Vector3.zero;
            e[i] = b.size[i];
            axis[i] = best.transform.TransformVector(e);
            if (Mathf.Abs(axis[i].normalized.y) > Mathf.Abs(axis[up].normalized.y)) up = i;
        }
        int one = (up + 1) % 3, two = (up + 2) % 3;
        Vector3 along = axis[axis[one].sqrMagnitude >= axis[two].sqrMagnitude ? one : two] * head;
        along.y = 0f;
        if (along.sqrMagnitude < 0.25f) return false;
        pos = best.transform.TransformPoint(b.center);
        float high = Mathf.Abs(axis[up].y);
        float y = top < 0f ? pos.y + high / 2f : pos.y - high / 2f + top;
        if (pillow != null)
        {
            Bounds p = pillow.sharedMesh.bounds;
            Vector3 c = pillow.transform.TransformPoint(p.center);
            if (Vector3.Dot(c - pos, along) < 0f) along = -along;
            // A bed that is all one frame: its mattress is where the pillow lies.
            if (rank == 2)
            {
                float half = 0f;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 e = Vector3.zero;
                    e[i] = p.extents[i];
                    half += Mathf.Abs(pillow.transform.TransformVector(e).y);
                }
                y = c.y - half;
            }
        }
        pos.y = y;
        towards = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
        if (towards < 0f) towards += 360f;
        return true;
    }
}
