# Shared furniture stash — design (branch feature/furniture-pickups)

## Why
Guests couldn't keep furniture. The stash (`BuildingSystem.availableFurnitures`) is part of the host's world save, so a guest only has a throwaway copy, which is replaced on every join. Placing from that copy never took the piece out of the host's stash, so pieces were duplicated. Furniture a guest bought, took back or picked up was lost on rejoin, so furniture pickups were refused.

## Decisions by the user (2026-12-05)
- **One shared stash for the group.** The host's stash is the real one.
- **Stash entries with contents** (a container picked up with items inside, which the game keeps as the real hidden object) can be placed by guests.
- **Taking a full container back into the stash** stays on the backlog. The framework refuses to take furniture that holds things, so it needs a framework change.

## How it works
- **Guest → host:** postfixes on a guest's `BuildingSystem.AddFurniture(Furniture, GameObject, out GameObject, int, Meta)` (the 3-arg overload calls this one) and `RemoveFurniture(FurnitureInfo, int, bool)`, while in the host's world, send `SADD`/`SREM` (furniture id, skin, alt, amount) on a new `stash` channel. They are skipped while a snapshot is being applied.
  - This covers every way furniture comes and goes: picking it up, buying, selling, taking back a placed piece (`BuildGuest.OnGive`), and placing (`BuildGuest` removes the piece after the host's ack).
  - Only plain entries are forwarded (no saved object).
- **Host:** applies `SADD` with `AddFurniture` and `SREM` by removing from the matching plain entry. A remove for something the stash no longer has is logged and ignored, and the next snapshot corrects the guest.
- **Snapshot:**
  - The host hashes its stash once a second. When it changes, or a guest says hello, the host sends `SSNAP` to the guests in its world.
  - Plain entries are `id|skin|alt|amount`. Stored entries are `id|skin|alt|key`, where the key is `gameObjectGUID`, or `i:<instance id>` before the object has been saved.
- **Guest applies the snapshot:**
  - Plain entries are diffed per `id|skin|alt` and fixed with `AddFurniture`/`RemoveFurniture` (guarded).
  - A local stored entry whose key the host no longer has is removed, and its hidden object is destroyed.
  - A stored entry the guest doesn't have becomes a placeholder: a `FurnitureInfo` with an inactive empty GameObject, inserted straight into the list. A real object would be destroyed by `AddFurniture` (it has no saveable content), and the object keeps the game from merging the placeholder with plain entries.
- **Placing a stored entry:**
  - The guest's `GuestPlace` sends `SPLACE|req|key|manager|pos|rot|childRot` instead of refusing.
  - The host finds the entry by key and places it the way `BuildingSystem.Place` does for a stored object: `SetActive`, parent it to the manager, set position and rotation, `ReconnectPower(go, manager.powerGrid)`, refresh `NaturalLightSourceChecker`, `FurniturePlaceable.SetFurnitureInfo(info, manager)` (the framework then raises `FurniturePlaced`, so base sync shows it to everyone), then `RemoveFurniture(info, 1, true)`.
  - The host answers `SACK`. On success the guest drops its local copy.
- **Pickups:** `FurnitureCollectable`, and packages that carry furniture, move from Refuse to Claim (the host takes the object out of the world and the guest runs `Interact`). The guest's `AddFurniture` is then forwarded like any other.
- **Out of scope:**
  - Item stacks: those are inventory items being placed, not stash entries.
  - Furniture from other mods: unchanged.
  - Parenting onto other furniture when placing a stored entry: same as guest placement today.

## In-game checks
- F1: A guest places a chair from the stash. The host's stash count goes down by one, and the guest's menu matches.
- F2: A guest picks up floor furniture. It shows in everyone's stash and survives the guest rejoining.
- F3: A guest buys furniture at a shop. It is in the shared stash after rejoining.
- F4: A guest takes back a placed piece. It shows in everyone's stash.
- F5: The host picks up a full container. A guest sees it in their stash, places it, and it appears for everyone with its items.
- F6: Two players place the last chair at the same time. Only one placement keeps a stash piece, and the other player's menu corrects.
