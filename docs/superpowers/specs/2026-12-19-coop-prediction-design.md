# Co-op prediction: instant presses, live area copies and instant travel

Date: 2026-12-19. Branch: `feature/coop-phases`. Status: design for review.

## Problem

A guest waits on another machine for two common actions:

- **Presses.** A guest that is not the area's authority sends `IREQ` and waits for `IOK`/`IS` from the authority
  (`InteractableSync.InteractPrefix`), showing "Waiting for the host...". One network round trip per press, more
  when the authority is busy.
- **Travel.** `FreeRoam.GuestDoor` sends `GOTO`; the host (`FreeRoam.ShipTrips`) waits for the guest's profile, may ask
  a holding guest for its live copy (`SCENEREQ`), makes a fresh save (`TripSaveWait`), then ships a 2-6 MB ticket.
  Measured in the 12-19 logs: 3-6 s from the door to the ticket, then 3-5 s of the actual scene load. Only the
  first part is waiting on the host; the load itself is as long as in single player.

## Principle

The authority (or host) stays the only source of truth. A prediction is a local act that is always followed by
exactly one of: **confirmed** (the authority agreed), **corrected** (the authority's state replaces it), or
**rolled back** (the local snapshot is restored). Nothing predicted is ever left unsettled. Where a mistake could not
be undone cleanly, there is no prediction.

## Part A: predicted presses

**Predictable:** a press by a guest that is not the area authority, on an `Interactable` of type `Button` or `Lantern`
that passes the existing guest checks (`InteractableSyncGuard.GuestReason` returns null, not `LocalOnly`, has a key).

**Not predictable** (unchanged, still wait): `InteractableRelay` (fires outputs such as elevators, doors and sounds that
cannot be snapshotted), panels (`Keypad`, `SelectionButton`, `EditableSign`), `BreakableLock` (uses up an item),
`CraftingUpgrade`, `TrackTrainInteractableCoupler`, talk errands, and any press while `SaveData.Busy`.

**Flow:**

1. The guest presses. The mod takes a snapshot of the target's saved state (the same `Capture` used for pushes).
2. The press runs locally at once (no "Waiting for the host..."). `IREQ` is sent as today.
3. The authority runs the press as today and pushes the resulting state (`IS`) one second later.
4. Settlement, first that applies wins:
   - `IS` for that key: the authority's state is applied (today's `Receive`), and the prediction is **corrected**
     (usually a no-op because it matches).
   - `IOK` and no `IS` within 3 s: **confirmed**, the snapshot is dropped.
   - `IREJ`: **rolled back** to the snapshot; the reason is shown as today.
   - No answer within 10 s: **rolled back**; notice "The host did not answer, the press was undone".
   - The area authority changes, or the scene changes: every open prediction in that scene is **rolled back** (scene
     change: dropped, the objects are gone). The new authority's handover pushes then apply.
5. A second press on a key with an open prediction is ignored (as `pendingKey` does today).

**Authority side:** unchanged.

## Part B: live area copies, and instant travel

Replaces the 12-19 "predicted travel to an empty area" design. Research: `2026-12-20-save-record-inventory.md`.

**Idea.** Every player keeps a copy of every area's save file. Whoever runs an area (its authority) sends each saved
object's record whenever it changes. Every other player patches their copy, so it's current before anyone walks in.
A check against the authority catches anything that missed its message, before the load where possible and right
after it otherwise.

**Records, not files.** An area file is a list of per-object records keyed by GUID (see the inventory). The unit of
sync is one record: `(area, GUID, canonical hash, JSON)`. The canonical form renumbers `$id`/`$ref` from 1 in order
of appearance and copies in any object the record refers to outside itself, so the same object hashes the same in a
live capture and in the game's own file.

**Capture (the authority).** A record sweep over the loaded area's saved objects, capturing with the game's own save
code (the right save step per class, per the inventory) inside a per-frame time budget:

- **Touched:** objects an existing sync just changed, or a player just used, are captured within a second.
- **Hot:** classes that change on their own (trains, fuel tanks, crafting, growing, liquid tanks, storages with
  spawn timers) are swept every few seconds.
- **Cold:** everything else, in a slow background pass.

A changed hash sends the record. Fields that only advance with time (measured first, see below) don't count as a
change. On scene exit the authority sends anything still pending.

**Keep (everyone, the host too).** Records are queued per area and patched into the player's copy in batches on a
background thread. That copy is `<GuestSession.Folder>/coop/areas/<area>.tnmt` on a guest, and the stored copy that
`FreeRoamStore.NewestScene` picks on the host. Patching reuses the `GuestSplice`/`SpliceIds` id handling: new ids go
above the file's highest, and records that point into a replaced record get their own copy first. Each copy keeps a
manifest (GUID to hash) and 64 bucket digests. Batches carry the sender and a sequence number. A gap marks the area
for a full check.

**Check.** `RECSUM` sends an area's 64 bucket digests. The other side answers with the GUID-to-hash lists of the
buckets that differ, and the asker fetches the records it lacks. It runs:

1. in the background after joining, one area at a time, against the host's copies;
2. at a door, behind the fade, against the area's authority (or the host's copy if the area is empty), so the copy
   is patched **before** the load;
3. right after a load into an area someone else runs, against that authority's live records. Corrections go through
   the existing live syncs, or `SaveData.ApplyByGuid` for an allow-list of classes checked one by one. Other classes
   are fixed in the file and come right on the next load. Every correction is counted and logged.

**World file.** World-file records follow the same path with the host as their authority, except each player's own
records (`GuestSplice.RemoveGuids` and `SeedGuids`), which are never mirrored.

**Instant travel.**

- **Empty area:** the guest claims it at the door (`CLAIM`, answered `CLAIMOK`/`CLAIMNO` by the host as the judge),
  runs check 2 during the fade, and loads its own copy with the game's own save-then-load sequence. If the claim fails
  or the host doesn't answer within 2 s, it falls back to `GOTO` and the ticket, already faded.
- **Occupied area:** the same, except the authority stays where it is, and check 3 runs after the load. It sits behind
  its own config switch, off until the logs show check 3 rarely corrects anything.

**Measure first.** Before any of this is built, a census build logs per class: record count, capture cost, bytes,
how often records change with nobody near, and which fields change. Its numbers set the sweep budget, the hot list
and the time-advancing fields.

**Safety rails.**

- Every patch is written atomically (`.tmp` and a move). A copy that fails to parse is deleted and refetched.
- The ticket path stays as the fallback for every trip.
- `Travel/LiveCopies`, `Travel/InstantEmpty` and `Travel/InstantOccupied` switch each layer off without a build.

## Order and risk

1. Part A (presses) ships on its own version.
2. Census build. Play one evening, then read the numbers.
3. Live copies and the checks, without any travel change. Check 3 also fixes drift after ordinary ticket loads, so
   it's useful on its own and proves the copies are right.
4. Instant travel into empty areas.
5. Instant travel into occupied areas, once the correction counts from step 3 are near zero.
