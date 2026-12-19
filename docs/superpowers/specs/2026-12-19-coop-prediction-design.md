# Co-op prediction: instant presses and instant travel to empty areas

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

## Part B: predicted travel to an empty area

**When:** a guest takes a door to scene S and all of these hold:
nobody is in S (no peer and not the host, by `Session.AreaOf`); the guest's scene cache holds S; the host's announced
hash for S equals the cached file's hash; the guest is not following, voting or mid-trip; fewer than 5 local trips in a
row and less than 10 minutes since the last full ticket. Otherwise the ticket path is used, unchanged.

**Host scene table.** The host keeps, per scene, the SHA-256 (first 16 hex chars) of the file `FreeRoam.NewestScene`
would ship now. It is recomputed when a guest's copy is stored (`FreeRoamStore`) and after each host save, and sent as
`SCN|scene=hash,...` (changed entries only) to every guest; the full table goes to a guest when it joins.

**Guest scene cache.** `<GuestSession.Folder>/coop/scenes/<scene>.scene` (at most 40 files, oldest dropped). It is filled from
every ticket's scene file and every copy the guest ships to the host (`FreeRoam.ShipMine`). The hash is computed on
write and checked again on read; a mismatch deletes the file.

**Prefetch.** When the table says the host's hash differs from the cached one for an empty scene, the guest asks for
it in the background (`SCNGET|scene`, one at a time, only while it is not travelling). The host answers with a
background blob, respecting `BlobBudget.Room`.

**Claim, hidden behind the fade.** At the door, the guest sends `CLAIM|S|entry|hash` and starts the loading fade at
once. The host is the judge (`HolderOf`, presence, current hash): it answers `CLAIMOK|S` and records the guest as the
area's holder, or `CLAIMNO|S|reason`. The guest only starts the load on `CLAIMOK`. On `CLAIMNO` or no answer within 2 s it
sends the normal `GOTO` and continues exactly as today, already faded. So a wrong prediction costs at most 2 s, and
two players can never both be granted the same empty area.

**Local load.** The guest saves its own game into its slot (its globals are kept current by the live syncs), retargets
the globals to S and the entry (`FreeRoamStore.Retarget`), writes the cached scene file into the slot, and runs the
existing load routine without a ticket. On arrival it is S's authority, as after a ticket.

**Not in scope:** predicted travel into an area someone is in. That area's live state lives on another machine and
not all of it is synced, so a local copy could be wrong in ways nothing corrects. It keeps the ticket path.

## Order and risk

Part A ships first, on its own version. Part B ships after Part A is confirmed in game, behind a config switch
`PredictTravel` (default on, off falls back fully to the ticket path) so a bad night can be fixed without a build.
