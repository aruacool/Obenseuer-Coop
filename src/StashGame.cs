using System;
using System.Collections.Generic;
using UnityEngine;

// Reading and changing the game's furniture stash (BuildingSystem.availableFurnitures) for the shared stash.
internal static class StashGame
{
    private const string ModPrefix = "obx:";

    public static BuildingSystem System
    {
        get { return BuildingSystem.instance; }
    }

    // A stored entry is furniture kept with its contents: the game keeps the real object, hidden.
    public static bool IsStored(BuildingSystem.FurnitureInfo info)
    {
        return info != null && info.gameObject != null;
    }

    public static bool Shareable(BuildingSystem.FurnitureInfo info)
    {
        if (info == null || info.furniture == null || info.furniture.Id == null) return false;
        if (info.furniture.Id.StartsWith(ModPrefix, StringComparison.Ordinal)) return false;
        return info.itemStack == null || info.itemStack.itemId == -1 || info.itemStack.itemAmount == 0;
    }

    public static bool IsMod(string id)
    {
        return id != null && id.StartsWith(ModPrefix, StringComparison.Ordinal);
    }

    public static int Skin(BuildingSystem.FurnitureInfo info)
    {
        return info.meta == null ? 0 : info.meta.currentSkin;
    }

    public static int Alt(BuildingSystem.FurnitureInfo info)
    {
        return info.meta == null ? 0 : info.meta.currentAlternativePrefab;
    }

    public static BuildingSystem.FurnitureInfo.Meta Meta(int skin, int alt)
    {
        BuildingSystem.FurnitureInfo.Meta meta = new BuildingSystem.FurnitureInfo.Meta();
        meta.currentSkin = skin;
        meta.currentAlternativePrefab = alt;
        return meta;
    }

    // The same object has the same key on the host and in a guest's copy of the host's world.
    public static string KeyOf(BuildingSystem.FurnitureInfo info)
    {
        if (!IsStored(info)) return null;
        FurniturePlaceable placeable = info.gameObject.GetComponent<FurniturePlaceable>();
        if (placeable != null && !string.IsNullOrEmpty(placeable.GUID)) return placeable.GUID;
        if (!string.IsNullOrEmpty(info.gameObjectGUID)) return info.gameObjectGUID;
        return "i:" + info.gameObject.GetInstanceID();
    }

    public static StashEntry EntryOf(BuildingSystem.FurnitureInfo info, string key)
    {
        if (key != null) return StashEntry.Stored(info.furniture.Id, Skin(info), Alt(info), key);
        return StashEntry.Plain(info.furniture.Id, Skin(info), Alt(info), Math.Max(1, info.amount));
    }

    public static BuildingSystem.FurnitureInfo FindPlain(string id, int skin, int alt)
    {
        BuildingSystem system = System;
        if (system == null || system.availableFurnitures == null) return null;
        for (int i = 0; i < system.availableFurnitures.Count; i++)
        {
            BuildingSystem.FurnitureInfo info = system.availableFurnitures[i];
            if (IsStored(info) || !Shareable(info)) continue;
            if (info.furniture.Id == id && Skin(info) == skin && Alt(info) == alt && info.amount > 0) return info;
        }
        return null;
    }

    public static Furniture Resolve(string id)
    {
        if (string.IsNullOrEmpty(id) || IsMod(id)) return null;
        Furniture furniture = SavableScriptableObject.LoadFromPath(id) as Furniture;
        if (furniture == null) CoopLog.Once("StashGame.furniture." + id, "stash: furniture not found: " + id);
        return furniture;
    }

    public static void RefreshMenu()
    {
        try
        {
            if (BuildingSystemMenu.instance != null) BuildingSystemMenu.instance.UpdateMenu();
        }
        catch (Exception e)
        {
            CoopLog.Once("StashGame.RefreshMenu", e);
        }
    }

    public static FurnitureManager Manager(string guid)
    {
        if (string.IsNullOrEmpty(guid)) return null;
        FurnitureManager[] all = UnityEngine.Object.FindObjectsByType<FurnitureManager>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].GUID == guid) return all[i];
        }
        return null;
    }
}
