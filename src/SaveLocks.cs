using System;
using System.Reflection;
using HarmonyLib;

// A save also holds how the saving player's view was locked at that moment: by a talk, a seat, a computer, an open menu.
// In co-op others load that save, and nothing on their side would ever unlock it again. So no lock goes into a save
// made in a lobby. The player's own stay as they are: everything is put back as soon as the save is written.
internal static class SaveLocks
{
    internal static readonly string[] Names = { "controlsDisabled", "followPlayerDisabled", "rotationDisabled", "clampChairEnabled", "firstpersonMoveDisabled", "firstpersonSoftLock" };
    private static readonly FieldInfo[] fields = Array.ConvertAll(Names, n => AccessTools.Field(typeof(ThirdPersonCameraController), n));
    private static readonly bool[] kept = new bool[Names.Length];
    private static ThirdPersonCameraController view;
    private static ThirdPersonCameraCollision zoom;
    private static PlayerStats stats;
    private static bool zoomKept;

    internal static void SaveBegin()
    {
        view = null;
        zoom = null;
        stats = null;
        if (!Session.IsInLobby) return;
        try
        {
            ThirdPersonCameraController v = ThirdPersonCameraController.instance;
            if (v != null)
            {
                for (int i = 0; i < fields.Length; i++) kept[i] = fields[i] != null && (bool)fields[i].GetValue(v);
                view = v;
                Free(v);
            }
            ThirdPersonCameraCollision z = ThirdPersonCameraCollision.instance;
            if (z != null)
            {
                zoomKept = z.controlsDisabled;
                zoom = z;
                z.controlsDisabled = false;
            }
            // Hunger and the rest stand still during a talk, and the game saves that they do.
            if (PlayerStats.instance != null && !PlayerStats.instance.Active && DialogueController.instance != null && DialogueController.instance.DialogueActive)
            {
                stats = PlayerStats.instance;
                stats.Active = true;
            }
        }
        catch (Exception e)
        {
            CoopLog.Once("SaveLocks.SaveBegin", e);
        }
    }

    internal static void SaveEnd()
    {
        if (view != null) for (int i = 0; i < fields.Length; i++) if (kept[i]) fields[i].SetValue(view, true);
        if (zoom != null) zoom.controlsDisabled = zoomKept;
        if (stats != null) stats.Active = false;
        view = null;
        zoom = null;
        stats = null;
    }

    // True when there was a lock to drop.
    internal static bool Free(ThirdPersonCameraController v)
    {
        bool any = false;
        foreach (FieldInfo f in fields)
        {
            if (f == null || !(bool)f.GetValue(v)) continue;
            f.SetValue(v, false);
            any = true;
        }
        return any;
    }
}
