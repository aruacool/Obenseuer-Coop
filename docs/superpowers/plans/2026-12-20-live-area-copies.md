# Live Area Copies Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every player keeps a current copy of every area, patched record by record while others play there, so a trip loads from the local copy with no wait on the host, and anything that missed its update is fixed by a check.

**Architecture:** The unit of sync is one saved object's record (area, GUID, canonical hash, JSON), captured with the game's own save code. Pure pieces: `AreaRecords` (parse, canonical hash, patch an area file; fsData, so tested in the splice harness), `RecordWire` and `RecordBuckets` (messages, bucket digests; PayCore.Tests), `RecordQueue` (coalescing and sequence gaps), `ClaimBook` and `LocalTripRule`. Unity glue: `RecordCapture`, a measuring `RecordCensus`, the authority's `RecordSweep`, everyone's `RecordKeep`, `RecordCheck`, then instant travel in `FreeRoamPredict.*`. The plan ships in four builds, each gated by what the previous one measured.

**Tech Stack:** C# 5 (LangVersion 5), Unity 6 Mono, Harmony, BepInEx 5 and 6, ObenseuerCore (`NetBlob`, `SaveData`), the game's FullSerializer (`fsData`), Newtonsoft.Json.

**Spec:** `docs/superpowers/specs/2026-12-19-coop-prediction-design.md` (Part B) and `docs/superpowers/specs/2026-12-20-save-record-inventory.md` (facts about the save format). Replaces `2026-12-19-predicted-travel.md`.

**Prerequisite:** the predicted-presses plan is shipped.

## Global Constraints

- C# LangVersion 5; warnings are errors; both loaders build (`-p:Loader=BepInEx5`, `-p:Loader=BepInEx6`) with `0 Error(s)`, `0 Warning(s)`.
- Pure string/collection classes have no `UnityEngine` reference and compile into `tests/PayCore.Tests` (`<Compile Include="../../X.cs" />`, `Run("XTests", XTests.Run)` in `Program.cs`). Classes on `fsData` are checked in `tests/SpliceHarness/Harness.cs` (as `GuestSplice` is).
- No game save data, game assemblies or fixtures copied from saves go into the repository. Test documents are written by hand in the tests.
- Area names pass `FreeRoam.Plain` before any path is built from them. GUIDs are at most 128 chars of `[A-Za-z0-9_./-]`, never `..`.
- Canonical hash: SHA-256 over the canonical record's compact JSON (UTF-8), first 16 lowercase hex chars.
- Buckets: 64; a GUID's bucket is the first byte of SHA-256(GUID) mod 64; a bucket digest is the first 16 hex of SHA-256 over its sorted `guid:hash\n` lines (empty bucket: `""`).
- Every file write is atomic (`.tmp` then move). A copy that fails to parse is deleted and refetched.
- Background blobs only when `BlobBudget.Room`. Nothing captures or patches while `SaveData.Busy` or `SaveController.Loading`.
- Each player's own world records (`GuestSplice.RemoveGuids`, `GuestSplice.SeedGuids`) are never sent, patched or applied by this system.
- Config, section `Travel`: `LiveCopies` (default true), `InstantEmpty` (default true), `InstantOccupied` (default false). Section `Debug`: `RecordCensus` (default false, true only in the census build).
- Bump `Plugin.LobbyVersion` per build. Push only to `origin feature/coop-phases`. Packaging as for every build (framework unchanged, two DLLs replaced, README-dtail.txt, verified hashes, new scratch folder per splice run). Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

