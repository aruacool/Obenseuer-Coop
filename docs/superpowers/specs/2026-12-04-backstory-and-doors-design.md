# Fresh guests get backstory addictions; doors into the host's area — design

Date: 2026-12-04 · Base: 0.12.2-dtail.2 · Size: small change · Asked for in chat

## Backstory addictions

**Why.** A guest who joins on a fresh character (the host has no profile for them) starts with no addictions: the player's data is removed from the host's world, and the game's defaults are zero. A new game gives addictions through its backstory questions.

**Scope (the user's call).** Addictions only. No money, items, people (like the crazy neighbour) or furniture: people and furniture are host world state and could break things for the others.

**Approaches.** (a) Roll a random backstory from the game's own questions **(picked)**. (b) Show the real backstory screen to the guest: it also hands out people, furniture and quest items, which change the host's world. (c) Plain random addictions with made-up numbers: they drift from the game's balance.

**Design.**
1. `GuestWorld.Place` marks a fresh character when the ticket carries no profile (`GuestBackstory.MarkFresh`).
2. After the first spawn, `GuestBackstory.ApplyIfDue` reads every `StartSelection` loaded in memory, walks from each question no answer leads to, and picks a random answer each time (`Backstory.Roll`, the same arithmetic as `StartSelection.Selection.AddStats`). Removable answers give nothing when the host's "Starting Addictions" difficulty is off. Totals are clamped to 0..100.
3. If the questions aren't loaded on the guest's machine, the fallback is one random addiction at 40 (none when "Starting Addictions" is off). The log says which path was used.
4. The guest gets a notice ("Your backstory: smoking 30 addiction"), and the profile is sent to the host at once, so a rejoin keeps it and never rolls again.

## Doors into the host's area

Leaving the O Market for the tenement the host stood in put the guest next to the host. Every trip into the host's own area was sent as "follow the host" and ignored the door. Now a trip through a door uses the door's entry (`TripRoute.ByEntry`); only a trip with no door follows the host.

## In-game checks

- B1 A friend joins a world where the host has no profile for them (a new host world, or a new player): they see the backstory notice, and the log line `coop: backstory:` says how many questions were found or that the fallback was used.
- B2 They leave and rejoin: same addictions, no second notice.
- B3 With "Starting Addictions" off in the host's difficulty: no fixed addictions from removable answers.
- D1 Host stands in the tenement, guest leaves the O Market: the guest comes out at the market door.
