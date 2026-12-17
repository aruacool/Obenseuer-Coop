using System;
using HarmonyLib;
using UnityEngine;
using WieldableItem;

// Other players see you swing a tool or weapon: your figure raises it while you hold the button and strikes when you
// let go. "SWG|1" is the raise and "SWG|0" the strike, on the held-items channel.
internal static class SwingSync
{
    private const string Raise = "SWG|1", Strike = "SWG|0";
    private static bool installed;
    private static bool raised;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".swing");
        try
        {
            HarmonyMethod before = new HarmonyMethod(typeof(SwingSync), "StartPrefix"), after = new HarmonyMethod(typeof(SwingSync), "StartPostfix");
            harmony.Patch(AccessTools.Method(typeof(MeleeWeapon), "onPrimaryUse"), before, after);
            harmony.Patch(AccessTools.Method(typeof(MeleeWeapon), "Use"), before, after);
            harmony.Patch(AccessTools.Method(typeof(MeleeWeapon), "PrimaryStopHold"), null, new HarmonyMethod(typeof(SwingSync), "StrikePostfix"));
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("SwingSync.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    public static void StartPrefix(bool ___holdStarted, out bool __state)
    {
        __state = ___holdStarted;
    }

    // Both run every frame the button is held: only the one that begins the swing counts.
    public static void StartPostfix(MeleeWeapon __instance, bool ___holdStarted, bool __state)
    {
        if (!___holdStarted || __state || !InRightHand(__instance)) return;
        raised = true;
        Send(Raise);
    }

    public static void StrikePostfix()
    {
        if (!raised) return;
        raised = false;
        Send(Strike);
    }

    private static bool InRightHand(MeleeWeapon weapon)
    {
        PlayerHandItems items = PlayerHandItems.instance;
        return items != null && (object)items.righthandItem == (object)weapon;
    }

    private static void Send(string text)
    {
        try
        {
            if (Session.IsInLobby) Session.SendAll(HeldSync.Channel, text, true);
            if (Plugin.MirrorOn) Show(HeldSync.MirrorId, text == Raise);
        }
        catch (Exception e)
        {
            CoopLog.Once("SwingSync.Send", e);
        }
    }

    internal static bool Handle(ulong from, string text)
    {
        if (text != Raise && text != Strike) return false;
        Show(from, text == Raise);
        return true;
    }

    private static void Show(ulong id, bool raise)
    {
        Animator anim = Puppet.AnimOf(id);
        EmoteClip clip = FigureClips.Get(FigureClips.Swing);
        if (anim == null || clip == null) return;
        if (raise) FigurePose.PlayHeld(anim, FigurePose.Layer.Swing, clip, FigureClips.SwingRaised / clip.Fps);
        else FigurePose.Release(anim, FigurePose.Layer.Swing);
    }
}
