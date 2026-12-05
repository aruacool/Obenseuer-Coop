# Full pieces into the shared stash — implementation plan

> For agentic workers: executed inline (superpowers:executing-plans).

**Goal:** a guest can take a piece that still holds things; it goes into the host's shared stash with its contents, whoever holds the area.
**Spec:** docs/superpowers/specs/2026-12-05-full-pieces-into-stash-design.md
**Tech:** C# 5 / net472, BepInEx 5+6, HarmonyX, ObenseuerCore (SaveData, NetBlob, Building events). Pure tests in tests/PayCore.Tests.

## Global constraints
- C# 5 (no `?.`, no `$""`, no expression bodies), TreatWarningsAsErrors.
- Lobby version `0.12.2-dtail.10`. Branch `feature/full-pieces`.
- Copy first, remove after: a failure never removes the piece.

### Task 1: Wire (pure)
- `StashWire.Stored(reqId, ok, reason)` → `SSTORED|req|1/0|reason`, parsed into `ReqId/Ok/Reason`.
- `StorePackage { Id, Skin, Alt, Parts }`, `StorePart { Type, Guid, Json }`; `StoreWire.Encode/TryDecode` (length-prefixed, any text in Json), `BlobName(reqId)` = `stash.store.<req>`, `TryReqId(name, out req)`, `MaxParts` 64.
- Tests: `StashWire_StoredAnswer`, `StoreWire_RoundTrips`, `StoreWire_RejectsBad`, `StoreWire_BlobNames`. Run test.sh → ALL PASS.

### Task 2: Holder's stash changes are real
- `StashHooks`: the native Place/Take/Move scope only mutes forwarding when this guest is not `FreeRoam.IAmAuthority`. Build.

### Task 3: Store (game side) — `StashStore.cs`
- `Refusal(FurniturePlaceable, FurnitureManager)`: the spec's refusal list (CanTake, pieces on it, item/itemRequired/trash, a container/station lock via `ContainerWire.KeyOf` + `ContainerHost.HeldBy`, SaveData.Busy, mod furniture).
- Host: `StoreHere(placeable)` = `placeable.Take(go, list, out saved, true, false)`.
- Holder guest: `Capture(placeable)` → `StorePackage`; `RemoveFromWorld(manager, placeable)` (child/attached unlink, `TookFurniture`, `Destroyed`, Destroy).
- Host: `Rebuild(StorePackage, out reason)` → prefab under `inventoryLocation`, new GUID, meta, per-part `SaveData.Apply` with GUID swap, `AddFurniture(..., copy, out saved, 1, meta)`.
- Build.

### Task 4: Wiring
- `BuildHost.Take`: when `Building.Remove` refuses and the piece has contents → host: StoreHere + ack ok "stored"; holder guest: start remote store and ack the requester when the host answers.
- `BuildHooks.TakePrefix`: a guest holder's own take of a full piece in its area → remote store.
- `StashRemote`: pending stores (15 s timeout), blob send, `SSTORED` handling, removal on yes. Host: blob receive → Rebuild → `SSTORED`.
- `BuildGuest`: an ok take ack with reason "stored" shows "Stored with its contents".
- Plugin: blob handler, tick, reset. Build + tests.

### Task 5: Ship
- `LobbyVersion` dtail.10, readme, package, combined zip, push the branch, memory.
