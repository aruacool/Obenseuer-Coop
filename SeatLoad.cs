using System;
using System.Reflection;
using HarmonyLib;

// Every co-op area change loads a save another player made, and the game keeps two things in it that belong to that
// player's body: "the camera stays on the seat" (in Globals, with the camera) and "the player sits here" (in the area,
// with the chair or ladder). A guest who came in while the host sat got a camera stuck in place with a chair's view
// limit while their body walked around. The game puts a seated player back on the seat itself after the load, and that
// sets the camera again, so the camera's part is never needed from a save; the seat's part is dropped when the save is
// someone else's.
internal static class SeatLoad
{
    private static bool installed;
    private static FieldInfo sitting, sittingAny, climbing, climbingAny;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".seatload");
        try
        {
            sitting = Field(typeof(InteractableChair), "playerSitting");
            sittingAny = Field(typeof(InteractableChair), "playerSittingGlobal");
            climbing = Field(typeof(InteractableLadder), "playerClimbing");
            climbingAny = Field(typeof(InteractableLadder), "playerClimbingGlobal");
            Patch(harmony, typeof(ThirdPersonCameraController), "CameraPostfix");
            Patch(harmony, typeof(InteractableChair), "ChairPostfix");
            Patch(harmony, typeof(InteractableLadder), "LadderPostfix");
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("SeatLoad.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    private static FieldInfo Field(Type type, string name)
    {
        FieldInfo f = AccessTools.Field(type, name);
        if (f == null) throw new MissingFieldException(type.Name, name);
        return f;
    }

    private static void Patch(Harmony harmony, Type type, string postfix)
    {
        MethodInfo load = AccessTools.Method(type, "OnLoadingGame", Type.EmptyTypes);
        if (load == null) throw new MissingMethodException(type.Name, "OnLoadingGame");
        harmony.Patch(load, postfix: new HarmonyMethod(typeof(SeatLoad), postfix));
    }

    private static bool SomeoneElses
    {
        get { return GuestSession.InHostWorld || (Session.IsInLobby && Session.IsHost && FreeRoam.FromGuest(GameRefs.AreaId)); }
    }

    public static void CameraPostfix(ThirdPersonCameraController __instance)
    {
        try
        {
            if (!__instance.followPlayerDisabled && !__instance.clampChairEnabled) return;
            if (!GuestSession.InHostWorld && !Session.IsInLobby) return;
            __instance.followPlayerDisabled = false;
            __instance.clampChairEnabled = false;
            CoopLog.Log.Info("coop: the loaded save had a player on a seat, its camera lock was dropped");
        }
        catch (Exception e)
        {
            CoopLog.Once("SeatLoad.Camera", e);
        }
    }

    public static void ChairPostfix(InteractableChair __instance)
    {
        Drop(__instance, sitting, sittingAny);
    }

    public static void LadderPostfix(InteractableLadder __instance)
    {
        Drop(__instance, climbing, climbingAny);
    }

    private static void Drop(UnityEngine.MonoBehaviour seat, FieldInfo here, FieldInfo any)
    {
        try
        {
            if (!(bool)here.GetValue(seat) || !SomeoneElses) return;
            here.SetValue(seat, false);
            any.SetValue(null, false);
            CoopLog.Log.Info("coop: someone else sat on " + seat.name + " when this area was saved, you do not take their seat");
        }
        catch (Exception e)
        {
            CoopLog.Once("SeatLoad.Seat", e);
        }
    }
}
