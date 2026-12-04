using System.Collections;
using System.Reflection;
using HarmonyLib;

// How a guest in the host's area picks up a world collectible that is not a plain item or coin.
// Local: the guest's own pickup is enough, because what it gives is shared anyway (JournalSync shares notes and
// recipes) or is the guest's own respawning copy. Claim: the area authority removes it from the world first, then
// the guest opens it here (packages, glow). Refuse: not shared yet (quest items, the new-game box, furniture).
internal enum PickupWay
{
    Refuse,
    Local,
    Claim
}

internal static class SharedPickups
{
    private static readonly FieldInfo PackageTaskItems = AccessTools.Field(typeof(CollectiblePackage), "taskItems");
    private static readonly FieldInfo PackageFurniture = AccessTools.Field(typeof(CollectiblePackage), "furnitures");

    public static PickupWay WayOf(Collectible item)
    {
        if (item == null) return PickupWay.Refuse;
        if (item is CollectibleNote || item is CollectibleRecipe || item is CollectibleRecipes || item is CollectibleRecipeBook) return PickupWay.Local;
        if (item is CollectibleStartPackage) return PickupWay.Refuse;
        CollectiblePackage package = item as CollectiblePackage;
        if (package != null) return Carries(package, PackageTaskItems) || Carries(package, PackageFurniture) ? PickupWay.Refuse : PickupWay.Claim;
        if (item is WastelandGlow) return ItemHost.Respawns(item) ? PickupWay.Local : PickupWay.Claim;
        return PickupWay.Refuse;
    }

    // A package's quest items and furniture would land in world state the guest does not keep, so such
    // packages wait for quest and furniture sharing.
    private static bool Carries(CollectiblePackage package, FieldInfo field)
    {
        if (field == null) return true;
        ICollection list = field.GetValue(package) as ICollection;
        return list != null && list.Count > 0;
    }
}
