# Placing full pieces without the host — design (target 0.12.2-dtail.17)

## Why
A piece with contents in the shared stash (a shelf with items, a fridge, a tank) is the host's real hidden object, so
until dtail.16 only the host's game could place it, and only while the host was in that area. The user wants every
guest in an area to be able to place one while the host is elsewhere (decided 2026-12-09).

## How it works
- Every guest who places a stored entry sends `SPLACE` to the host, as before. The holder of an area, who places with
  the game's own Place, now does the same instead of being refused.
- **Host in that area:** places its own hidden object, unchanged.
- **Host elsewhere:** the host finds who runs the guest's area (`FreeRoam.AuthorityOf`), marks the entry as lent,
  packs the hidden object's saved state (`StashStore.Capture`) and sends it with the chosen spot as a blob
  `stash.lend.<id>` (`LendWire`). The holder places a fresh piece with the framework's `Building.Place` (so base sync
  shows it to everyone), loads the contents into it (`StashStore.Load`) and answers `SLENT|id|ok|reason`.
- On yes the host removes the entry and destroys its hidden object, then answers the requester `SACK`. On no the piece
  stays in the stash and the requester gets the reason. If the content load fails, the holder takes the piece back out.
- The host gives up after 20 s ("did not answer"); a yes that arrives later still removes the entry, so the piece is
  never both placed and in the stash. The guest's own wait went from 10 s to 25 s.
- While lent, nobody else (the host included) can place that entry.

## Known limits
- If the holder drops after placing but before its answer reaches the host, and the late answer never comes, the piece
  is both placed and in the stash (a duplicate, no items lost).
- If nobody holds the area for a moment (it is changing hands), the guest is told to try again.

## In-game checks
- P1: Host in another area, guest A holds the area. A places a full shelf from the stash: it appears for everyone with
  its items, and it is gone from everyone's stash menu.
- P2: Same, but guest B (not the holder) places it.
- P3: Two guests place the same full piece at once: one gets "someone is placing that piece right now".
- P4: After P1, the host saves and reloads: the shelf is placed once, with its items, and not in the stash.
