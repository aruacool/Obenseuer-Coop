# Predicted Travel Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A guest walking into an area nobody is in loads it straight from its own current copy, with the host's approval hidden behind the loading fade, instead of waiting 3-6 s for a ticket.

**Architecture:** Three pure pieces, unit-tested in PayCore.Tests: `SceneHash`/`SceneTableWire` (content hashes and the `SCN` message), `SceneCacheStore` (the guest's verified file cache) and `LocalTripRule` (the yes/no for a local trip). Unity glue on the host (`FreeRoamPredict.Host.cs`: hash table, `SCNGET`, the `CLAIM` judge) and on the guest (`FreeRoamPredict.Guest.cs`: filling the cache, prefetch, the claim at the door, the local load through `GuestWorld.BeginLocal`). Anything uncertain falls back to today's `GOTO` path, already faded.

**Tech Stack:** C# 5 (LangVersion 5), Unity 6 Mono, Harmony, BepInEx 5 and 6, ObenseuerCore (`NetBlob`, `SaveData`).

**Spec:** `docs/superpowers/specs/2026-12-19-coop-prediction-design.md` (Part B)

**Prerequisite:** the predicted-presses plan is shipped and confirmed in game.

## Global Constraints

- C# LangVersion 5; warnings are errors; both loaders build (`-p:Loader=BepInEx5` and `-p:Loader=BepInEx6`), each `0 Error(s)`, `0 Warning(s)`.
- Pure classes have no `UnityEngine` reference and compile into `tests/PayCore.Tests` by `<Compile Include="../../X.cs" />`.
- Scene names pass `FreeRoam.Plain` (no `/ \ | " : .`) before any file path is built from them.
- Hash: SHA-256 of the file bytes, first 16 lowercase hex chars.
- Limits: cache 40 files; local trips 5 in a row; 10 minutes since the last full ticket; claim answer wait 2 s; one `SCNGET` in flight.
- Config switch: `Plugin.Instance.Config.Bind("Travel", "PredictTravel", true, ...)`; false means the ticket path only.
- Background blobs only when `BlobBudget.Room` is true.
- Bump `Plugin.LobbyVersion` for the shipping build. Push only to `origin feature/coop-phases`. Packaging rules as for every build. Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

- Two guests take doors into the same empty area within a second: the host grants one `CLAIM`; the other gets `CLAIMNO` and arrives by ticket as a follower. (Task 4: `SecondClaimRefused` in `ClaimBookTests`.)
- A cached file is truncated or edited on disk: the read-back hash check fails, the file is deleted, the trip uses the ticket. (Task 2: `CorruptFileIsDeletedAndMissed`.)
- The host was in the area and left, so its own save of it changed: the host's table hash changes, the guest's cache no longer matches, the trip uses the ticket (and prefetch refreshes it). (Task 3: `HashMismatchUsesTicket`; Task 4 recomputes after host saves.)
- The host never answers the claim (lag, a load): after 2 s the guest sends `GOTO` and continues as today; a late `CLAIMOK` is ignored. (Task 5: claim timeout path, listed in the in-game checks.)
- Long sessions on local trips only: globals drift from the host's. The rule forces a ticket after 5 local trips or 10 minutes. (Task 3: `RowLimitForcesTicket`, `AgeLimitForcesTicket`.)

---

### Task 1: SceneHash and SceneTableWire

**Files:**
- Create: `SceneTableWire.cs`
- Create: `tests/PayCore.Tests/SceneTableWireTests.cs`
- Modify: `tests/PayCore.Tests/PayCore.Tests.csproj`, `tests/PayCore.Tests/Program.cs`

**Interfaces:**
- Produces:
  - `internal static class SceneHash { public static string Of(byte[] data); }`: 16 hex chars; `null` for null or empty data.
  - `internal static class SceneTableWire { public const int MaxEntries = 64; public static string Encode(IDictionary<string, string> table); public static bool TryDecode(string text, out Dictionary<string, string> table); }`. Format: `SCN|scene=hash,scene=hash`. An empty hash means "the host has no file for this scene".

- [ ] **Step 1: Write the failing tests:**

```csharp
Assert(SceneHash.Of(new byte[] { 1, 2, 3 }) == "039058c6f2c0cb49", "hash of 01 02 03 is wrong");
Assert(SceneHash.Of(new byte[0]) == null, "empty data got a hash");
Dictionary<string, string> t = new Dictionary<string, string> { { "Interior Tenement Kolhola", "039058c6f2c0cb49" }, { "Open Sewer Tenement", "" } };
Dictionary<string, string> back;
Assert(SceneTableWire.TryDecode(SceneTableWire.Encode(t), out back) && back.Count == 2 && back["Open Sewer Tenement"] == "", "round trip failed");
Assert(!SceneTableWire.TryDecode("SCN|bad/name=039058c6f2c0cb49", out back), "a scene name with a slash was accepted");
Assert(!SceneTableWire.TryDecode("SCN|a=XYZ", out back), "a malformed hash was accepted");
```

- [ ] **Step 2: Run** `dotnet run --project tests/PayCore.Tests`. Expected: build failure, the types are not defined.
- [ ] **Step 3: Implement both classes** in `SceneTableWire.cs`. Scene names use the same character rule as `FreeRoam.Plain` (copy the rule, the pure file cannot reference `FreeRoam`), at most 128 chars. A hash is `""` or 16 chars `[0-9a-f]`.
- [ ] **Step 4: Run the tests.** Expected: `ALL PASS`.
- [ ] **Step 5: Commit** "SceneHash and SceneTableWire".

### Task 2: SceneCacheStore

**Files:**
- Create: `SceneCacheStore.cs`
- Create: `tests/PayCore.Tests/SceneCacheStoreTests.cs`
- Modify: test csproj and Program.cs

**Interfaces:**
- Consumes: `SceneHash.Of` (Task 1).
- Produces: `internal sealed class SceneCacheStore` with
  - `public SceneCacheStore(string root, int max)`
  - `public bool Put(string scene, byte[] data)`: writes `<root>/<scene>.scene` through `.tmp` + move, and `<scene>.hash`; evicts the oldest by write time above `max`.
  - `public byte[] Get(string scene)`: null if missing; re-hashes and deletes both files and returns null on mismatch.
  - `public string HashOf(string scene)`: the stored hash, or null.

- [ ] **Step 1: Write the failing tests** with a fresh folder under `Path.GetTempPath()`, deleted at the end:
  - `PutThenGetRoundTrips`: `Put("A", bytes)` then `Get("A")` equals the bytes and `HashOf("A") == SceneHash.Of(bytes)`.
  - `CorruptFileIsDeletedAndMissed`: overwrite `A.scene` with other bytes; `Get("A") == null`; `HashOf("A") == null`; both files gone.
  - `EvictsOldest`: `max = 2`; put A, B, C with `File.SetLastWriteTimeUtc` making A the oldest; A gone, B and C kept.
  - `RejectsBadNames`: `Put("../x", bytes)` is false and writes nothing.
- [ ] **Step 2: Run, expect a build failure.**
- [ ] **Step 3: Implement** `SceneCacheStore`.
- [ ] **Step 4: Run the tests.** Expected: `ALL PASS`.
- [ ] **Step 5: Commit** "SceneCacheStore: verified scene file cache".

### Task 3: LocalTripRule

**Files:**
- Create: `LocalTripRule.cs`
- Create: `tests/PayCore.Tests/LocalTripRuleTests.cs`
- Modify: test csproj and Program.cs

**Interfaces:**
- Produces:
  - `internal sealed class LocalTripInput { public bool Enabled; public bool Occupied; public bool Busy; public string CachedHash; public string HostHash; public int LocalInRow; public float SecondsSinceTicket; }` (`Busy` = following, voting or a trip running)
  - `internal static class LocalTripRule { public const int MaxInRow = 5; public const float MaxSeconds = 600f; public static bool Decide(LocalTripInput input, out string why); }`

- [ ] **Step 1: Write the failing tests**, one per reason, each starting from an input that is local (`Enabled`, not occupied, not busy, equal 16-hex hashes, `LocalInRow = 0`, `SecondsSinceTicket = 30`):
  - `AllClearIsLocal`: true.
  - `DisabledUsesTicket`, `OccupiedUsesTicket`, `BusyUsesTicket`: false.
  - `NoCacheUsesTicket` (`CachedHash = null`), `HostHasNoFileUsesTicket` (`HostHash = ""`), `HashMismatchUsesTicket`: false.
  - `RowLimitForcesTicket` (`LocalInRow = 5`), `AgeLimitForcesTicket` (`SecondsSinceTicket = 601`): false.
  - Every false case has a non-empty `why`.
- [ ] **Step 2: Run, expect a build failure.**
- [ ] **Step 3: Implement** `LocalTripRule.Decide`.
- [ ] **Step 4: Run the tests.** Expected: `ALL PASS`.
- [ ] **Step 5: Commit** "LocalTripRule".

### Task 4: Host side: scene table, SCNGET, CLAIM judge

**Files:**
- Create: `ClaimBook.cs` (pure) and `tests/PayCore.Tests/ClaimBookTests.cs`
- Create: `FreeRoamPredict.Host.cs` (partial of `FreeRoam`)
- Modify: `FreeRoam.cs` (`Handle` routes `SCNGET`, `CLAIM`; host tick calls `PredictHostTick`), `FreeRoamHold.cs` (`HolderOf` consults claims), `FreeRoamStore.cs` (after a guest copy is stored, mark the scene's hash dirty)
- Modify: `tests/GameChecks/GameChecks.cs`

**Interfaces:**
- Consumes: `SceneHash`, `SceneTableWire` (Task 1); `FreeRoamStore.NewestScene(string folder, string scene)`; `HolderOf`; `Session.AreaOf`, `Session.PeersInArea`; `BlobBudget.Room`.
- Produces:
  - `internal sealed class ClaimBook { public const float Hold = 30f; public bool TryClaim(string scene, ulong guest, float now, out ulong holder); public ulong Holder(string scene, float now); public void Release(string scene); }`
  - Host messages: in `CLAIM|scene|entry|hash`, out `CLAIMOK|scene` or `CLAIMNO|scene|reason`; in `SCNGET|scene`, out a blob named `scn-<scene>` (`Plugin.PluginGuid`); out `SCN|...` on change and to a joining guest.
  - `ulong HolderOf(string scene)` returns the live claim's guest before `arrivals`.

- [ ] **Step 1: Write the failing `ClaimBookTests`:** `FirstClaimGranted`; `SecondClaimRefused` (another guest within 30 s gets false, `holder` = the first); `SameGuestReclaims` (true); `ClaimExpires` (another guest at `now + 30.1` gets true); `ReleaseFrees`.
- [ ] **Step 2: Run, expect a build failure; implement `ClaimBook`; run, expect `ALL PASS`.**
- [ ] **Step 3: Implement the table.** `Dictionary<string, string> sceneHashes`; a dirty set filled by stored guest copies, by `SaveController.SavingDone` on the host (every scene file in the host's newest autosave), and at session start. At most one scene re-hashed per frame. Send changed entries as `SCN` to every peer; send the full table when a guest's join completes.
- [ ] **Step 4: Implement the claim judge.** `CLAIMNO` reasons, in order: the scene is not `Plain`; someone is in it (`PeersInArea` non-empty, or it is the host's `GameRefs.AreaId`); `ClaimBook.TryClaim` refuses; the hash differs from `sceneHashes[scene]`; `WorldShip.Busy` for this guest. Otherwise `CLAIMOK` and log `coop: <guest> claimed <scene> for a local trip`. No save, no ticket.
- [ ] **Step 5: Implement `SCNGET`.** Only for a scene nobody is in, only if `BlobBudget.Room`, file from `NewestScene`; otherwise no answer (the guest asks again later).
- [ ] **Step 6: GameChecks:** `"SaveController.SavingDone is still an event"`, `"SaveController.ChangeLevel(string, string) still exists"`, `"SaveController.ChangeLevel still saves then loads"` (its IL calls `SaveController::SaveGame` and then `SaveController::LoadGameWithMigration`; the local load reproduces that order).
- [ ] **Step 7: Build both loaders; PayCore, splice and GameChecks pass. Commit** "Host side of predicted travel: scene hashes, SCNGET, CLAIM".

### Task 5: Guest side: cache, prefetch, claim at the door, local load

**Files:**
- Create: `FreeRoamPredict.Guest.cs` (partial of `FreeRoam`)
- Modify: `FreeRoam.cs` (`GuestDoor`, `Handle` for `SCN`/`CLAIMOK`/`CLAIMNO`, `ShipMine` puts its file into the cache), `GuestWorld.Splice.cs` (`Place` puts the ticket's scene file into the cache), `GuestWorld.cs` (add `BeginLocal`), `Plugin.cs` (config bind)

**Interfaces:**
- Consumes: Tasks 1-4; `FreeRoamStore.Retarget(byte[] globals, string scene, string entry)`; `GuestWorld.LoadRoutine(null)` path; `GuestSession.MarkFollowing`, `MarkReload`, `Folder`, `AutosaveSlot`; `LoadingScreen.instance.Fade`.
- Produces:
  - `internal static SceneCacheStore SceneCache` rooted at `Path.Combine(GuestSession.Folder, "coop/scenes")`, max 40.
  - `public static void GuestWorld.BeginLocal(string scene, string entry, byte[] sceneFile)`: saves the guest's game to its slot, reads and retargets `Globals.tnmt`, writes the scene file into the slot, then runs the existing load routine with no ticket.
  - Counters `localInRow` (reset by every ticket) and `lastTicketAt`.

- [ ] **Step 1: Fill the cache.** `Place` → `SceneCache.Put(GuestSession.Scene, levelFile)` after a successful write; `ShipMine` → `SceneCache.Put(here, data)` after reading the shipped file.
- [ ] **Step 2: Keep the host's table** from `SCN` (merge). Prefetch: when not travelling and nothing is in flight, pick one scene with a non-empty host hash, no player in it, and a different cached hash. Send `SCNGET`, `Put` the blob when it arrives, and allow the next request after the blob or 30 s.
- [ ] **Step 3: Decide at the door.** In `GuestDoor`, after the flush and `Plain` checks and before `ShipMine`, fill a `LocalTripInput` and call `LocalTripRule.Decide`. On false, log `coop: local trip to <scene> not taken: <why>` and continue unchanged.
- [ ] **Step 4: Claim behind the fade.** On true: `ShipMine` (as today), `GuestProfile.FlushNow`, `MarkFollowing(scene, ...)`, start the fade, send `CLAIM|scene|entry|hash`, remember `claimScene`/`claimUntil = now + 2`. On `CLAIMOK` for `claimScene` with the file still in the cache, call `GuestWorld.BeginLocal`. On `CLAIMNO`, timeout, or a missing file, send today's `GOTO` text and set `gotoScene` exactly as the ticket path does. Log which. A late `CLAIMOK` after the fallback is ignored.
- [ ] **Step 5: Counters.** `BeginLocal` → `localInRow++`. Every follow ticket (`Session.Join.OnWorldReceived`) → `localInRow = 0`, `lastTicketAt = now`.
- [ ] **Step 6: Config switch** `Travel/PredictTravel` (default true) feeds `LocalTripInput.Enabled`.
- [ ] **Step 7: Build both loaders; PayCore, splice and GameChecks pass. Commit** "Guest side of predicted travel".

### Task 6: Ship and test in game

- [ ] **Step 1: Bump the version, package, verify the zip** (9 files, framework unchanged, both DLLs fresh).
- [ ] **Step 2: Push** to `origin feature/coop-phases`; send the zip.
- [ ] **Step 3: In-game checklist for the user:**
  - The guest walks into an empty area it visited before: the fade starts at once, with no "asking the host" wait. The log shows `claimed ... for a local trip` on the host and `local trip` on the guest.
  - The guest walks into the host's area: the ticket path, as today.
  - Two guests walk into the same empty area together: one local, one by ticket; both see the same items afterwards.
  - The host visits an area and leaves; the guest then walks in: either a ticket, or local after prefetch. Never the old state (check an item the host moved).
  - With `PredictTravel = false` in the config, every trip uses the ticket.
  - Leave containers, items and money as they were before walking in and out; nothing is duplicated or lost.
