# Guest bottle recycler, respawning loot, currency exchange and /pay — design

Date: 2026-12-04 · Base: Obenseuer-Coop 0.12.2 on game 0.5.19 · Size: small change

## Why

When you play as a guest on the host's map, two everyday things don't work:

1. **The bottle recycler** shows "Shops are not in co-op yet". The mod blocks it for guests on purpose (`GuestGateHooks.cs:32`), because no one built co-op support for it.
2. **Respawning world loot** (floor items, and coins, that the game puts back after a while) shows "Not in co-op yet". The guest asks the host for it, and the host refuses respawning loot (`ItemHost.cs:279`, coins at `ItemHost.cs:338`). The guest's own "pick it up yourself" check (`ItemGuest.cs:232`) only runs when the item has no fixed ID, and scene-placed loot always has one.

On a separate map, both already work for a guest, because there the guest's game runs everything itself.

## Goals

- A guest can use the bottle recycler anywhere in the host's world and keeps the money.
- A guest can pick up respawning floor loot and coins on the host's map.
- Everything a guest earns ends up in the profile the host saves for them, so it's still there after a rejoin.

- Players can send each other money with a chat command (added 2026-12-04).
- A guest can convert between OC and RM at the bank on their own, like the recycler (added 2026-12-04, before shops).

## Non-goals

- Market stalls, NPC trades, ticket machines and pay points. They stay blocked for now (next window, maybe).
- Bank accounts, deposits, withdrawals and loans for guests. An account lives in the bank object in the host's world (`Bank.accountData`), not in the guest's profile, so a guest's account would be lost on leave. These stay blocked.
- Any change to how the host plays.

## Anti-goals

- A guest losing bottles or money: bottles taken but never paid, or credit lost on leave.
- Breaking the existing host-run sync of normal (non-respawning) floor items, dropped items and coins.

## Approaches considered

| | Per-player **(picked)** | Host-shared |
|---|---|---|
| Recycler | Guests run their own copy of the machine, like the host already does. Each player's machine keeps its own credit. | Every bottle and payout goes through the host, which keeps one balance per machine. |
| Loot | A guest grabs respawning loot on their own copy of the map, so everyone gets their own. This is how it already works on separate maps. | One shared copy, which the host removes and respawns on its own timer. |
| Cost | Small | Medium: new messages, retries, mid-payout disconnects, respawn timers the host currently refuses |

You picked per-player for both (2026-12-04). Host-shared adds a lot of code and few benefits for a group of friends.

## Design

### Recycler

The recycler (`BottleRecycling` → `BottleRecyclingPanel`) only touches the player's inventory (bottles are removed from their slot), the player's wallet (`Money.AddMoney`, 1 per tick, no world coins), and one `int bottleRecyclingMoney` credit stored on the machine.

1. **Let guests through.** The `BottleRecycling.Interact` gate becomes a pass for guests: no notice, and the game runs normally. Other entries that share `ShopPrefix` stay blocked.
2. **No lost credit.** When a guest closes the recycler panel with credit left in the machine, the leftover is paid into their wallet at once and the machine is set to 0. This matters because on the host's map the guest's copy of the machine is never saved. *(My call: auto-pay rather than a warning.)*
3. **Saved with the profile.** After a payout or auto-pay, the guest calls `GuestProfile.AfterTransfer()`, the same hook item transfers use. That gets the new money and inventory to the host soon. The periodic save and the save on leave already cover it too, so this only makes it sooner.

### Respawning loot

4. **Check for respawning loot first.** In `ItemGuest.PickupPrefix`, before looking up the item's synced ID, check whether it's respawning loot: its `spawner` is set, or it's under a `CollectibleItemSpawner`, or respawning is on. If it is, the guest picks it up locally, the same way the current no-ID branch does, and nothing is sent to the host.
5. **Coins too.** Coins get the same check (`ItemHost.Respawns(coin)` / `ItemHost.Spawned(coin)`), so respawning coins are picked up locally instead of getting "already taken".
6. **Nothing else changes.** Normal floor items, dropped items and non-respawning coins still go through the host exactly as before. The host-side refusals stay as a safety net.

### Currency exchange (OC ↔ RM) at the bank

Conversion happens on the bank's Currency Exchange screen. The whole bank is blocked for guests today (`Bank.EnterBank` → `GuestGateHooks.BankPrefix`, `KindBank`). `Bank.Exchange` only touches the player's wallet (`Money.AddMoney` / `RemoveMoney`), the bank's own reserves (`TotalOCSupply` / `TotalRMSupply`, which feed the rate and the maximum per exchange), and scene relays for "out of funds" or "replenished". Each bank has a `BankPanel.Mode`: `Exchange`, `Deposit`, `Both` or `WithdrawOnly`.

Approach: per-player, the same as the recycler (picked by you). A guest exchanges against their own copy of the bank. The rate and reserves are whatever the host's bank had when the guest loaded in, and a guest's exchanges move only that copy's reserves. The host-shared alternative would sync the reserves through the host; it was rejected for the same reasons as the recycler.

