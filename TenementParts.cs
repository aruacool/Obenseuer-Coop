using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Remembers which prefab, level and building state every part of the tenement (yard, electricity, basement, ...) was
// built from, so that the host's state only rebuilds the parts that really changed (UpgradeKeep).
internal static class TenementParts
{
    private sealed class Part
    {
        public GameObject Standing;
        public GameObject Prefab;
        public int Level;
        public bool Building;
    }

    private static readonly Dictionary<string, Part> parts = new Dictionary<string, Part>();
    private static int kept;
    private static int rebuilt;

    internal static MethodInfo Target()
    {
        return AccessTools.Method(typeof(TenementGeneralPrefabs), "ReplaceUpgradePrefab", new[] { typeof(GameObject), typeof(GameObject), typeof(int), typeof(TenementUpgradeProgress), typeof(TenementController.GeneralUpgradeCategory), typeof(FurnitureManager) });
    }

    public static void Install(Harmony harmony)
    {
        MethodInfo target = Target();
        if (target == null) throw new MissingMethodException("TenementGeneralPrefabs", "ReplaceUpgradePrefab");
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(TenementParts), "ReplacePrefix"), postfix: new HarmonyMethod(typeof(TenementParts), "ReplacePostfix"));
    }

    public static void Begin()
    {
        kept = 0;
        rebuilt = 0;
    }

    public static string Summary()
    {
        return kept + " part(s) kept, " + rebuilt + " rebuilt";
    }

    // Arguments by position: current, prefab, level, progress, category, manager.
    public static bool ReplacePrefix(TenementGeneralPrefabs __instance, object[] __args, ref GameObject __result)
    {
        try
        {
            if (!TenementState.Applying) return true;
            GameObject current = __args[0] as GameObject;
            GameObject prefab = __args[1] as GameObject;
            Part part;
            bool known = parts.TryGetValue(Key(__instance, __args[4]), out part);
            bool keep = UpgradeKeep.Keep(true, known, current != null, known && part.Standing == current, known && part.Prefab == prefab,
                known ? part.Level : 0, (int)__args[2], known && part.Building, __args[3] != null);
            if (keep)
            {
                kept++;
                __result = current;
                return false;
            }
            if (current != null || prefab != null) rebuilt++;
        }
        catch (Exception e)
        {
            CoopLog.Once("TenementParts.Replace", e);
        }
        return true;
    }

    public static void ReplacePostfix(TenementGeneralPrefabs __instance, object[] __args, GameObject __result)
    {
        try
        {
            if (parts.Count > 64) parts.Clear();
            parts[Key(__instance, __args[4])] = new Part { Standing = __result, Prefab = __args[1] as GameObject, Level = (int)__args[2], Building = __args[3] != null };
        }
        catch (Exception e)
        {
            CoopLog.Once("TenementParts.Remember", e);
        }
    }

    private static string Key(TenementGeneralPrefabs owner, object category)
    {
        return owner.GetInstanceID() + "/" + Convert.ToInt32(category);
    }
}
