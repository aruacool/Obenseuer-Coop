# Per-player market checkouts, trade counters, ticket machines and pay points — design

Date: 2026-12-04 · Base: 0.12.2-dtail.1 (tested in-game by the group) · Size: small change · Approved in chat ("built it now")

## Why

Guests on the host's map got "Shops are not in co-op yet" at four kinds of machine. Shopkeeper shops (`BaseShop`) were already shared through the host and are unchanged.

## Approaches

| | Per-player **(picked)** | Host-shared |
|---|---|---|
| How | A guest uses its own copy of the machine, like the recycler and the bank exchange. | Every purchase goes through the host, which owns trader cash, stock and the checkout belt. |
| Cost | Small | Large: new messages, rollback, a remote checkout belt |

Each machine only touches the player's wallet, inventory and nearby objects, so per-player loses nothing a guest owns. Trader cash and stock are per copy, like the bank's reserves.

## Design

1. `MarketShop.Interact`, `Trade.Interact`, `Trade.StartTrade`, `InteractableTicketMachine.Interact` and `InteractablePay.Interact` use `GuestGateHooks.PerPlayerPrefix` (the recycler's pass-through, renamed). The trader's storage opens through `Storage.EnterExternally` with no world use, so `ContainerHooks` leaves it local.
2. Goods on a market checkout belt (`MarketShop.items` / `conveyorItems`), the shopping bag included, exist only on the guest's machine. `ItemGuest.PickupPrefix` and `RefuseOther` pick them up locally (`ShopLocal.IsMarketGoods`). The floor-item manifest only removes mirrored host items, so it never touches them.
3. Every guest wallet change (`Money.AddMoney/RemoveMoney(float, Currency)`) calls `GuestProfile.AfterTransfer()` (2 s throttle) once the guest is loaded, so purchases and sales reach the host soon. Item-only changes (the ticket arrives after the payment) ride the periodic save and the save on leave.
4. Pay points fire their outputs on the guest's copy. Doors they open go through `DoorSync` as usual.
5. Lobby version `0.12.2-dtail.2`.

## Also in this build (bugs found by the group)

- ESC/alt-tab gave "The host left the lobby or the connection was lost." and hid that player's body. Cause: the game's own "run in background" option is off, so a game whose window is not in front stops entirely (logs show 20–120 s frames) and sends nothing. Fix: `BackgroundRun` forces it on while in a lobby and restores the player's setting after; `StallClock` stops time this game stood still from counting as host silence.

## In-game checks

- S1 Guest at a market checkout: put goods on the belt, pay, pick up the goods and the bag. Money drops once and the goods stay after a rejoin.
- S2 Guest takes a market shelf item to the checkout (shelf items go through the host item sync: watch for "refused" lines).
- S3 Guest buys from and sells to a trade counter. Money and items change; they're still there after a rejoin.
- S4 Guest buys a ticket at a ticket machine (passport check, then the ticket).
- S5 Guest uses a pay point. What it opens works, and a door it opens is open for the host too.
- S6 Each player presses ESC and alt-tabs for 30 s. No "host left" alert, the body stays for the others, and the log says "run in background turned on".
