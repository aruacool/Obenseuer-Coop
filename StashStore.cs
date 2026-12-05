using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ObenseuerCore;
using UnityEngine;

// Putting a piece that holds things (items, liquid, a craft in progress, fuel) into the shared stash with its
// contents. The host's game keeps it the way single player does. The guest who holds an area copies the piece's
// saved state for the host, which rebuilds it hidden in its stash, and only then removes it from the world.
internal static class StashStore
{
    private const string GuidPrefix = "coop-stash-";
    private static readonly FieldInfo TrashField = AccessTools.Field(typeof(FurniturePlaceable), "trash");

    public static bool HoldsContents(FurniturePlaceable placeable)
    {
        BuildingSystem system = StashGame.System;
        return placeable != null && system != null && system.HasSaveableContent(placeable.gameObject);
    }

    // Why the piece cannot go into the stash with its contents, or null when it can.
    public static string Refusal(FurniturePlaceable placeable)
    {
        if (placeable == null || placeable.furniture == null || placeable.furniture.Id == null) return "not found";
        if (SaveData.Busy) return "the game is saving, try again";
        if (StashGame.IsMod(placeable.furniture.Id)) return "furniture from another mod is not in co-op yet";
        if (placeable.cantTake) return "that piece cannot be taken";
        if (HasPieces(placeable)) return "take the things on it first";
        if (placeable.item != null || (placeable.itemRequired != null && placeable.itemRequired.ID > 0) || HasTrash(placeable)) return "clear it first";
        if (InUse(placeable)) return "someone is using it";
        if (!placeable.CanTake(false, false)) return "that piece cannot be taken";
        return null;
    }

    // The host's own game takes the piece the way single player does: the real object goes hidden into the stash.
    public static bool StoreHere(FurniturePlaceable placeable)
    {
        GameObject saved;
        placeable.Take(placeable.gameObject, new List<FurniturePlaceable>(), out saved, true, false);
        StashGame.RefreshMenu();
        return saved != null;
    }

    // The holder's copy of the piece's saved state, or null with a reason.
    public static StorePackage Capture(FurniturePlaceable placeable, out string reason)
    {
        reason = null;
        StorePackage package = new StorePackage();
        package.Id = placeable.furniture.Id;
        package.Skin = placeable.meta == null ? 0 : placeable.meta.currentSkin;
        package.Alt = placeable.meta == null ? 0 : placeable.meta.currentAlternativePrefab;
        SavableScript[] parts = placeable.GetComponentsInChildren<SavableScript>(true);
        for (int i = 0; i < parts.Length; i++)
        {
            SavableScript part = parts[i];
            if (part == null || part is FurniturePlaceable) continue;
            string json = SaveData.Capture(part);
            if (json == null) continue;
            if (package.Parts.Count >= StoreWire.MaxParts)
            {
                reason = "that piece has too many parts";
                return null;
            }
            StorePart entry = new StorePart();
            entry.Type = part.GetType().FullName;
            entry.Guid = SaveController.GetObjectGUID(part);
            entry.Json = json;
            package.Parts.Add(entry);
        }
        if (package.Parts.Count == 0)
        {
            reason = "its contents could not be read";
            return null;
        }
        return package;
    }

    // The holder removes the piece from the world without giving it to anyone, once the host keeps the copy.
    // TookFurniture makes the framework report the removal, so base sync removes it for everyone.
    public static void RemoveFromWorld(FurniturePlaceable placeable)
    {
        GameObject go = placeable.gameObject;
        FurnitureManager manager = placeable.manager;
        if (placeable.parent != null) placeable.parent.RemoveChildFurniture(placeable);
        if (placeable.attachedto != null) placeable.attachedto.RemoveAttachedFurniture(placeable);
        if (manager != null) manager.TookFurniture(go);
        placeable.Destroyed();
        UnityEngine.Object.Destroy(go);
    }

