# Predicted Presses Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A guest's press on a button or lantern runs at once on its own game, then is confirmed, corrected or rolled back by the area authority.

**Architecture:** A pure `PredictionBook` decides, per interactable key, when an open prediction is settled and how (no Unity types, unit-tested in PayCore.Tests). `InteractableSync.Predict.cs` is the Unity glue: it snapshots the target with the existing `Capture`, lets the press run locally, and feeds the authority's `IOK`/`IS`/`IREJ`, timeouts, authority changes and scene changes into the book, applying the snapshot on rollback. The authority side does not change.

**Tech Stack:** C# 5 (LangVersion 5), Unity 6 Mono, Harmony, BepInEx 5 and 6, ObenseuerCore framework.

**Spec:** `docs/superpowers/specs/2026-12-19-coop-prediction-design.md` (Part A)

## Global Constraints

- C# LangVersion 5; warnings are errors; both loaders build: `dotnet build ObenseuerCoop.csproj -c Release -p:GameDir="D:/SteamLibrary/steamapps/common/Obenseuer" -p:Loader=BepInEx5` and `-p:Loader=BepInEx6`, each `0 Error(s)`, `0 Warning(s)`.
- Pure classes compile into `tests/PayCore.Tests` through `<Compile Include="../../X.cs" />`: no `UnityEngine` reference in them.
- Bump `Plugin.LobbyVersion` once for the build that ships this (the next free `0.12.2-dtail.N`).
- Keep the native Unity UI; notices go through `CoopNotice.Show`.
- Push only to the fork's `origin`, branch `feature/coop-phases`; no merge to main without approval.
- Packaging: framework unchanged, replace only the two mod DLLs, update README-dtail.txt, verify extracted hashes, new scratch folder per splice run.
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

- Two guests press the same button within the round trip: the authority serves one, rejects the other ("Someone is using this"); the loser must end in the authority's state, not toggled twice. (Task 1: `ConcurrentRejectRollsBack`; Task 2 wiring applies `IS` after a rollback.)
- The authority leaves the area while a prediction is open: it rolls back, then the new authority's push applies. (Task 1: `AuthorityChangeRollsBackAll`.)
- `IS` arrives before `IOK` (the push and the ack race on the wire): the prediction is settled once, by the state. (Task 1: `StateBeforeOkSettlesOnce`.)
- A press while the game is saving: not predicted, falls back to waiting. (Task 2: `Predictable` returns false when `SaveData.Busy`; checked in the in-game list.)
- A rejected press on a button that auto-unpresses (`AutoUnpressOf > 0`): the rollback must not fight the button's own unpress timer. Rollback applies the snapshot only if the target is still in the predicted state. (Task 1: `RollbackSkippedWhenAlreadyChanged`.)

---

### Task 1: PredictionBook (pure settlement rules)

**Files:**
- Create: `PredictionBook.cs`
- Modify: `tests/PayCore.Tests/PayCore.Tests.csproj` (add `<Compile Include="../../PredictionBook.cs" />`)
- Create: `tests/PayCore.Tests/PredictionBookTests.cs`
- Modify: `tests/PayCore.Tests/Program.cs` (add `Run("PredictionBookTests", PredictionBookTests.Run);`)

**Interfaces:**
- Produces:
  - `internal enum PredictionOutcome { None, Confirmed, Corrected, RolledBack }`
  - `internal sealed class PredictionBook` with:
    - `public const float OkGrace = 3f; public const float Timeout = 10f;`
    - `bool Open(string key, string snapshot, string predicted, float now)`: false if `key` already open.
    - `bool IsOpen(string key)`
    - `PredictionOutcome OnOk(string key, float now)`: marks acked; returns `None` (settles later in `Tick`).
    - `PredictionOutcome OnState(string key)`: `Corrected` if open, else `None`; closes it.
    - `PredictionOutcome OnReject(string key, out string snapshot)`: `RolledBack` and the snapshot if open.
    - `List<Settled> Tick(float now)`: acked and older than `OkGrace` since the ack → `Confirmed`; not acked and older than `Timeout` → `RolledBack`.
    - `List<Settled> RollBackAll()`: every open one → `RolledBack`; used on authority change.
    - `void Clear()`: drops all without outcomes (scene change).
    - `static bool ShouldRestore(string currentState, string predicted)`: true only if `currentState == predicted`.
  - `internal sealed class Settled { public string Key; public string Snapshot; public PredictionOutcome Outcome; }`

- [ ] **Step 1: Write the failing tests** in `PredictionBookTests.Run()` (style of `LightDamperTests`):

```csharp
PredictionBook b = new PredictionBook();
Assert(b.Open("k", "s0", "s1", 0f), "first open refused");
Assert(!b.Open("k", "s0", "s1", 0.1f), "second open on the same key accepted");
// OkThenQuietConfirms
b.OnOk("k", 0.2f);
Assert(b.Tick(3.1f).Count == 0, "confirmed before the grace ran out");
List<Settled> c = b.Tick(3.3f);
Assert(c.Count == 1 && c[0].Outcome == PredictionOutcome.Confirmed && !b.IsOpen("k"), "ok + quiet did not confirm");
// StateBeforeOkSettlesOnce
b.Open("a", "s0", "s1", 0f);
Assert(b.OnState("a") == PredictionOutcome.Corrected, "state did not correct");
b.OnOk("a", 0.1f);
Assert(b.Tick(10f).Count == 0, "a corrected prediction settled twice");
// ConcurrentRejectRollsBack
string snap;
b.Open("r", "s0", "s1", 0f);
Assert(b.OnReject("r", out snap) == PredictionOutcome.RolledBack && snap == "s0", "reject did not roll back to the snapshot");
// NoAnswerTimesOut
b.Open("t", "s0", "s1", 0f);
Assert(b.Tick(9.9f).Count == 0, "timed out early");
List<Settled> t = b.Tick(10.1f);
Assert(t.Count == 1 && t[0].Outcome == PredictionOutcome.RolledBack && t[0].Snapshot == "s0", "silence did not roll back");
// AuthorityChangeRollsBackAll
b.Open("x", "a0", "a1", 0f); b.Open("y", "b0", "b1", 0f);
Assert(b.RollBackAll().Count == 2 && !b.IsOpen("x") && !b.IsOpen("y"), "authority change left predictions open");
// RollbackSkippedWhenAlreadyChanged
Assert(PredictionBook.ShouldRestore("s1", "s1") && !PredictionBook.ShouldRestore("s2", "s1"), "restore rule wrong");
// Clear
b.Open("z", "s0", "s1", 0f); b.Clear();
Assert(!b.IsOpen("z") && b.Tick(100f).Count == 0, "clear kept predictions");
```

