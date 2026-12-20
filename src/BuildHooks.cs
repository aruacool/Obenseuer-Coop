using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

internal static class BuildHooks
{
    private const string NotShared = "That piece is not shared in co-op.";
    private static bool installed;

    public static bool Ready { get; private set; }

    public static bool Install()
    {
        if (installed) return true;
        Harmony harmony = new Harmony(Plugin.PluginGuid + ".build");
        try
        {
            Patch(harmony, "Place", Type.EmptyTypes, "PlacePrefix");
            Patch(harmony, "Take", new[] { typeof(GameObject).MakeByRefType() }, "TakePrefix");
            Patch(harmony, "Move", Type.EmptyTypes, "MovePrefix");
            BuildGate.Install();
            installed = true;
            Ready = true;
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("BuildHooks.Install", e);
            harmony.UnpatchSelf();
            return false;
        }
    }

    public static bool PlacePrefix(BuildingSystem __instance, Vector3 ___currentpos)
    {
        bool replicated = false;
        try
        {
            if (GuestGate.Block(GuestGate.KindBuild)) return false;
            replicated = IsReplicatedArea();
            if (!replicated) return !HeldStoredPlace(__instance, ___currentpos);
            return GuestPlace(__instance, ___currentpos);
        }
        catch (Exception e)
        {
            CoopLog.Once("BuildHooks.Place", e);
            return !replicated;
        }
    }

    public static bool TakePrefix(out GameObject savedGameObject, ref List<FurniturePlaceable> __result, RaycastHit ___hit)
    {
        savedGameObject = null;
        bool replicated = false;
        try
        {
            if (GuestGate.Block(GuestGate.KindBuild)) return false;
            replicated = IsReplicatedArea();
            if (!replicated) return !HeldStore(PlaceableOf(___hit), ref __result);
            FurniturePlaceable placeable = PlaceableOf(___hit);
            string id = placeable == null ? null : BuildGuest.IdOf(placeable.gameObject);
            if (id != null)
            {
                __result = new List<FurniturePlaceable>();
                BuildGuest.RequestTake(id);
                return false;
            }
            if (placeable != null)
            {
                __result = new List<FurniturePlaceable>();
                BuildGuest.Notice(NotShared);
                return false;
            }
            return true;
        }
        catch (Exception e)
        {
            CoopLog.Once("BuildHooks.Take", e);
            return !replicated;
        }
    }

    public static bool MovePrefix(RaycastHit ___hit)
    {
        bool replicated = false;
        try
        {
            if (GuestGate.Block(GuestGate.KindBuild)) return false;
            replicated = IsReplicatedArea();
            if (!replicated) return true;
            FurniturePlaceable placeable = PlaceableOf(___hit);
            string id = placeable == null ? null : BuildGuest.IdOf(placeable.gameObject);
            if (id == null)
            {
                if (placeable == null) return true;
                BuildGuest.Notice(NotShared);
                return false;
            }
            if (!BuildGuest.BeginMove(id)) BuildGuest.Notice("That piece cannot be moved here.");
            return false;
        }
        catch (Exception e)
        {
            CoopLog.Once("BuildHooks.Move", e);
            return !replicated;
        }
    }

    private static void Patch(Harmony harmony, string name, Type[] args, string prefix)
    {
        MethodBase original = AccessTools.Method(typeof(BuildingSystem), name, args);
        if (original == null) throw new MissingMethodException(typeof(BuildingSystem).Name, name);
        harmony.Patch(original, prefix: new HarmonyMethod(typeof(BuildHooks), prefix));
    }

    private static bool IsReplicatedArea()
    {
        FurnitureManager manager = BuildingSystem.activeManager;
        return BuildGuest.Active && manager != null && BuildGuest.IsReplicated(manager.GUID);
    }

    private static FurniturePlaceable PlaceableOf(RaycastHit hit)
    {
        if (hit.collider == null) return null;
        return hit.collider.GetComponentInParent<FurniturePlaceable>();
    }

