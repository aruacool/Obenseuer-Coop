using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Obenseuer is played in first person and hides the player's own body when the view changes to first person
// (ThirdPersonCameraCollision.HidePlayerModel). A look written to the body afterwards, like the co-op look pin
// on every scene load, rebuilds the body's parts visible, so players saw their own model in front of the camera.
// The game's own hide step runs again after such a write, and a light check catches any other path.
internal static class OwnBody
{
    private static readonly FieldInfo PlayerField = AccessTools.Field(typeof(ThirdPersonCameraCollision), "player");
    private const float CheckInterval = 1f;
    private static float nextCheck;
    private static bool logged;

    public static void HideAgain(string why)
    {
        try
        {
            ThirdPersonCameraCollision cam = ThirdPersonCameraCollision.instance;
            GameObject player = cam == null || PlayerField == null ? null : PlayerField.GetValue(cam) as GameObject;
            if (player == null) return;
            int visible = Visible(player);
            if (!OwnBodyPolicy.ShouldHide(cam.firstperson, ControlsTaken(), visible)) return;
            cam.HidePlayerModel();
            if (logged) return;
            logged = true;
            CoopLog.Log.Info("coop: " + visible + " parts of this player's own body were visible in first person (" + why + "), hidden again");
        }
        catch (Exception e)
        {
            CoopLog.Once("OwnBody.Hide", e);
        }
    }

    public static void Tick()
    {
        float now = Time.unscaledTime;
        if (now < nextCheck || !Session.IsInLobby || !Session.LocalInWorld) return;
        nextCheck = now + CheckInterval;
        HideAgain("a later change to the body");
    }

    private static int Visible(GameObject player)
    {
        // The same two renderer kinds the game's hide step turns off, so effects it leaves alone are not counted.
        int count = 0;
        foreach (MeshRenderer renderer in player.GetComponentsInChildren<MeshRenderer>(false))
        {
            if (renderer.enabled) count++;
        }
        foreach (SkinnedMeshRenderer renderer in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
        {
            if (renderer.enabled) count++;
        }
        return count;
    }

    private static bool ControlsTaken()
    {
        OpenSewerCharacterController controller = OpenSewerCharacterController.instance;
        return controller != null && controller.ControlsDisabled();
    }
}
