using System;
using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

internal static class SaunaHooks
{
    private static bool installed;
    private static bool loggedIgnition;
    private static int quietCalls;
    private static string lastQuietCaller;
    private static float lastUseAt = -1000f;
    // What the player pressed last (InteractObjects.interactable), so only a press on the sauna's own stove or bucket
    // counts: a door or a talk pressed just before a scene relay used to send "Asking the host to turn the sauna off".
    private static Transform lastPressed;
    private static FieldInfo pressedField;
    // A switch can reach the sauna through a relay output with a delay or a RelayTimer, which runs after the press
    // with no Interact on the stack. A sauna call this soon after the player's own use still counts as the press.
    private const float PressWindow = 3f;

    public static bool Ready { get; private set; }

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".sauna");
        try
        {
            Patch(harmony, "TurnOn", Type.EmptyTypes, "TurnOnPrefix", "TurnOnPostfix");
            Patch(harmony, "TurnOff", Type.EmptyTypes, "TurnOffPrefix", "TurnOffPostfix");
            Patch(harmony, "ThrowWater", Type.EmptyTypes, "WaterPrefix", "WaterPostfix");
            MethodInfo use = AccessTools.Method(typeof(InteractObjects), "UseInteractable");
            pressedField = AccessTools.Field(typeof(InteractObjects), "interactable");
            if (pressedField == null) CoopLog.Log.Info("coop: InteractObjects.interactable was not found, any press counts for the sauna");
            if (use != null) harmony.Patch(use, prefix: new HarmonyMethod(typeof(SaunaHooks), "UsePrefix"));
            else CoopLog.Log.Info("coop: InteractObjects.UseInteractable was not found, sauna presses are told by the stack alone");
            installed = true;
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
        Ready = true;
        return true;
    }

    public static string SelfCheck()
    {
        try
        {
            if (AccessTools.Method(typeof(Sauna), "TurnOn", Type.EmptyTypes) == null) return "Sauna.TurnOn was not found";
            if (AccessTools.Method(typeof(Sauna), "TurnOff", Type.EmptyTypes) == null) return "Sauna.TurnOff was not found";
            if (AccessTools.Method(typeof(Sauna), "ThrowWater", Type.EmptyTypes) == null) return "Sauna.ThrowWater was not found";
            if (typeof(Sauna).GetField("l\u00F6yly", BindingFlags.Instance | BindingFlags.Public) == null) return "the Sauna steam field was not found";
            if (typeof(Sauna).GetField("GUID", BindingFlags.Instance | BindingFlags.Public) == null) return "the Sauna GUID field was not found";
        }
        catch (Exception e)
        {
            return "exception: " + e.Message;
        }
        return "sauna hooks ok";
    }

    public static void UsePrefix(InteractObjects __instance)
    {
        lastUseAt = Time.realtimeSinceStartup;
        lastPressed = null;
        try
        {
            Component pressed = pressedField == null || __instance == null ? null : pressedField.GetValue(__instance) as Component;
            if (pressed != null) lastPressed = pressed.transform;
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.UsePrefix", e);
        }
    }

    // A sauna's stove, bucket and trigger sit under one parent (Roinaa/Sauna/nonstatic, A15/sauna_floor7).
    internal static bool InSaunaGroup(Transform pressed)
    {
        Transform group = pressed == null ? null : pressed.parent;
        return group != null && group.GetComponentInChildren<Sauna>(true) != null;
    }

    private static bool OwnPress(Sauna sauna, out string pressedName)
    {
        pressedName = lastPressed == null ? "nothing" : lastPressed.name;
        if (Time.realtimeSinceStartup - lastUseAt > PressWindow) return false;
        if (pressedField == null) return true;
        if (sauna == null || lastPressed == null) return false;
        Transform group = sauna.transform.parent != null ? sauna.transform.parent : sauna.transform;
        return lastPressed == sauna.transform || lastPressed.IsChildOf(group);
    }

    public static bool TurnOnPrefix(Sauna __instance)
    {
        try
        {
            if (Shared.Applying) return true;
            LogIgnition(__instance, "TurnOn", true);
            if (Automatic(__instance, "TurnOn")) return false;
            return SaunaGuest.Request(__instance, SaunaWire.OpOn);
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.TurnOnPrefix", e);
            return false;
        }
    }

    public static void TurnOnPostfix(Sauna __instance)
    {
        try
        {
            SaunaHost.OnLocalChange(__instance);
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.TurnOnPostfix", e);
        }
    }

    public static bool TurnOffPrefix(Sauna __instance)
    {
        try
        {
            if (Shared.Applying) return true;
            LogIgnition(__instance, "TurnOff", false);
            if (Automatic(__instance, "TurnOff")) return false;
            return SaunaGuest.Request(__instance, SaunaWire.OpOff);
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.TurnOffPrefix", e);
            return false;
        }
    }

    public static void TurnOffPostfix(Sauna __instance)
    {
        try
        {
            SaunaHost.OnLocalChange(__instance);
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.TurnOffPostfix", e);
        }
    }

    public static bool WaterPrefix(Sauna __instance)
    {
        try
        {
            if (Shared.Applying) return true;
            if (Automatic(__instance, "ThrowWater")) return false;
            return SaunaGuest.RequestWater(__instance);
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.WaterPrefix", e);
            return false;
        }
    }

    public static void WaterPostfix(Sauna __instance)
    {
        try
        {
            if (!Session.IsHost || Shared.Applying) return;
            SaunaHost.OnLocalChange(__instance);
        }
        catch (Exception e)
        {
            CoopLog.Once("SaunaHooks.WaterPostfix", e);
        }
    }

    // On a guest in the host's world, only a player's own press is sent to the host. The scene also calls the sauna
    // by itself (timers, triggers, loads); on a guest those used to become "Asking the host to turn the sauna off"
    // again and again. The host runs those itself and sends the result, so here they are dropped quietly.
    // Only the player's own press on this sauna (its stove or bucket, or a relay timer from that press) goes to the host.
    // Everything else is dropped: scene relays, and presses this game runs for another player as the area's authority
    // (a guest's sauna presses stay on its own game, see InteractableSyncGuard.LocalOnly, so it pays its own firewood).
    private static bool Automatic(Sauna sauna, string method)
    {
        if (!GuestSession.InHostWorld) return false;
        string pressed;
        if (OwnPress(sauna, out pressed)) return false;
        string caller;
        FromInteraction(out caller);
        quietCalls++;
        if (quietCalls == 1 || caller != lastQuietCaller || quietCalls % 50 == 0)
        {
            lastQuietCaller = caller;
            CoopLog.Log.Info("coop: sauna " + method + " was not this player's press on it (" + caller + "; last pressed " + pressed + "), the host decides; " + quietCalls + " such call(s) so far");
        }
        return true;
    }

    // A player press always runs through a method named Interact (InteractObjects.UseInteractable -> X.Interact,
    // also the area authority replaying a guest's press); timers, triggers and coroutines do not.
    private static bool FromInteraction(out string caller)
    {
        caller = "unknown";
        StackFrame[] frames = new StackTrace(2, false).GetFrames();
        if (frames == null) return false;
        bool named = false;
        string chain = "";
        int shown = 0;
        for (int i = 0; i < frames.Length; i++)
        {
            MethodBase method = frames[i].GetMethod();
            if (method == null) continue;
            string type = method.DeclaringType == null ? "" : method.DeclaringType.Name;
            if (method.Name == "Interact" || method.Name == "UseInteractable") return true;
            if (type == "SaunaHooks" || method.Name.StartsWith("DMD<", StringComparison.Ordinal)) continue;
            if (shown < 4)
            {
                chain += (named ? " < " : "") + type + "." + method.Name;
                named = true;
                shown++;
            }
        }
        if (named) caller = chain;
        return false;
    }

    private static void LogIgnition(Sauna sauna, string method, bool on)
    {
        if (loggedIgnition || sauna == null) return;
        if (Shared.Applying) return;
        loggedIgnition = true;
        CoopLog.Log.Info("coop: the sauna ignition is wired through Sauna." + method + " on " + PathOf(sauna.transform) + ", On=" + on + ", so the prefab seam is confirmed");
    }

    private static string PathOf(Transform step)
    {
        return step.parent == null ? step.name : PathOf(step.parent) + "/" + step.name;
    }

    private static void Patch(Harmony harmony, string name, Type[] args, string prefix, string postfix)
    {
        MethodBase original = AccessTools.Method(typeof(Sauna), name, args);
        if (original == null) throw new MissingMethodException(typeof(Sauna).Name, name);
        HarmonyMethod before = prefix == null ? null : new HarmonyMethod(typeof(SaunaHooks), prefix);
        HarmonyMethod after = postfix == null ? null : new HarmonyMethod(typeof(SaunaHooks), postfix);
        harmony.Patch(original, prefix: before, postfix: after);
    }
}
