using System.Collections.Generic;
using UnityEngine;

// The guest's container key -> Storage table for the current area, reused between digests, relocks and repairs.
// Building it walks every Storage in the scene (KeyOf climbs each parent chain), which used to happen once per
// digest packet and once per relock or repair. Rebuilt when the area, the area authority or the synced furniture
// table changes, after MaxAge, and on a miss at most every MissRebuild seconds. Every hit is re-checked with KeyOf.
internal static class ContainerIndex
{
    private const float MaxAge = 30f;
    private const float MissRebuild = 2f;
    private static readonly Dictionary<string, Storage> map = new Dictionary<string, Storage>();
    private static string scene;
    private static ulong authority;
    private static int buildCount = -1;
    private static float builtAt = -1000f;
    private static int rebuilds;

    public static int Rebuilds
    {
        get { return rebuilds; }
    }

    public static void Invalidate()
    {
        map.Clear();
        scene = null;
        builtAt = -1000f;
    }

    // allowMissRebuild: a miss may rebuild the table (at most every MissRebuild seconds). Digest comparisons pass
    // false: a digest names many containers this machine may legitimately not have.
    public static Storage Get(string key, bool allowMissRebuild)
    {
        if (key == null) return null;
        float now = Time.unscaledTime;
        if (!Fresh(now)) Rebuild(now);
        Storage storage;
        if (map.TryGetValue(key, out storage))
        {
            if (storage != null && ContainerWire.KeyOf(storage) == key) return storage;
            map.Remove(key);
        }
        if (!allowMissRebuild || now - builtAt < MissRebuild) return null;
        Rebuild(now);
        return map.TryGetValue(key, out storage) && storage != null ? storage : null;
    }

    private static bool Fresh(float now)
    {
        return scene != null && scene == GameRefs.AreaId && authority == FreeRoam.Authority
            && buildCount == BuildGuest.IdCount && now - builtAt < MaxAge;
    }

    private static void Rebuild(float now)
    {
        map.Clear();
        scene = GameRefs.AreaId;
        authority = FreeRoam.Authority;
        buildCount = BuildGuest.IdCount;
        builtAt = now;
        rebuilds++;
        Object[] found = Object.FindObjectsByType(typeof(Storage), FindObjectsSortMode.None);
        for (int i = 0; i < found.Length; i++)
        {
            Storage storage = found[i] as Storage;
            if (storage == null) continue;
            string key = ContainerWire.KeyOf(storage);
            if (key != null && !map.ContainsKey(key)) map[key] = storage;
        }
        if (CoopDebug.On("cont")) CoopDebug.Event("cont", "index", map.Count + " containers indexed in " + scene);
    }
}
