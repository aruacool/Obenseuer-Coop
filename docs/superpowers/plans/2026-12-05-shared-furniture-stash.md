# Shared Furniture Stash Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** The host's furniture stash is the group's stash; guests forward their stash changes, get snapshots, can place stored (contents) entries and pick up furniture.
**Architecture:** New `stash` channel: guests forward `SADD`/`SREM`, the host sends `SSNAP` snapshots, and stored entries are placed with `SPLACE`/`SACK`. Pure codec and diff in `StashWire`; game sides in `StashHost`/`StashGuest`/`StashHooks`.
**Tech Stack:** C# 5 / net472, HarmonyX, PayCore.Tests (net10.0).
**Spec:** `docs/superpowers/specs/2026-12-05-shared-furniture-stash-design.md`

## Global Constraints
- C# 5, TreatWarningsAsErrors, try/catch with `CoopLog.Once` at every game-facing entry.
- Fields cleaned of `|`, `\r`, `\n`; a snapshot holds at most 512 entries.
- Mod furniture (`obx:` ids) is never forwarded or placed.

## Review Focus
1. Echo loops: the guest applying a snapshot must not forward. The test is `StashGuest` applying under an `applying` counter, checked in Task 3 by reading the code path.
2. The guest's place ack: `BuildGuest` removes after the ack, and that remove is forwarded once. There is no forwarding inside `BuildGuest` paths beyond that.
3. Placeholder entries are never diffed as plain and never forwarded. The test is `StashDiff_IgnoresStored`.
4. A stale `SREM` on the host (entry gone) is ignored, not a crash.
5. A snapshot during the build preview must not drop `currentFurniture` (only amounts change, and the entry objects are kept).

### Task 1: `StashWire` + `StashDiff` (pure)
- [ ] Tests: `StashWire_RoundTrips` (`SADD`, `SREM`, `SSNAP` with plain+stored, `SPLACE`, `SACK`, `SHELLO`), `StashWire_RejectsBad`, `StashDiff_PlainAmounts` (local {a:2,b:1}, host {a:1,c:3} → remove a:1, b:1; add c:3), `StashDiff_IgnoresStored`, `StashDiff_StoredKeys` (local keys {k1,k2}, host {k2,k3} → drop k1, add k3), `StashWire_HashStable`.
- [ ] RED, implement, GREEN, commit.
### Task 2: Host side (`StashHost`)
- [ ] Apply `SADD`/`SREM`, snapshot tick with a hash, `SPLACE` stored placement, `SACK`. Build 0 errors. Commit.
### Task 3: Guest side (`StashGuest`, `StashHooks`)
- [ ] Hook `AddFurniture`(5-arg)/`RemoveFurniture`, apply `SSNAP` (plain diff, stored drop/placeholder), hello on arrival, `BuildHooks.GuestPlace` stored → `SPLACE`. Build 0 errors. Commit.
### Task 4: Pickups
- [ ] `SharedPickups.WayOf`: `FurnitureCollectable` → Claim; packages with furnitures (no task items) → Claim. `ItemHost.PickOther` already handles Claim. Run the tests. Commit.
### Task 5: Ship
- [ ] Plugin wiring (channel, ticks, resets), `LobbyVersion = "0.12.2-dtail.9"`, readme, package, zip, push the branch, update memory.