    // The host rebuilds a piece from a holder's copy, hidden in its stash, the way the game rebuilds a stored piece
    // from a save. Returns null when it is in the stash, or why not (and then nothing changed).
    public static string Rebuild(StorePackage package)
    {
        BuildingSystem system = StashGame.System;
        if (system == null) return "the host's game is not ready";
        if (SaveData.Busy) return "the host is saving, try again";
        Furniture furniture = StashGame.Resolve(package.Id);
        if (furniture == null) return "unknown furniture";
        if (package.Skin < 0 || package.Skin > furniture.skins.Length || package.Alt < 0 || package.Alt > furniture.AlternativePrefabs.Length) return "unknown furniture look";
        GameObject prefab = furniture.GetPrefab(package.Alt);
        if (prefab == null || system.inventoryLocation == null) return "the piece could not be made";
        GameObject go = null;
        try
        {
            go = UnityEngine.Object.Instantiate(prefab, system.inventoryLocation.position, Quaternion.identity, system.inventoryLocation);
            FurniturePlaceable placeable = go.GetComponent<FurniturePlaceable>();
            if (placeable == null) return Fail(go, "the piece could not be made");
            placeable.GUID = GuidPrefix + Guid.NewGuid().ToString("N");
            BuildingSystem.FurnitureInfo.Meta meta = StashGame.Meta(package.Skin, package.Alt);
            placeable.meta = meta;
            placeable.UpdateMeta();
            string reason = Load(go, package);
            if (reason != null) return Fail(go, reason);
            if (!system.HasSaveableContent(go)) return Fail(go, "its contents did not load");
            GameObject saved;
            system.AddFurniture(furniture, go, out saved, 1, StashGame.Meta(package.Skin, package.Alt));
            if (saved == null) return Fail(go, "the stash did not keep it");
            saved.SetActive(false);
            StashGame.RefreshMenu();
            return null;
        }
        catch (Exception e)
        {
            CoopLog.Once("StashStore.Rebuild", e);
            return Fail(go, "the piece could not be rebuilt");
        }
    }

    // Each part goes into the part of the same type at the same position among parts of that type.
    private static string Load(GameObject go, StorePackage package)
    {
        SavableScript[] parts = go.GetComponentsInChildren<SavableScript>(true);
        Dictionary<string, int> seen = new Dictionary<string, int>();
        for (int i = 0; i < package.Parts.Count; i++)
        {
            StorePart part = package.Parts[i];
            int nth;
            seen.TryGetValue(part.Type, out nth);
            seen[part.Type] = nth + 1;
            SavableScript target = Nth(parts, part.Type, nth);
            if (target == null) return "the piece does not match (" + part.Type + ")";
            string real = SaveController.GetObjectGUID(target);
            SaveController.SetObjectGUID(target, part.Guid);
            bool ok;
            try
            {
                ok = SaveData.Apply(target, part.Json);
            }
            finally
            {
                SaveController.SetObjectGUID(target, real);
            }
            if (!ok) return "a part did not load (" + part.Type + ")";
        }
        return null;
    }

    private static SavableScript Nth(SavableScript[] parts, string type, int nth)
    {
        int at = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null || parts[i] is FurniturePlaceable || parts[i].GetType().FullName != type) continue;
            if (at == nth) return parts[i];
            at++;
        }
        return null;
    }

    private static string Fail(GameObject go, string reason)
    {
        if (go != null) UnityEngine.Object.Destroy(go);
        return reason;
    }

    private static bool HasPieces(FurniturePlaceable placeable)
    {
        FurnitureManager manager = placeable.manager;
        if (manager == null) return false;
        foreach (BuildingSystem.FurnitureInfo info in manager.AllFurnitures)
        {
            if (info == null || info.gameObject == null) continue;
            FurniturePlaceable other = info.gameObject.GetComponent<FurniturePlaceable>();
            if (other != null && other != placeable && (other.parent == placeable || other.attachedto == placeable)) return true;
        }
        return false;
    }

    private static bool HasTrash(FurniturePlaceable placeable)
    {
        FurnitureTrash trash = TrashField == null ? null : TrashField.GetValue(placeable) as FurnitureTrash;
        return trash != null && trash.items != null && trash.items.Count > 0;
    }

    private static bool InUse(FurniturePlaceable placeable)
    {
        Storage[] storages = placeable.GetComponentsInChildren<Storage>(true);
        for (int i = 0; i < storages.Length; i++)
        {
            string key = ContainerWire.KeyOf(storages[i]);
            ulong holder;
            if (key != null && ContainerHost.HeldBy(key, out holder)) return true;
        }
        return false;
    }
}
