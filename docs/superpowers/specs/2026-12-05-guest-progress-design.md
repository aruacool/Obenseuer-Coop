# Guests keep their bags and the rest on rejoin (dtail.12)

## Intent
A guest who rejoins the same host save keeps their own progress. Each host save has its own guest
characters (user, 2026-12-05); carrying a guest across host saves is a non-goal.

## What exists
Each guest has a saved record (GuestProfile) on the host's save: Inventory, Money, PlayerStats,
PlayerIdentity, PlayerHandItems, Crime, notes, the head/face/watch/character slots, the drunk and mushroom
effects and the tutorial. On join, GuestSplice removes those entries from the host's Globals and puts the
guest's own in. Everything else in Globals is the host's copy.

## Approaches
- **Extend the guest record (chosen).** Add the missing global entries to the record. Reuses the tested
  capture, store, mirror and splice path.
- A separate per-guest store on a new channel: a second path for the same job, no gain.
- Live per-guest controllers on the host: far bigger, nothing needs it.

## Design (approved by the user)
Added to the guest record:
- **Start empty for a new guest:** Backpack, Rucksack, CoolerBag (bag contents), Relationships,
  MailSystem, Invoices, LegalServices.
- **Start as the host's copy, then the guest's own:** MapController (discovered map) and
  PlayerSubscriptionsController (payments such as unemployment benefits). These are removed from the host's
  Globals only when the guest's record holds them.

Guests whose record predates dtail.12 start with empty bags, no relationships, mail, bills or debt, and
the host's map and payments, once.

The capture includes inactive objects, so a bag that is not worn is still saved, and a stored entry never
goes missing from a later capture.

## Checks
- G1: a record holding the new entries is accepted (IsProfile).
- G2: the remove set for a record without MapController/PlayerSubscriptionsController keeps the host's copy;
  with them, the host's copy is replaced.
- G3: bags, relationships, mail, bills and debt are always removed from the host's copy.
- G4 (in game): a guest fills their backpack, leaves, rejoins: the contents are back, and the host's
  backpack contents never show for the guest.

## Risks
- A guest's own parcels go into the parcel lockers of the host's area locally (ParcelLocker reads the
  guest's MailSystem). The host's parcels still show in the lockers the guest loads from the host's level;
  that was already true and is out of scope.
- Payments seeded from the host include any plan the host pays (for example a phone plan), not only
  unemployment benefits. Ruling: accepted; the game has no separate "new game" subscription list to copy.
