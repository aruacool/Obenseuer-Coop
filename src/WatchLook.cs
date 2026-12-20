using System;
using HarmonyLib;
using UnityEngine;

// While this player watches someone else's talk, their view turns to the NPC with the game's own talk camera (the
// soft lock InteractableTalk uses). When the talk is over the view turns back to where it was, unless the player
// moves the mouse first or something else takes the camera.
internal static class WatchLook
{
    private const float TurnSpeed = 100f; // the game's own soft-lock speed, degrees a second
    private static readonly AccessTools.FieldRef<ThirdPersonCameraController, bool> SoftLock = Ref<bool>("firstpersonSoftLock");
    private static readonly AccessTools.FieldRef<ThirdPersonCameraController, Transform> LookTarget = Ref<Transform>("lookAtTarget");
    private static ThirdPersonCameraController camera;
    private static Quaternion before;
    private static Transform target;
    private static Transform back;
    private static float backUntil;

    private static AccessTools.FieldRef<ThirdPersonCameraController, T> Ref<T>(string name)
    {
        try { return AccessTools.FieldRefAccess<ThirdPersonCameraController, T>(name); }
        catch (Exception) { return null; }
    }

    public static void At(InteractableTalk npc)
    {
        try
        {
            Quaternion from;
            ThirdPersonCameraController cam = ThirdPersonCameraController.instance;
            bool turningBack = back != null && camera == cam;
            from = turningBack ? before : cam == null ? Quaternion.identity : cam.transform.rotation;
            Drop();
            if (npc == null || cam == null || SoftLock == null || LookTarget == null) return;
            camera = cam;
            before = from;
            target = npc.lookAtTarget != null ? npc.lookAtTarget : npc.transform;
            cam.DisableFirstPersonMovement(true, target, false);
        }
        catch (Exception e)
        {
            CoopLog.Once("WatchLook.At", e);
        }
    }

    // After the game has handed the controls back (that also ends its soft lock).
    public static void Restore()
    {
        try
        {
            target = null;
            if (camera == null || camera != ThirdPersonCameraController.instance || SoftLock == null || LookTarget == null)
            {
                Drop();
                return;
            }
            float angle = Quaternion.Angle(camera.transform.rotation, before);
            if (angle < 2f)
            {
                Drop();
                return;
            }
            back = new GameObject("CoopWatchLook").transform;
            PlaceBack();
            backUntil = Time.unscaledTime + angle / TurnSpeed + 0.3f;
            camera.DisableFirstPersonMovement(true, back, false);
        }
        catch (Exception e)
        {
            CoopLog.Once("WatchLook.Restore", e);
            Drop();
        }
    }

    public static void Tick()
    {
        try
        {
            if (camera == null && back == null) return;
            if (back == null)
            {
                // The NPC went away while its talk is still shown: the game's camera must not follow a missing target.
                if (camera != null && target == null && SoftLock != null) SoftLock(camera) = false;
                return;
            }
            bool ours = camera != null && SoftLock(camera) && LookTarget(camera) == back;
            bool moved = Mathf.Abs(Input.GetAxis("Mouse X")) + Mathf.Abs(Input.GetAxis("Mouse Y")) > 0.2f;
            if (!ours || moved || Time.unscaledTime > backUntil || Quaternion.Angle(camera.transform.rotation, before) < 1f)
            {
                Drop();
                return;
            }
            PlaceBack();
        }
        catch (Exception e)
        {
            CoopLog.Once("WatchLook.Tick", e);
            Drop();
        }
    }

    private static void PlaceBack()
    {
        back.position = camera.transform.position + before * Vector3.forward * 20f;
    }

    private static void Drop()
    {
        if (back != null)
        {
            if (camera != null && SoftLock != null && LookTarget != null && LookTarget(camera) == back) SoftLock(camera) = false;
            UnityEngine.Object.Destroy(back.gameObject);
        }
        back = null;
        target = null;
        camera = null;
    }
}