- A record refers to an object defined inside another record, and that other record is replaced or removed: the dependent record gets its own copy first and the file still loads. (Task 1: `ReplacingReferredRecordCopiesItOut`.)
- The same object captured live and read back from the game's own save hashes the same despite different `$id` numbers; if it doesn't, the census says which classes, and those classes are left out of the check until fixed. (Task 1: `SameObjectDifferentIdsSameHash`; Task 2 measures it in game.)
- An object was destroyed (picked up) while the copy still has its record: the check removes copy records the authority doesn't list in that bucket, so digests converge instead of mismatching forever. (Task 1: `RemoveDropsRecord`; Task 6: `ExtraCopyGuidsRemoved` in `RecordBucketsTests`.)
- A batch is lost or arrives out of order: sequence gaps mark the area for a full check, and an older batch never overwrites a newer record. (Task 4: `GapIsReported`, `OlderSequenceIgnored`.)
- The census shows a class whose record changes every sweep with nobody near (time-advancing fields): it doesn't flood the network, because only the measured fields are ignored in the change test and the class is swept on the slow pass. (Task 3 fills `RecordTiers`; Task 4: `TimeOnlyChangeIsNotAChange`.)

---

## Build A: measure

### Task 1: AreaRecords (parse, canonical hash, patch)

**Files:**
- Create: `AreaRecords.cs`
- Modify: `tests/SpliceHarness/Harness.cs` (new section calling `AreaRecords` by reflection, as it calls `GuestSplice`)

