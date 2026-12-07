# Shared tenement: proposed design

## Goal

Players share the host's tenement. Guests can start renovations and manage tenants, and all players see the current upgrades and their progress. The player starting a renovation pays its costs from their own money and inventory. Rent is divided among the host and guests online when the game pays it.

## Approaches

1. **Host-controlled state (selected):** guests request changes; the host validates and applies them, then distributes the resulting state. This gives simultaneous changes one decision point and makes the host's save the source of truth.
2. **Independent copies:** every player applies changes and the mod reconciles them. This makes conflicts, reconnects, and duplicated payments harder to resolve.

## Behavior

- The host's saved tenement, apartments, tenants, renovation progress, and completed upgrades are authoritative. A guest receives the current state on joining and after changes; visual objects refresh when an affected area is loaded. The design must cover changes made while a player is in another area and when they return.
- A guest asks the host to start an available renovation or perform a tenant-management action. The host checks current eligibility and serializes conflicting actions. A stale or invalid request is refused with a reason, and the guest sees refreshed state.
- Renovation costs come from the requesting player's wallet and inventory. The implementation must coordinate payment and the host's acceptance so a rejected or repeated request does not charge twice or grant a free renovation. Disconnects and timeouts must have a recoverable outcome; if a safe outcome cannot be established, refuse the action and preserve evidence in the log.
- Rent is divided among the host and connected players at the time of each payment. Use the game's currency precision, distribute any remainder deterministically, and ensure shares sum to the original payment. A recipient's share must be applied at most once and survive temporary loading or disconnection where possible; never silently duplicate rent. Offline players receive no share of subsequent payments.
- Changes to the guest's personal save must remain separate from the host's tenement state. Existing solo play and the guest's own money and inventory must remain intact.

## Safety and implementation boundaries

- Inspect the game's actual tenant, renovation, save, payment and visual-refresh methods before selecting hooks. Use existing network and save patterns where suitable; reject unsupported or unsafe actions with a clear message rather than guessing.
- Preserve the existing area-authority rules for physical world objects. Host ownership of global tenement data does not imply that the host has the active scene loaded.
- Keep both BepInEx 5 and 6 builds compatible, and preserve existing game behavior outside co-op.

## Verification

- Automated checks for request validation, conflicting and repeated requests, cost/refund handling, split rounding, duplicate delivery, and state serialization, where these can be isolated from Unity.
- Build and run the repository's existing checks for both BepInEx versions.
- In-game multiplayer checks remain necessary: host and guest each start a renovation; both see its progress and completed appearance, including after leaving and re-entering; guests manage tenants; simultaneous requests do not double-charge; rent splits correctly with players joining and leaving; reconnect and host reload retain the correct state. Test with both BepInEx versions.

## Implementation investigation

The exact game entry points, supported tenant operations, visual refresh and durable payment mechanism must be established from the installed game and existing mod before implementation. If those findings make the promised behavior unsafe or infeasible, revise this design before proceeding.

## As built (dtail.16, 2026-12-07)

The user chose "wire everything first" (one release with state, tenants, renovations and rent).

- State: host snapshots (TenementState/TenementWire), applied through the controller's own
  OnLoadingGamePrimary; the host also sends timer values every 10 s.
- Tenants: TenantActions (guest asks, host validates and runs the game's own tenant methods).
- Renovations: RenovationGuestFlow / RenovationHostFlow / RenovationSync on channel "renovation".
  Reserve -> guest charges its own wallet and items -> paid profile stored by the host (receipt) ->
  host re-quotes and applies with ignoreUpgradePricesAndItems -> final at the host's next save.
  The host settles on its own tick: a guest who left with a reservation (its newest stored
  profile decides paid or cancelled), a paid transaction whose apply was blocked for a moment, and an
  execution from before a reload (the loaded world decides confirm or run again; RenovationLedger.Retry).
  The host's own renovation presses wait while a guest's transaction is open.
- Rent: RentSync splits the two rent credits of UpdateRentPayment (OC whole, RM tenths, the host keeps
  the exact leftover). Shares go out after a host save contains them; guests acknowledge after their
  profile with the receipt is stored. After loading an older save, payment times already shared once
  stay with the host (journal watermark) instead of pausing sharing.

## Known limits (not tested in game yet)

- An apply that throws inside the game's code is left unresolved on purpose (logged, never retried).
- A paid renovation whose quote never matches again (the upgrade became unavailable) waits; there is no refund path.
- Rent sharing stays paused for a world whose journal is marked uncertain (a save started during a rent payment);
  deleting coop/rent-host-<world>.json clears it.