15. **Let guests in for exchange only.** For guests, `Bank.EnterBank` passes, and the panel opens forced to `Exchange` mode (a prefix on `BankPanel.EnterBank(Bank, Mode)` rewrites `Both` to `Exchange`). A bank that has no exchange (`Deposit`, `WithdrawOnly`) keeps the guest out with the note "Bank accounts are not in co-op yet".
16. **Accounts and loans stay blocked.** Guest prefixes on `Bank.DepositWithdraw`, `TakeLoan`, `PayLoan`, `CreateAccount` and `CreateAccountWithMoney` refuse with that same note. This is a safety net in case the UI offers them some other way. Bank dialogue and phone banking are already blocked for guests.
17. **Saved with the profile.** After an exchange, the guest calls `GuestProfile.AfterTransfer()`, as the recycler does.

### Sending money: `/pay`

The game has two currencies: `OCMoneyAmount` (whole numbers) and `rMoneyAmount` (decimals), used through `Money.AddMoney` / `RemoveMoney(amount, isReal)`. Chat already has slash commands (`CoopChat.Command`), finds players by name the way `/mute` does, and sends everything through the host (guest → host → others).

Approaches considered:
- **Send through the host, take the money first, refund if it fails (picked).** It reuses the chat path guests already have, so no new direct connection between guests. The money is never on both sides at once except in the refund edge case below.
- *Host as bank* (host holds the money until the recipient confirms). This adds host state and ledger work for no gain between friends.
- *Drop money into the world as a coin* for the other player to pick up. The game has no way to drop money, and pickups depend on the item sync.

Design:

10. **Command.** `/pay <name> <amount>` sends OC (whole numbers). `/pay <name> <amount> rm` sends RM, in steps of 0.1 (the game stores RM as whole tenths; finer amounts would be rounded separately on each side and create or destroy money). The payer sends the amount its wallet actually lost. Name matching is the same as `/mute`: display name, case-insensitive, or the ID suffix. `/help` lists it. *(My call: OC is the default.)*
11. **Checks on the payer.** The amount must be above 0 and below a sanity cap. The recipient must be in the lobby, not you, and in the world. You must have enough (`Money.CheckMoney`). Each failure gets one chat note, and nothing moves.
12. **Flow.** The payer removes the money, then sends `PAY|id|to|amount|currency`. It goes straight to the host if the host is the recipient; otherwise the host forwards it. The recipient adds the money once per `id` (repeats are ignored) and answers `OK|id`, which goes back through the host.
13. **Failure.** The payer resends the same `id` up to 3 times, 10 s apart. With no `OK` after that, or if the recipient leaves, the payer refunds and gets a note: "Payment to X failed, refunded." Edge case: if the recipient got the money but every `OK` was lost, both sides end up with it. That's acceptable between friends, and it's logged.
14. **Notes and saving.** The payer sees "You paid X 50 OC." The recipient sees "X paid you 50 OC." Guests on either end call `GuestProfile.AfterTransfer()` so the host saves their new balance soon. The host's own money saves with its world, as usual.

### Version and packaging

7. **Version.** The lobby only lets in players with the same mod version string, so this build gets its own version (`0.12.2-dtail.1`). Official 0.12.2 players are turned away instead of joining with different code. The BepInEx plugin version stays numeric (`0.12.2`), so both loaders load it. *(My call.)*
8. **Build fixes.** Allow the game's "FurnitureStats is obsolete" warning (`PowerSync.cs:51`, game 0.5.19). Add BepInEx's package feed so the BepInEx 5 build restores. No behaviour change.
9. **One zip** with `ObenseuerCoop.dll` (BepInEx 6) and `ObenseuerCoop.BepInEx5.dll` (BepInEx 5), plus `web/`, in the `BepInEx/plugins/ObenseuerCoop/` layout.

## How we'll know it works

One test round, host plus one guest, on the same map:

- The guest recycles a few bottles and takes the payout. Money goes up and the bottles are gone.
- The guest recycles, leaves credit in the machine and closes it. The credit lands in their wallet.
- The host leaves credit in a machine and saves; a guest joins and opens it. The guest is not paid the host's credit (it is cleared on the guest's copy when opened).
- The guest picks up a respawning floor item and a respawning coin.
- The guest picks up a normal dropped item. It still goes through the host and disappears for the host too.
- The guest converts OC → RM and RM → OC at the bank. Both balances change; deposit and loan options are not offered or are refused with a note.
- `/pay` guest → host, host → guest, and with three players, guest → guest. Both balances change once.
- `/pay` with too much money, a wrong name, or yourself: a note, and nothing moves.
- The guest quits and rejoins. Money and items are still there, including money received with `/pay`.
- Logs from both players: no new `refused` lines for these actions.

## Left to the builder

- The exact Harmony hook for "panel closed" (`BottleRecyclingPanel.Close` vs `BottleRecycling.StopInteract`): pick the one that fires once per close.
- Whether to stop the payout coroutine before the auto-pay.
