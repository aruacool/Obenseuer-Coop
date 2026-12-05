# Workstation upgrades for guests (dtail.14) — short design

Approved by the user in chat on 2026-12-05 ("Approve, build it"). Batch 2 of the machine-check fixes.

- **Why:** guests were refused ("Not shared in co-op yet") when pressing a workstation upgrade.
- **What the game does:** CraftingUpgrade.Interact only flips `Active` (unless `Passive`, where it just flashes
  the use text). Links to nearby stations are worked out locally (TryToConnect by distance); OnLoadingGame
  re-reads `Active`, fires OnTurnON/OFF and refreshes the links.
- **Approaches:** (1, chosen) add CraftingUpgrade to InteractableSync's Allow and Stateful lists: the guest asks,
  the authority presses it, the saved state goes to the area and is applied like a save load. (2) a dedicated
  sync: rejected, it would duplicate InteractableSync.
- **Passive upgrades:** pressed locally on the guest (no request); nothing changes.
- **Guard:** CraftingUpgrade moves from shared to handled (InteractableSync).
- **Non-goals:** none beyond the toggle; guest crafting already runs on the host, so upgrades count for it.
- **Testing:** list/config change only; verified by both builds and a reflection check that CraftingUpgrade
  declares Interact and is a SavableScript. No new pure logic to unit-test (ruling).