- [ ] **Step 2: Run, expect a build failure** (`PredictionBook` not defined): `dotnet run --project tests/PayCore.Tests`

- [ ] **Step 3: Implement `PredictionBook`** in `PredictionBook.cs`: a `Dictionary<string, Entry>` with `Snapshot`, `Predicted`, `OpenedAt`, `AckedAt` (-1 when not acked).

- [ ] **Step 4: Run the tests:** `dotnet run --project tests/PayCore.Tests`. Expected: `ALL PASS`.

- [ ] **Step 5: Commit** `PredictionBook.cs`, the test file, the csproj and Program.cs: "PredictionBook: settlement rules for predicted presses".

### Task 2: Predict guest presses in InteractableSync

**Files:**
- Create: `InteractableSync.Predict.cs` (partial of `InteractableSync`)
- Modify: `InteractableSync.cs` (`InteractPrefix`, `Handle` for `IOK`/`IREJ`/`IS`, `Tick`, `OnSceneChanged`)
- Modify: `FreeRoam.cs` (next to `LiquidSync.AuthorityChanged();`, call `InteractableSync.AuthorityChanged();`)
- Modify: `tests/GameChecks/GameChecks.cs`

**Interfaces:**
- Consumes: `PredictionBook`, `Settled`, `PredictionOutcome` (Task 1); existing `Capture(Interactable, string)`, `Apply(Interactable, string, string)`, `Find(string)`, `Key(Interactable)`, `Of(Interactable, string[])`, `GuestReason`, `LocalOnly`, `reentry`.
- Produces:
  - `private static readonly string[] Predicted = { "Button", "Lantern" };`
  - `private static readonly PredictionBook predictions = new PredictionBook();`
  - `private static bool Predictable(Interactable target)`: `Of(target, Predicted)` and not `SaveData.Busy` and not `SaveController.Loading`.
  - `private static bool PredictPress(Interactable target, string key)`: snapshot, run `target.Interact()` under `reentry++`, capture the predicted state, `predictions.Open(...)`, send `IREQ` as today; returns false so the original call stops (the press already ran).
  - `internal static void AuthorityChanged()`: `RollBack(predictions.RollBackAll())`.
  - `private static void RollBack(List<Settled> done)`: for each, `Find(key)`; if `PredictionBook.ShouldRestore(Capture(target, key), predicted)` then `Apply(target, key, snapshot)`; one notice per batch.

- [ ] **Step 1: Add GameChecks** that `Button` and `Lantern` exist and derive from `Interactable`, with the assertion texts `"Button is still an Interactable"` and `"Lantern is still an Interactable"`.

- [ ] **Step 2: Run GameChecks, expect PASS for the new lines:** `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/GameChecks/run.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Obenseuer'`.

- [ ] **Step 3: Wire the press.** In `InteractPrefix`, right after `string unsafeWhy = GuestReason(target)` returns null and before the `pendingKey` checks: `if (Predictable(target)) return PredictPress(target, key);`. A key with `predictions.IsOpen(key)` returns false (ignored), like `pendingKey`.

- [ ] **Step 4: Wire the answers.** In `Handle`: `IOK` → `predictions.OnOk(key, now)`; `IREJ` → if `OnReject` gives `RolledBack`, `RollBack` it and show the reason as today; `IS` → after today's `Receive`, `predictions.OnState(key)`. In `Tick`: `RollBack` the rolled-back entries of `predictions.Tick(now)` with the notice "The host did not answer, the press was undone". In `OnSceneChanged` and `Reset`: `predictions.Clear()`.

- [ ] **Step 5: Log every outcome** once per press: `coop: predicted press on <key>: <Outcome>` (Debug for `Confirmed`/`Corrected`, Info for `RolledBack`).

- [ ] **Step 6: Build both loaders** (Global Constraints). Expected: `0 Error(s)`, `0 Warning(s)` twice. Run PayCore (`ALL PASS`), splice (`ALL PASS`, new TMPDIR), GameChecks (no FAIL).

- [ ] **Step 7: Commit** "Predict guest presses on buttons and lanterns".

### Task 3: Ship and test in game

**Files:**
- Modify: `Plugin.cs` (`LobbyVersion`), README-dtail.txt via the next `packNN.py`

- [ ] **Step 1: Bump the version, package, verify the zip** (9 files, framework unchanged, both DLLs fresh with the new version).
- [ ] **Step 2: Push** to `origin feature/coop-phases`; send the zip.
- [ ] **Step 3: In-game checklist for the user** (guest, not the area authority):
  - A button in the tenement reacts at once; the host sees it within about a second.
  - A lantern turns on at once; both players see it on.
  - Both players press the same button together: both end in the same state.
  - The host leaves the area while you press: the button ends in the new authority's state.
  - The log shows `predicted press on ...: Confirmed` or `Corrected`, never a stuck one.
