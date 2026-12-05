# Taking full pieces into the shared stash — design (target 0.12.2-dtail.10)

## Why
dtail.9 made one shared furniture stash, but a piece that still holds things (a shelf with items, a fridge, a tank with liquid, a station mid-craft or with fuel) cannot be taken in co-op: "the piece cannot be taken". The user wants it to go into the shared stash with its contents, as in single player, wherever it is taken.

## Decisions by the user (2026-12-05)
- Full pieces go into the shared stash with their contents.
- It must also work when the host is in another area (the "remote path"), not only next to the host.

## What counts as contents
The game's own rule (`BuildingSystem.HasSaveableContent`): items in a `Storage`, liquid in a `LiquidStorage`, a `CraftingBase` in progress, fuel burning or fuel/refuse in a `Fuel` slot.

## How it works
### Who holds the area decides the path
- **The host holds it** (the host is in that area): the host's game runs the game's own take, `FurniturePlaceable.Take(...)`. The real object goes hidden into the host's stash with its contents, exactly as in single player. The framework reports it as removed and base sync removes it for everyone. The stash snapshot gives guests a placeholder.
- **A guest holds it** (the host is elsewhere): the holding guest's game
  1. checks the piece (rules below),
  2. copies the saved state of every saveable part of the piece (`SaveData.Capture` for each `SavableScript` under it, the game's own save format),
  3. sends that package to the host as a blob (`NetBlob`, name `stash-store-<req>`),
  4. waits. The host builds a hidden copy (below) and answers yes/no,
  5. on yes, removes the piece from the world without giving it to anyone (as the framework's `Building.Remove` does, minus its "holds things" refusal), so base sync removes it for everyone. On no, the piece stays where it was.
- The order is "copy first, remove after": if anything fails, the piece stays in the world with its contents. The cost: if the holding guest drops between the host's yes and the removal, the piece can exist twice (in the stash and in the world). That is rare and costs no items.

### The host builds a hidden copy (remote path)
Like the game does when it loads a stored piece from a save: instantiate the furniture's prefab (`Furniture.GetPrefab(alt)`) under `BuildingSystem.inventoryLocation`, give its `FurniturePlaceable` a new GUID and the skin/alt meta, then load each part's saved state into the matching part (same position in `GetComponentsInChildren<SavableScript>(true)` and same type; the part's GUID is swapped to the sender's for the load, as container sync already does). If any part doesn't match or fails to load, the copy is destroyed and the answer is no. Then `AddFurniture(furniture, copy, out saved, 1, meta)` keeps it as a stored entry.

### Refused, with a clear reason
- The game's own `CanTake` fails.
- Something is placed on or attached to it: "take the things on it first".
- An item sits on it, it needs an item, or it has trash: "clear it first" (the game would hand those to whoever takes it).
- Someone has one of its containers or its station open: "someone is using it".
- The game is saving, or the host doesn't answer within 15 s.
- Furniture from another mod.

### Who asks
- A guest in an area held by someone else: the take request goes to the holder as today (`REQT`). The holder runs the path above and answers the request when it is done.
- The holder taking a piece in its own area from the build menu: the same path, started from the take hook.

## Also fixed: building in an area a guest holds (dtail.9 bug)
dtail.9 skipped stash changes made inside the game's own Place/Take/Move. But a guest who holds an area builds there with the game's own Place/Take. Its stash changes are real and must reach the host: a placed piece would come back in the next snapshot (a duplicate), and a taken one would be removed (lost). From dtail.10, changes inside those methods are skipped only when the guest does not hold the area.

## In-game checks
- **C1:** Host and guest in the same area. The guest takes a shelf with items → it disappears for both, shows in the build menu as "(Contains Items!)". Placing it again → the items are still in it.
- **C2:** Host in another area. A guest takes a full shelf → same as C1, and after the host saves and reloads, the shelf and its items are still in the stash.
- **C3:** Same as C2 with a fridge/tank with liquid and a station with fuel or a craft in progress.
- **C4:** A piece with something placed on it, or a container someone has open → refused with the reason, nothing changes.
- **C5:** A guest holding an area places and takes plain furniture → the shared stash counts stay right (no duplicate, no loss).