**Interfaces:**
- Consumes: `SpliceIds.Renumber(fsData, long)`, `SpliceIds.CollectIds`, `SpliceIds.MaxId`; the copy-out logic `GuestSplice` uses for removed entries (extract it into a shared private helper in `AreaRecords` or `SpliceIds`; `GuestSplice`'s harness checks must still pass).
- Produces: `internal static class AreaRecords` with
  - `public static bool Read(byte[] file, out List<KeyValuePair<string, string>> records, out string error)`: GUID to the record's `Data` as compact JSON, in file order.
  - `public static string Canonical(string guid, byte[] file)` and `public static string CanonicalOf(string recordJson)`: `$id`s renumbered from 1 in order of appearance, every `$ref` to an id outside the record replaced by a copy of that object; returns compact JSON.
  - `public static string Hash(string canonicalJson)`: 16 hex.
  - `public static Dictionary<string, string> Manifest(byte[] file)`: GUID to canonical hash.
  - `public static bool Patch(byte[] file, IList<KeyValuePair<string, string>> upserts, ICollection<string> removals, out byte[] result, out string error)`: header unchanged; upserted records take new ids above the file's highest; before a record is replaced or removed, any other record's `$ref` into it is given its own copy; a GUID not in the file is appended.

- [ ] **Step 1: Write the failing harness checks** (hand-written documents, as in the existing `quest`/`chain` fixtures):
  - `ReadListsRecordsInOrder`: three records come back in file order with their JSON.
  - `SameObjectDifferentIdsSameHash`: `{"a":{"$id":"7","v":1},"b":{"$ref":"7"}}` and `{"a":{"$id":"412","v":1},"b":{"$ref":"412"}}` have equal `Hash(CanonicalOf(...))`.
  - `OutwardRefIsCopiedIn`: a record whose `$ref` points into another record canonicalizes to a document holding the object itself and no outward `$ref`.
  - `UpsertReplacesOnlyTarget`: patching record B leaves A and C byte-identical in `Read`, and B equals the new JSON (by canonical hash).
  - `UpsertIdsDoNotCollide`: an upsert carrying `"$id":"1"` into a file whose highest id is 900 gets ids above 900; `GuestSplice.IdPairs` on the result is true.
  - `ReplacingReferredRecordCopiesItOut`: C holds `{"$ref":"5"}` into B; replacing B leaves C holding its own copy, and `IdPairs` is true.
  - `RemoveDropsRecord`: removing B leaves A and C; `Manifest` has no B.
  - `TopLevelRefRecord`: a record whose whole `Data` is `{"$ref":"5"}` is read, hashed (as the referred object) and survives a patch of another record.
  - `HeaderUntouched`: `SaveName`, `LevelName` and the other header fields are unchanged after a patch.
- [ ] **Step 2: Run** `TMPDIR=<new folder> bash tests/SpliceHarness/run.sh`. Expected: FAIL (the type is missing).
- [ ] **Step 3: Implement `AreaRecords`** on `fsJsonParser`/`fsJsonPrinter` and `fsData`, reusing `SpliceIds`.
- [ ] **Step 4: Run the harness.** Expected: every check `PASS`, including the existing `GuestSplice` checks.
- [ ] **Step 5: Commit** "AreaRecords: read, canonical hash and patch of area save files".

### Task 2: RecordCapture and the census

**Files:**
- Create: `RecordCapture.cs`, `RecordCensus.cs`
- Modify: `Plugin.cs` (config `Debug/RecordCensus`; tick), `tests/GameChecks/GameChecks.cs`

**Interfaces:**
- Consumes: `AreaRecords.CanonicalOf`, `AreaRecords.Hash`, `AreaRecords.Manifest` (Task 1); `ObenseuerCore.SaveData.Capture(UnityEngine.Object)`; `SaveController.tempSavedata_Level`/`tempSavedata_Global` (static `List<SaveController.ObjectDataHeader>`), `SaveController.Serialize(Type, object)`, `SaveController.SavingStarted`/`SavingDone`; `FreeRoamHold.AuthorityOf(string)`.
- Produces:
  - `internal static class RecordCapture { public static string Capture(SavableScript script, out string guid); public static string StepOf(Type type); }`: `StepOf` returns the save step name per the inventory (`OnSavingGameDestructibleList` for `DestructibleList`; `OnSavingGameLatePrimary` for `FurniturePlaceable`, `TenementUpgradeCleanupArea`; `OnSavingGameTertiary` for `FurnitureManager`, `GrowingSpot`; otherwise `OnSavingGame`). `OnSavingGame` classes go through `SaveData.Capture`. The others swap both temp lists for empty ones, invoke the step by cached reflection, take the header whose `GUID` matches, serialize its `Data`, and restore the lists in `finally`. Returns null while saving or loading, or on any exception (logged once per class).
  - `RecordCensus`: runs only with the switch on, only on the area's authority.

- [ ] **Step 1: Sweep.** Every `SavableScript` with a GUID in the active scene, captured round-robin within 1 ms per frame. Per class it keeps count, mean and max capture ms, and bytes. Per GUID it keeps the last canonical hash and JSON.
- [ ] **Step 2: Change log.** From the second full pass on, a changed hash records the class, the top-level fields that differ (compare the two JSON objects with Newtonsoft `JObject`), and whether any player was within 10 m of the object.
- [ ] **Step 3: Save comparison.** On `SavingStarted`, capture 200 random GUIDs of the area. On `SavingDone`, read the area file the game just wrote, and compare `Manifest` hashes with the captures. Log `census: <n>/200 live captures match the saved file` and the classes that don't match.
- [ ] **Step 4: Output.** After each full pass write `<GuestSession.Folder or the host's coop folder>/census/<area>.csv` (class, count, mean ms, max ms, bytes, changes per minute alone, changes per minute with a player near, changing fields), and one summary log line per pass.
- [ ] **Step 5: GameChecks:** `"SaveController keeps tempSavedata_Level and tempSavedata_Global as List<ObjectDataHeader>"`, `"ObjectDataHeader still has GUID and Data"`, `"SaveDataHeader still keeps its records in Data"`, `"SaveController.Serialize(Type, object) still exists"`, `"SaveController.SavingStarted and SavingDone are still events"`, and one check per save step in `StepOf` (`"DestructibleList still saves in OnSavingGameDestructibleList"`, which means the method still calls `SaveController::SerializeData`).
- [ ] **Step 6: Build both loaders; PayCore, splice and GameChecks pass. Commit** "RecordCapture and the record census".

### Task 3: Ship the census build, play, read the numbers

- [ ] **Step 1: Bump the version, package with `RecordCensus = true` as the default, verify the zip, push, send.**
- [ ] **Step 2: The user plays one evening** as usual (host and guest), visiting the mines, the tenement, Kolhola and the markets, and riding a minecart once. Then shares both logs and the `census` folders.
- [ ] **Step 3: Create `RecordTiers.cs`** (pure) from the numbers:
  - `public const double FrameBudgetMs`: the per-frame capture time a full pass of the biggest area needs to finish in at most 120 s, capped at 2.
  - `public static readonly HashSet<string> Hot`: classes with changes when nobody acts on them, or changes more than once a minute while used (expected: `TrackTrain`, `Minitrain`, `MinitrainFuelTank`, crafting and growing classes, `LiquidStorage`).
  - `public static readonly Dictionary<string, string[]> TimeFields`: per class, the fields that changed with nobody near **and** that the game catches up on load (`savedTimeAndDay`, ages). A field goes in only if the census shows it changing alone.
  - `public static readonly HashSet<string> NoCheck`: classes whose live capture didn't match the saved file in Step 3 of Task 2.
  - Tests in `tests/PayCore.Tests/RecordTiersTests.cs`: the sets don't overlap where they must not (`NoCheck` ∩ `Hot` is allowed; a class in `TimeFields` has at least one field).
- [ ] **Step 4: Commit** "RecordTiers from the census" with the measured numbers in the commit message.

## Build B: live copies and checks (no travel change)

### Task 4: RecordWire, RecordQueue and the authority's sweep

**Files:**
- Create: `RecordWire.cs`, `RecordQueue.cs` (pure), `tests/PayCore.Tests/RecordWireTests.cs`, `tests/PayCore.Tests/RecordQueueTests.cs`
- Create: `RecordSweep.cs`
- Modify: the existing syncs' apply/send points (`ItemHost`, `ContainerHost`, `MachineSync`, `TrainHost`, `LiquidSync`, `CraftHost`, `PlantPick`, `DoorSync`, `InteractableSync.Push`): one call each to `RecordSweep.Touch(obj)`
- Modify: test csproj and Program.cs; `FreeRoam.cs` (`Handle` routes the new messages); `Plugin.cs` (binds `Travel/LiveCopies`)

**Interfaces:**
- Consumes: `RecordCapture` (Task 2); `RecordTiers` (Task 3); `AreaRecords.CanonicalOf`/`Hash` (Task 1); `FreeRoamHold.AuthorityOf`; `NetBlob`; `BlobBudget.Room`.
- Produces:
  - `internal sealed class RecordLine { public string Guid; public string Hash; public string Json; }` (`Json == null` means removed)
  - `RecordWire`: `public static string EncodeBatch(string area, ulong sender, long seq, IList<RecordLine> lines)`; `public static bool TryDecodeBatch(string text, out string area, out ulong sender, out long seq, out List<RecordLine> lines)`. Format: first line `REC1|area|sender|seq`, then one line per record `guid\thash\tjson` (compact JSON has no raw newline or tab; a removal is `guid\t-\t`).
  - `RecordQueue`: `public void Put(RecordLine line)` (the latest per GUID wins); `public List<RecordLine> Take(int max)`; `public bool Accept(ulong sender, string area, long seq, out bool gap)` (false for a seq not greater than the last seen from that sender and area; `gap` when it skips one).
  - `RecordSweep`: `public static void Touch(UnityEngine.Object obj)`; tick on the area's authority only. It sends one batch per area per second as a blob named `rec-<area>-<seq>` to every peer and the host, and flushes before the scene unloads (`SaveController.PlayerWillChangeLevel`). `internal static Dictionary<string, string> LiveHashes` (GUID to canonical hash of the current scene) and `internal static bool LiveComplete` (a full pass has finished in this scene).

- [ ] **Step 1: Write the failing tests:**
  - `BatchRoundTrips` (three lines, one removal), `RejectsBadGuid` (`../x`), `RejectsBadArea`, `RejectsTabInJson`.
  - `LatestWins` (two `Put`s of one GUID give one line with the second hash), `TakeRespectsMax`.
  - `GapIsReported` (seq 1 then 3: accepted, `gap` true), `OlderSequenceIgnored` (seq 3 then 2: false).
  - `TimeOnlyChangeIsNotAChange`: add `public static string ChangeHash(string cls, string canonicalJson)` to `RecordTiers` (hash with that class's `TimeFields` removed); two records differing only in `savedTimeAndDay` have equal `ChangeHash`, and a change in `currentStock` gives a different one.
- [ ] **Step 2: Run, expect a build failure; implement the pure classes; run, expect `ALL PASS`.**
- [ ] **Step 3: Implement `RecordSweep`.** Three queues: touched objects (captured next frame), `Hot` classes (every 5 s), everything else (the slow pass), all inside `RecordTiers.FrameBudgetMs`. A record is sent when `ChangeHash` differs from the last sent. Keep `LiveHashes` and `LiveComplete` for Task 6. Nothing runs when `Travel/LiveCopies` is false. Classes in `NoCheck` are still sent; they are left out of digests only.
- [ ] **Step 4: Add the `Touch` calls** at the existing syncs' points where they apply a change or send one.
- [ ] **Step 5: Build both loaders; all checks pass. Commit** "Record sweep on the area's authority".

### Task 5: RecordKeep (everyone patches their copies)

**Files:**
- Create: `RecordKeep.cs`
- Modify: `GuestWorld.Splice.cs` (seed copies from each ticket), `FreeRoam.cs` (`ShipMine` seeds the guest's copy; the host side of stored copies seeds the host's), `FreeRoamStore.cs` (`NewestScene` prefers the host's live copy when it is newer than the host's own save)

**Interfaces:**
- Consumes: Tasks 1 and 4; `GuestSession.Folder`; `FreeRoamStore` store folder.
- Produces: `internal static class RecordKeep` with
  - `public static string CopyPath(string area)`: guest `<GuestSession.Folder>/coop/areas/<area>.tnmt`; host the store folder's `<area>.tnmt`.
  - `public static void Seed(string area, byte[] file)`: write atomically, then rebuild that area's manifest.
  - `public static void Receive(string blobText)`: decode, `Accept`, queue per area; a gap calls `RecordCheck.Mark(area)` (Task 6).
  - `public static Dictionary<string, string> ManifestOf(string area)`; `public static string[] DigestsOf(string area)`.
  - Batches are patched by `AreaRecords.Patch` on a background thread (`ThreadPool`), at most one area at a time, at least 2 s apart per area. Records for areas with no copy wait until a seed or a check fetches the file.
- [ ] **Step 1: Implement** as specified (nothing runs when `Travel/LiveCopies` is false); the main thread only queues, the worker reads, patches and writes. A parse failure deletes the copy and marks the area for a check.
- [ ] **Step 2: Seeds.** Every ticket's scene file (in `Place`, after a successful write) and the world file before splicing (`ticket.Files[WorldShip.GlobalsFile]`, kept as `<copies>/Globals.host.tnmt`); every file the guest ships to the host; the host's stored copies.
- [ ] **Step 3: World records.** On the host, `RecordSweep` also captures `DontDestroyOnLoad` savables whose records go to the world file, skipping `RemoveGuids` and `SeedGuids`; guests patch `Globals.host.tnmt`.
- [ ] **Step 4: Build both loaders; all checks pass. Commit** "RecordKeep: copies patched record by record".

### Task 6: RecordCheck (digests, fetch, and the check after a load)

**Files:**
- Create: `RecordBuckets.cs` (pure), `tests/PayCore.Tests/RecordBucketsTests.cs`, `RecordCheck.cs`, `RecordLiveApply.cs`
- Modify: test csproj and Program.cs; `FreeRoam.cs` (routes `RECSUM`, `RECGET`, `RECNR`), `Session.Join.cs` (start the background pass after join)

**Interfaces:**
- Consumes: Tasks 1, 4 and 5; `SaveData.ApplyByGuid(string guid, string json)`.
- Produces:
  - `RecordBuckets`: `public const int Count = 64; public static int Of(string guid); public static string[] Digests(IDictionary<string, string> manifest); public static List<int> Differ(string[] mine, string[] theirs); public static void Settle(IDictionary<string, string> mine, int bucket, IDictionary<string, string> theirs, out List<string> fetch, out List<string> remove)`.
  - Messages: `RECSUM|area|d0,...,d63` → reply blob `recl-<area>` (lines `guid\thash` for the differing buckets) or `RECNR|area` (the authority's live map has not finished a pass); `RECGET|area|guid,guid,...` (at most 200) → a `REC1` batch blob.
  - `RecordCheck.Mark(string area)`; `RecordCheck.Run(string area, Action<bool> done)`. The responder is the area's authority when someone is in it (answering from `RecordSweep.LiveHashes`, or `RECNR` while `LiveComplete` is false), otherwise the host (answering from its copy).
  - `RecordLiveApply.Allowed`: a `HashSet<string>` of classes that `ApplyByGuid` may write into a loaded scene. It starts empty, and a class is added only after the in-game check in Task 7.
- [ ] **Step 1: Write the failing tests:** `BucketIsStable` (same GUID, same bucket, in range), `EqualManifestsNoDiffer`, `OneChangeOneBucket`, `ExtraCopyGuidsRemoved` (`Settle` lists a GUID only the copy has in `remove`), `MissingOrChangedFetched`.
- [ ] **Step 2: Run, expect a build failure; implement `RecordBuckets`; run, expect `ALL PASS`.**
- [ ] **Step 3: Implement `RecordCheck`.** It runs in the background after joining, one area at a time and only when `BlobBudget.Room`, and after any sequence gap. Fetched records are patched in through `RecordKeep`.
- [ ] **Step 4: Check after a load.** After any load into an area someone else runs, wait for `LoadingDone` plus 2 s, then run the check against that authority. Every differing GUID is logged with its class as `coop: after loading <area>, <n> records differed: <class>=<count>,...`. Classes in `RecordLiveApply.Allowed` are applied with `ApplyByGuid`; the rest are patched into the copy only.
- [ ] **Step 5: Build both loaders; all checks pass. Commit** "RecordCheck: bucket digests, fetch, and the check after a load".

### Task 7: Ship Build B and test in game

- [ ] **Step 1: Bump, package, verify, push, send.**
- [ ] **Step 2: In-game checklist for the user:**
  - The host picks items out of the Kolhola trash while the guest is elsewhere. The guest then walks in by ticket, and the log line after loading reports 0 differing records for `Storage`.
  - Ride the minecart and refuel it, leave, and come back on the other player's machine: the cart's place and fuel match. The after-load line shows `TrackTrain`/`MinitrainFuelTank` at 0.
  - Drop items on the floor, leave, and the other player walks in: the items are there.
  - Leave the game running for an hour: no growing network use (the logs show batch sizes), and no hitch when walking around (a frame-time line per minute from the census code, kept in this build).
- [ ] **Step 3: Allow-list.** For each class the after-load lines report often, test `ApplyByGuid` in game: apply a record captured from the same object, and check it behaves (a trigger doesn't refire, a logic node keeps its state). Add only classes that pass to `RecordLiveApply.Allowed`, one commit per class with what was tested.

## Build C: instant travel into empty areas

### Task 8: Claim, check behind the fade, local load

**Files:**
- Create: `ClaimBook.cs`, `LocalTripRule.cs` (pure), with `tests/PayCore.Tests/ClaimBookTests.cs` and `LocalTripRuleTests.cs`
- Create: `FreeRoamPredict.Host.cs`, `FreeRoamPredict.Guest.cs` (partials of `FreeRoam`)
- Modify: `FreeRoam.cs` (`GuestDoor`, `Handle` for `CLAIM`/`CLAIMOK`/`CLAIMNO`), `FreeRoamHold.cs` (`HolderOf` consults claims first), `GuestWorld.cs` (`BeginLocal`), `Plugin.cs` (switches), `tests/GameChecks/GameChecks.cs`

**Interfaces:**
- Consumes: Tasks 5 and 6; `GuestSplice.Splice(byte[], ISet<string>, byte[], out byte[], out string)`; `GuestSplice.RemoveSetFor(byte[])`; `GuestProfile.FlushNow`; `FreeRoamStore.Retarget(byte[] globals, string scene, string entry)`; `GuestWorld.LoadRoutine`; `Session.PeersInArea`; `GameRefs.AreaId`.
- Produces:
  - `ClaimBook { public const float Hold = 30f; public bool TryClaim(string scene, ulong guest, float now, out ulong holder); public ulong Holder(string scene, float now); public void Release(string scene); }`
  - `LocalTripInput { public bool Enabled; public bool Occupied; public bool Busy; public bool HasCopy; public bool HasWorldCopy; public int LocalInRow; public float SecondsSinceTicket; }`; `LocalTripRule { public const int MaxInRow = 5; public const float MaxSeconds = 600f; public static bool Decide(LocalTripInput input, out string why); }`
  - `public static void GuestWorld.BeginLocal(string scene, string entry, byte[] sceneFile, byte[] globals)`: writes both files into the guest's slot, then runs the existing load routine without a ticket.
- [ ] **Step 1: Write the failing tests.** `ClaimBook`: `FirstClaimGranted`, `SecondClaimRefused`, `SameGuestReclaims`, `ClaimExpires` (at `now + 30.1`), `ReleaseFrees`. `LocalTripRule`: `AllClearIsLocal`; one false case per field (`Disabled`, `Occupied`, `Busy`, `NoCopy`, `NoWorldCopy`, `RowLimit` at 5, `AgeLimit` at 601), each with a non-empty `why`.
- [ ] **Step 2: Run, expect a build failure; implement; run, expect `ALL PASS`.**
- [ ] **Step 3: Host judge.** `CLAIMNO` reasons, in order: the scene is not `Plain`; someone is in it; `TryClaim` refuses; `WorldShip.Busy` for this guest. Otherwise `CLAIMOK` and log `coop: <guest> claimed <scene> for a local trip`.
- [ ] **Step 4: Guest door.** After `GuestDoor`'s existing checks, fill `LocalTripInput` and `Decide`. On false, log why and continue unchanged. On true: `ShipMine`, `GuestProfile.FlushNow`, start the fade, send `CLAIM|scene|entry`, and run `RecordCheck.Run(scene, done)` at the same time. Load locally when `CLAIMOK` has arrived and the check succeeded, both within 4 s of the door: splice `Globals.host.tnmt` with the guest's profile through `GuestSplice.Splice`, `Retarget` it to the scene and entry, and call `BeginLocal`. Otherwise send today's `GOTO` and continue as the ticket path does. A late `CLAIMOK` is ignored. Count `localInRow` (reset by every ticket) and `lastTicketAt`.
- [ ] **Step 5: GameChecks:** `"SaveController.ChangeLevel still saves then loads"` (its IL calls `SaveController::SaveGame`, then `SaveController::LoadGameWithMigration`).
- [ ] **Step 6: Build both loaders; all checks pass. Commit** "Instant travel into empty areas".
- [ ] **Step 7: Ship and test:** walk into an empty area you visited before, and the fade starts with no "asking the host" wait. Two guests take the same empty area: one goes local, one by ticket, and both see the same items. With `InstantEmpty = false`, every trip uses the ticket. Containers, items and money match after trips in both directions.

## Build D: instant travel into occupied areas

### Task 9: Join an occupied area from the local copy

**Files:**
- Modify: `FreeRoamPredict.Host.cs`, `FreeRoamPredict.Guest.cs`, `LocalTripRule.cs` and its tests

**Gate:** Build B's after-load lines show a median of 0 and at most 5 differing records per load, over at least one evening, for areas someone was in. If not, fix the classes they name first.

- [ ] **Step 1: Test first.** Add `Occupied` handling to `LocalTripInput`: occupied trips are allowed when `InstantOccupied` is true. Tests: `OccupiedNeedsSwitch`, `OccupiedAllowedWithSwitch`.
- [ ] **Step 2: Host judge.** For an occupied scene, answer `CLAIMOK|scene|join` without changing the area's authority. The guest arrives as a follower, as by ticket.
- [ ] **Step 3: Guest.** Run the check behind the fade against the authority's live map (`RECNR` means the ticket path), load the copy, then run the check after loading as in Task 6.
- [ ] **Step 4: Build, all checks pass, commit** "Instant travel into occupied areas (switch off by default)", **ship**, and test with `InstantOccupied = true`: follow the host into Kolhola, and the after-load line reports few or no differences. Turn the switch on by default only after an evening with no visible errors.
