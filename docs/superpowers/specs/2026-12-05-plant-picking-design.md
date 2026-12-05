# Plant picking for guests (dtail.13) — design

Approved by the user in chat on 2026-12-05 ("Approve, build it").

## Why
Guests can plant and run grow beds but are refused ("Not shared in co-op yet") when they pick
by hand: one ripe fruit off a plant (GrowItem), or the whole plant (grow.Harvest: a full-grown
harvest, or holding the key to pull it up). First batch of the machine-check fixes.

## Goals
- Guests pick fruit, harvest full plants and pull plants up, in grow beds and on plants that
  grow on their own (pots, wild plants), and everyone in the area sees the result.
- The host's (or free-roam authority's) own picks now also show for the others in the area.
- No duplicates: two players can never get the same fruit.

## Non-goals
- Planting into spots that are not in a grow bed. The grow bed station already works.
- Skill gain: the game raises farming skill only when planting (Growing.StartGrow), not on
  picking, so picking gives none for anyone.

## Approaches
1. **Area authority picks (chosen).** The guest sends "pick this"; the authority's game runs the
   game's own pick with the items redirected to the guest (IGIVE, like mining in Harvest.cs) and
   the guest's skill used for quality; the authority then sends the plant's new state to the area.
   One copy decides, so no duplicates. Cost: items arrive one round trip later.
2. Guest picks on its own copy, tells the authority afterwards. Rejected: two players picking the
   same fruit at once both get it.

## Design
- Plant key = the plant's save GUID (every saved plant has one: "<spot>_plant" in beds, own GUID
  otherwise). Fruit = index in grow.visibleGrownItems; -1 = the whole plant.
- Guest, before sending: in reach, the fruit is ripe on its copy (otherwise the game's own no-op
  runs), and its own inventory has room (otherwise the game's "no room" warning, nothing sent).
  One request per fruit in flight.
- If the plant's bed is open by this guest, the guest picks locally (its bed copy is pushed back on
  close, as today).
- Authority: refuses when the plant is gone, or its bed is open by someone ("Someone is using that
  grow bed"). Otherwise runs the game's pick with reach and inventory checks bypassed, items sent to
  the guest, the guest's skill-with-effects used. If nothing was given, the guest is told it was
  not ready.
- After any pick on the authority (served or its own): plants in a grow bed → the existing station
  push (CraftHost.PushAll); other plants → their save data as a blob, or "gone" when the plant was
  removed (receivers play the game's removal).
- Full inventory on the guest when the items land: the existing IGIVE path hands the rest back to
  the world.
- Wild plants owned by an NPC: the stolen-item marking is not carried to the guest (IGIVE has no
  owner). Builder's call; noted in the ledger.
