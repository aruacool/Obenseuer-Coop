# Plant picking for guests Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans.

**Goal:** guests pick fruit, harvest and pull up plants through the area authority.
**Architecture:** pure PlantWire (messages, tested) + PlantPick (Harmony hooks, serving, state push).
**Tech Stack:** BepInEx 5/6, HarmonyX, C# 5, net472. **Spec:** docs/superpowers/specs/2026-12-05-plant-picking-design.md

## Global Constraints
- C# 5 / net472, TreatWarningsAsErrors; ASCII only in new files.
- Channel "plant"; blob mod id "coop.plant".
- Give request ids come from Harvest's counter (no overlapping IGIVE ids).

## Review Focus
- A pick request for a fruit that is not ripe on the authority: nothing given, guest told.
- Two guests picking the same fruit: only the first gets it.
- Bed open by someone: refused, no local change on the asker.
- Messages with bad fields ('|' in key, huge index, NaN skill): dropped.
- Authority's own picks while nobody else is in the area: no sends.

### Task 1: PlantWire (pure) + tests
Files: PlantWire.cs, tests/PayCore.Tests (csproj include, Program.cs tests).
Produces: PlantWire.Channel, ModId, Pick(area,key,index,skill,effect), No(area,key,reason),
Gone(area,key), BlobName(area,key), TryBlobName(name,out area,out key), TryParse(text,out PlantMsg),
ReasonText(reason). PlantMsg {Kind, Area, Key, Index, Skill, Effect, Reason}.
Tests: PlantWire_RoundTrips, PlantWire_RejectsBad. RED, then GREEN; commit.

### Task 2: PlantPick hooks + guard + plugin wiring
Files: PlantPick.cs, Harvest.cs (NextGiveId), InteractableGuard.cs (grow, GrowItem → handled), Plugin.cs.
Hooks: GrowItem.Interact, grow.Harvest() prefix/postfix; InteractObjects.IsWithinUseDistance,
Inventory.InventoryIsNotFull (3), ItemOperations.AddItems(Item,...), PlayerStats.GetSkillWithEffects
prefixes while serving; grow.RemoveWithAnimation prefix marks removal. Build both loaders; commit.

### Task 3: Release dtail.13
LobbyVersion, README-dtail "New in dtail.13", package, combined zip, push.