    private static bool GuestPlace(BuildingSystem system, Vector3 pos)
    {
        if (system.currentPreview == null) return false;
        if (!system.currentPreview.gameObject.activeInHierarchy) return false;
        ObjectPreview preview = system.currentPreview.GetComponentInChildren<ObjectPreview>(true);
        if (preview == null || !preview.isPlaceable) return true;
        BuildingSystem.FurnitureInfo info = system.currentFurniture;
        if (info == null || info.furniture == null)
        {
            BuildGuest.Warn();
            return false;
        }
        if (BuildGuest.TryCompleteMove(info, pos, ChildRotation(system.currentPreview), RootRotation(BuildingSystem.activeManager, system.currentPreview))) return false;
        if (!BuildGuest.Available(info))
        {
            BuildGuest.Warn();
            return false;
        }
        if (BuildGuest.IsModFurniture(info.furniture))
        {
            BuildGuest.Notice("Furniture from another mod is not in co-op yet.");
            return false;
        }
        if (IsItemStack(info))
        {
            BuildGuest.Warn();
            return false;
        }
        if (info.gameObject != null)
        {
            StashGuest.RequestPlace(info, PieceFor(system, pos, info));
            return false;
        }
        BuildGuest.RequestPlace(PieceFor(system, pos, info), info);
        return false;
    }

    // A guest who holds an area takes with the game's own Take, which would keep a piece with contents in this
    // guest's copy of the stash only. It goes to the host's shared stash instead.
    private static bool HeldStore(FurniturePlaceable placeable, ref List<FurniturePlaceable> result)
    {
        if (!Session.IsGuest || !GuestSession.InHostWorld || !FreeRoam.IAmAuthority || !StashStore.HoldsContents(placeable)) return false;
        result = new List<FurniturePlaceable>();
        string reason = StashRemote.Begin(placeable, 0, 0);
        if (reason == null) BuildGuest.Notice("Sending it to the shared stash...");
        else
        {
            BuildGuest.Notice("Not stored: " + reason);
            BuildGuest.Warn();
        }
        return true;
    }

    // A guest who holds an area places with the game's own Place, but a piece with contents in the shared stash is
    // the host's real object (or only a placeholder here), so it asks the host, which lends it back to place.
    // The host's own game cannot place a piece that is out on loan. True when the game's Place must not run.
    private static bool HeldStoredPlace(BuildingSystem system, Vector3 pos)
    {
        BuildingSystem.FurnitureInfo info = system.currentFurniture;
        if (info == null || info.gameObject == null) return false;
        if (Session.IsHost)
        {
            if (!StashLend.IsLent(StashGame.KeyOf(info))) return false;
            BuildGuest.Notice("Someone is placing that piece right now.");
            BuildGuest.Warn();
            return true;
        }
        if (!Session.IsGuest || !GuestSession.InHostWorld) return false;
        if (system.currentPreview == null || !system.currentPreview.gameObject.activeInHierarchy) return false;
        ObjectPreview preview = system.currentPreview.GetComponentInChildren<ObjectPreview>(true);
        if (preview == null || !preview.isPlaceable) return false;
        StashGuest.RequestPlace(info, PieceFor(system, pos, info));
        return true;
    }

    private static bool IsItemStack(BuildingSystem.FurnitureInfo info)
    {
        return info.itemStack != null && info.itemStack.itemId != -1 && info.itemStack.itemAmount != 0;
    }

    private static Quaternion ChildRotation(Transform preview)
    {
        if (preview == null || preview.childCount == 0) return Quaternion.identity;
        return Quaternion.Euler(preview.GetChild(0).localEulerAngles);
    }

    private static Quaternion RootRotation(FurnitureManager manager, Transform preview)
    {
        if (manager == null || preview == null) return Quaternion.identity;
        return Quaternion.Inverse(manager.transform.rotation) * Quaternion.Euler(preview.localEulerAngles);
    }

    private static Piece PieceFor(BuildingSystem system, Vector3 pos, BuildingSystem.FurnitureInfo info)
    {
        FurnitureManager manager = BuildingSystem.activeManager;
        Transform preview = system.currentPreview;
        return new Piece
        {
            Scene = GameRefs.AreaId,
            Manager = manager.GUID,
            FurnitureId = info.furniture.Id,
            Position = pos,
            Rotation = RootRotation(manager, preview),
            ChildRotation = ChildRotation(preview),
            Skin = info.meta == null ? 0 : info.meta.currentSkin,
            Alt = info.meta == null ? 0 : info.meta.currentAlternativePrefab
        };
    }
}
