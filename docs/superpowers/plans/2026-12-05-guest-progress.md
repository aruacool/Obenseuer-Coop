# Guest progress Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: superpowers:executing-plans.

**Goal:** guests keep bags, relationships, map, mail, bills, payments and debt on rejoin.
**Architecture:** extend GuestSplice's player-entry sets; GuestProfile captures inactive objects.
**Spec:** docs/superpowers/specs/2026-12-05-guest-progress-design.md

## Global Constraints
- C# 5, net472, TreatWarningsAsErrors; BepInEx 5 and 6 builds; lobby version 0.12.2-dtail.12.

### Task 1: entry sets and splice (G1–G3)
Files: GuestSplice.cs, GuestWorld.Splice.cs, tests/SpliceHarness/Harness.cs
- Produces: `GuestSplice.SeedGuids` (string[]), `GuestSplice.PlayerSet()` (every guid a record may hold),
  `GuestSplice.RemoveSetFor(byte[] profile)` (RemoveGuids plus the seed guids the profile holds).
- RED: harness checks G1–G3 via reflection; run tests/SpliceHarness/run.sh → FAIL (method missing).
- GREEN: add the guids; IsProfile/Guids-checks use PlayerSet; GuestWorld.Splice uses RemoveSetFor(profile).

### Task 2: capture inactive objects
Files: GuestProfile.cs — PlayerObjects scans with FindObjectsInactive.Include and PlayerSet(); an active
object wins over an inactive one with the same guid. Build 0 errors.

### Task 3: ship dtail.12
LobbyVersion, readme, package, combined zip, push feature/guest-progress, memory.
