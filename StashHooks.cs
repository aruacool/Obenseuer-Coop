using System;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// Sees every change to the local furniture stash, so a guest's changes reach the host's shared stash. Changes made
// inside the game's own Place, Take and Move are left out unless this guest holds the area: shared areas held by
// someone else skip those methods and change the stash later, when the holder answers, and anywhere else a guest
// only builds in a copy nobody else sees. The guest who holds an area builds there with the game's own methods,
// and those changes are real.
internal static class StashHooks
{
    private static bool installed;
    private static int native;

    private static bool InCopy
    {
        get { return native > 0 && !FreeRoam.IAmAuthority; }
    }

    // Above zero while the mod itself changes the stash for something that is not a real change (a move's phantom).
    public static int Mute;

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".stash");
        try
        {
            Type system = typeof(BuildingSystem);
            MethodBase add = AccessTools.Method(system, "AddFurniture", new[] { typeof(Furniture), typeof(GameObject), typeof(GameObject).MakeByRefType(), typeof(int), typeof(BuildingSystem.FurnitureInfo.Meta) });
            MethodBase remove = AccessTools.Method(system, "RemoveFurniture", new[] { typeof(BuildingSystem.FurnitureInfo), typeof(int), typeof(bool) });
            if (add == null || remove == null) throw new MissingMethodException("BuildingSystem", add == null ? "AddFurniture" : "RemoveFurniture");
            harmony.Patch(add, postfix: new HarmonyMethod(typeof(StashHooks), "AddPostfix"));
            harmony.Patch(remove, postfix: new HarmonyMethod(typeof(StashHooks), "RemovePostfix"));
            Native(harmony, AccessTools.Method(system, "Place", Type.EmptyTypes));
            Native(harmony, AccessTools.Method(system, "Take", new[] { typeof(GameObject).MakeByRefType() }));
            Native(harmony, AccessTools.Method(system, "Move", Type.EmptyTypes));
            NetBlob.Received += StashHost.OnBlob;
            NetBlob.Received += StashLend.OnBlob;
            installed = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("StashHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    public static void AddPostfix(bool __result, Furniture furniture, ref GameObject savedGameObject, int amount, BuildingSystem.FurnitureInfo.Meta meta)
    {
        try
        {
            if (!__result || InCopy || Mute > 0 || savedGameObject != null) return;
            StashGuest.Added(furniture, amount, meta);
        }
        catch (Exception e)
        {
            CoopLog.Once("StashHooks.Add", e);
        }
    }

    public static void RemovePostfix(bool __result, BuildingSystem.FurnitureInfo furniture, int amount)
    {
        try
        {
            if (!__result || InCopy || Mute > 0 || StashGuest.IsPlaceholder(furniture)) return;
            StashGuest.Removed(furniture, amount);
        }
        catch (Exception e)
        {
            CoopLog.Once("StashHooks.Remove", e);
        }
    }

    public static void NativePrefix()
    {
        native++;
    }

    public static Exception NativeFinalizer(Exception __exception)
    {
        if (native > 0) native--;
        return __exception;
    }

    private static void Native(Harmony harmony, MethodBase original)
    {
        if (original == null) throw new MissingMethodException("BuildingSystem", "Place/Take/Move");
        harmony.Patch(original, prefix: new HarmonyMethod(typeof(StashHooks), "NativePrefix"), finalizer: new HarmonyMethod(typeof(StashHooks), "NativeFinalizer"));
    }
}
