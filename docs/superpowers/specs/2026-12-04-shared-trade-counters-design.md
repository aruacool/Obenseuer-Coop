# Shared trade counters (`Trade`) — design

Date: 2026-12-04 · Base: 0.12.2-dtail.4 · Size: project · Choice: Option 1 (area-authority lock + synced `Storage` and trader cash)

## Why

In `0.12.2-dtail.2`, trade counters (`Trade`) were opened for guests as per-player local copies (`GuestGateHooks.PerPlayerPrefix`). Regular shopkeeper shops (`BaseShop`) already sync stock and cash through the host, market checkouts (`MarketShop`) only hold a player's own belt/bag, and ticket machines/pay points only take money—so trade counters are the remaining shop type with shared stock and cash that guests still see per-player.

Additionally, `ContainerScan` already scans every `Storage` in a scene (other than `CraftingBase`), which currently includes `Trade.storage`. Leaving `Trade` as a "per-player" shop while `ContainerScan` periodically overwrites `Trade.storage` items (without locking `Trade` or syncing `Trade.currentMoney`) causes stock drift and misses trader cash sync.

## Goals

- Guests and the host share the same inventory (`Trade.storage`) and cash (`Trade.currentMoney`, plus `Trade.furniture` cash when linked to a `FurnitureShop`) at every trade counter.
- Buying or selling at a trade counter updates the shared counter for everyone in the session and persists in the host's world save (and across `FreeRoam` area handoffs).
- Works both when players are in the host's area and when split up in separate free-roam areas, via `FreeRoam.Authority`.
- Only one player uses a given trade counter at a time (locked while open, with an "in use" notice to others).
- Guests keep their wallet/inventory synced (`GuestProfile.AfterTransfer()`) and never lose or duplicate trades on disconnect.

## Non-goals

- Changing `BaseShop` (`ShopHooks`), `MarketShop` checkout belts, `InteractableTicketMachine`, or `InteractablePay` (all stay as they are).
- Simultaneous multi-player editing of the same `Trade` counter.
- Making non-syncable item types (notes, recipes, packages) syncable—that is the next backlog item.

## Anti-goals

- Trader cash or stock diverging between host and guests (e.g., guests locally rolling `MoneyRestock()` or `ContainerScan` overwriting `Trade.storage` without cash).
- A guest being locked out of a `Trade` counter because `Trade.storage` has `StorageOwner` set with `PermissionToTake == false` (the game uses that flag on trader storages to prevent normal looting while allowing `Trade`).
- A guest losing or duplicating items/money if they disconnect mid-trade.

## Approaches considered

| | Option 1: Area-authority lock + synced `Trade` state **(picked)** | Option 2: Host-validated per-trade RPCs (like `BaseShop`) |
|---|---|---|
| How | Reuse `ContainerHost`/`ContainerGuest`/`ContainerScan` locking and `NetBlob` state transfer, wrapping `Trade` cash/balance alongside `Trade.storage` (like `StationState` does for `CraftingBase`). | Intercept `Trade.Buy`/`Sell`/`MakeTrade` on the guest, send each trade to the host for validation and execution first, then apply on ACK. |
| Free roam | Works in any area via `FreeRoam.Authority`. | Only works when the host is in the same scene. |
| Cost & risk | Medium: reuses existing container lock/digest/blob machinery and native `Trade` UI drag/split/slider handling. | Large & fragile: `Trade` uses slot drag-and-drop and `AmountSliderUI` rather than simple Buy/Sell buttons. |

*(Simultaneous unlocked access was rejected because two players editing the same `Storage` and `currentMoney` concurrently would overwrite each other's items and cash.)*

## How `Trade` works in the game (verified against game 0.5.19)

- `Trade` sits on the same `GameObject` as its `Storage` (`Trade.Start` calls `GetComponent<Storage>()`).
- `Trade.Interact()` calls `Trade.StartTrade()`. NPC dialogue can also call `Trade.StartTrade()` directly.
- `Trade.StartTrade()` calls `TradePanel.instance.EnterTrade(this)`, then `storage.EnterExternally(false)`, sorts slots, clears `DefaultForbiddenCategories` if `destroyPurchasedItems` is set, triggers `onStartTrade`, and subscribes `GameUIController.ExitPanels += OnExitPanels`.
- `Trade.EndTrade()` (also called by `TradePanel.ForceExit()`) calls `TradePanel.instance.ExitTrade()` and `storage.ExitExternally()`.
- `Trade.Buy(ItemData, int)` and `Trade.Sell(ItemData, int)` return `bool`; when `true`, they move player `Money`, update `Trade.CurrentMoney` and `cumulativeTradeBalance`, trigger `onTradeBalance`, and update `Inventory.instance.storagePanelUI.UpdateWealth()`.
- If `Trade.furniture != null` (`FurnitureShop : BaseShop`), `Trade.CurrentMoney` reads/writes `furniture.currentOcMoney` or `furniture.currentRmMoney` instead of `Trade.currentMoney`.
- `Trade.DeltaSeconds(int)` calls `Trade.MoneyRestock()` when `traderMoneySpawnSettings.TimeToSpawn(...)` is due.

## Design

### 1. Gate & hook ownership (`GuestGateHooks`, `TradeHooks`)

- Remove `Trade.Interact` and `Trade.StartTrade` from `GuestGateHooks.PerPlayerPrefix` (leaving `MarketShop.Interact`, `InteractableTicketMachine.Interact`, `InteractablePay.Interact`, and `BottleRecycling.Interact` untouched).
- Add `TradeHooks` (installed from `Plugin.cs`, with `Ready` + `SelfCheck()` matching existing hook modules):
  - **`Trade.StartTrade()` prefix:**
    - Pass through if `!Session.IsInLobby` or `SaveData.Busy`.
    - **On area authority (`FreeRoam.IAmAuthority`):** Check `ContainerHost.GuestHolds(__instance.storage)` and (if `__instance.furniture != null`) `ShopHost.GuestHolds(__instance.furniture)`. If held by a guest, show a notice ("Someone else is using that") and return `false` before `TradePanel.EnterTrade` opens. Otherwise mark `__instance.storage` as host-open in `ContainerHost` (`HostTradeOpened` -> locks out guests via `hostOpenKey` + `LOCK`) and return `true`.
    - **On guest (`GuestSession.InHostWorld && !FreeRoam.IAmAuthority`):** If `ContainerGuest.IsReentryTrade(__instance)`, return `true`. Otherwise return `false` and start `ContainerGuest.OnEnterTrade(__instance)`, which checks `FreeRoam.Authority != 0` and `GuestGate.Block(GuestGate.KindShop)` and sends `REQOPEN` for `ContainerWire.KeyOf(__instance.storage)`.
  - **`Trade.EndTrade()` & `Trade.OnExitPanels()` postfixes:**
    - On authority: call `ContainerHost.HostTradeClosed(__instance.storage)` as a safety net alongside `ObenseuerCore.Containers.Closed` so the host lock is always cleared when trading ends.
    - On guest: `Trade.EndTrade()` calls `storage.ExitExternally()`, which already triggers `ContainerHooks.ExitPrefix` -> `ContainerGuest.OnExitStart` and `ContainerHooks.ExitFinally` -> `ContainerGuest.OnExitEnd`.
  - **`Trade.Buy(ItemData, int)` and `Trade.Sell(ItemData, int)` postfixes (`bool __result`):**
    - When `__result` is `true` and the local guest currently holds `__instance.storage` open in `ContainerGuest`:
      - Call `GuestProfile.AfterTransfer()`.
      - Send an interim `Trade` + `Storage` state snapshot (`ContainerGuest.SendTradeProgress(__instance.storage)`) under the open `lockId` so the authority holds the latest completed trade state even if the guest disconnects mid-session.
  - **`Trade.MoneyRestock()` prefix:**
    - Return `false` on guests (`GuestSession.InHostWorld && !FreeRoam.IAmAuthority`) so guests never roll local trader restocks out of sync with the authority.
    - Return `false` on the authority while `ContainerHost.GuestHolds(__instance.storage)` is `true` so restocking does not mutate `currentMoney` while a guest holds the counter open.

### 2. Wrapping `Trade` state with `Storage` (`TradeState`)

- Add `TradeState` (parallel to `StationState`), containing both pure testable snapshot logic and Unity glue:
  - `TradeOf(Storage)` returns `storage.GetComponent<Trade>()` (guarded for null).
  - Pure snapshot codec (`TradeSnapshot`: `CurrentMoney` float, `CumulativeBalance` int, `HasFurniture` bool, `FurnitureOc` int, `FurnitureRm` int):
    - Encodes to a compact invariant-culture string (`v1|<money>|<balance>|<hasFurn>|<furnOc>|<furnRm>`) with finite/range checks on decode.
    - Wraps/unwraps alongside `Storage` JSON in `ContainerWire.Capture` / `ContainerWire.Apply` using header `COOPTRADE1\n` + base64 `Storage` JSON + `\n` + base64 `TradeSnapshot` string.
  - `Apply(Trade, string snapshot)` sets `trade.currentMoney`, `trade.cumulativeTradeBalance`, and (if `trade.furniture != null` and `HasFurniture`) `trade.furniture.currentOcMoney` / `currentRmMoney`, then refreshes `Inventory.instance.storagePanelUI.UpdateWealth()` if open.
  - `HashPart(Storage)` returns `|T:<cents>:<balance>[:<oc>:<rm>]` when `TradeOf(storage) != null`, appended in `ContainerWire.ContentHash(storage, key)` so `ContainerScan` automatically detects trader cash changes (including `MoneyRestock`) as well as stock changes.

### 3. Container sync adaptations (`ContainerHooks`, `ContainerHost`, `ContainerGuest`, `ContainerGuestRevert`)

- **`ContainerHooks.EnterPrefix`:** When `TradeState.TradeOf(__instance) != null` and `ContainerGuest.IsOpenStorage(__instance)`, return `true` (the trade lock and state were already obtained by `Trade.StartTrade`). Note: if something else calls `EnterExternally` directly on a `Trade.storage` outside `Trade`, leave `worldUse == 0` pass-through unchanged.
- **`ContainerHost`:**
  - In `Request` and `LateOk`: skip the `storage.StorageOwner != null && storage.StorageOwner.ID > 1 && !storage.PermissionToTake` refusal when `TradeState.TradeOf(storage) != null`, because trader counters legitimately have `StorageOwner` set with `PermissionToTake == false`.
  - If `trade.furniture != null`, also refuse `REQOPEN` with `"in use"` when `ShopHost.GuestHolds(trade.furniture)` is `true` (and in `ShopHost`, refuse opening a `BaseShop` if a linked `Trade` storage on it is held by a guest or `hostOpenKey`).
  - Track `held.TradeProgress` (set when `OnState` arrives while `!held.Closed` for a `Trade` storage):
    - In `OnMemberLeft`: if `held.TradeProgress && held.Final` is `true`, release with `apply: true` instead of `false` so completed `Buy`/`Sell` trades before a disconnect are kept on the authority.
    - In `Release`: skip the `HostHash` mismatch check when `TradeState.TradeOf(storage) != null` (the trade counter is exclusively locked and `MoneyRestock` is paused while held).
  - Add `HostTradeOpened(Storage)` / `HostTradeClosed(Storage)` helpers to manage `hostOpenKey` + `LOCK`/`UNLOCK` reliably on `Trade.StartTrade` / `EndTrade`.
- **`ContainerGuest` & `ContainerGuestRevert`:**
  - Add `OnEnterTrade(Trade)` / `IsReentryTrade(Trade)` / `IsOpenStorage(Storage)`: on `TryOpen`, if `pendingTrade != null`, apply the wrapped `TradeState` + `Storage` JSON, set `open = storage`, and invoke `pendingTrade.StartTrade()` under `tradeReentry = true`.
  - If `Open` is denied (`in use` / etc.) or times out, clean up `pendingTrade` and show the existing container notice.
  - Do not run `ContainerGuestRevert` item-delta rollback on `Trade` storages (skip `OpenSnapshot`/`FinishOpen` when `TradeState.TradeOf(storage) != null`): `Trade` mutates `Money` and `destroyPurchasedItems` alongside items, and completed `Buy`/`Sell` operations commit per-trade via `SendTradeProgress`.
  - Add `SendTradeProgress(Storage)`: when `open == storage` and `TradeState.TradeOf(storage) != null`, capture `ContainerWire.Capture(storage, openKey)` and send it via `NetBlob.Send` using `ContainerWire.BlobNameOf(openKey, openLockId)` (without sending `CLOSE`).
- **`ContainerScan`:**
  - No structural change needed: `Trade.storage` is already included in `SendDigest` and `SyncRequest` (`StationState.StationOf(storage)` is `null`), and with `TradeState.HashPart` in `ContentHash`, peers in the same scene automatically resync both stock and trader cash on arrival and every 20 s while idle.

### 4. Version & testing

- Bump `Plugin.LobbyVersion` to `0.12.2-dtail.5`.
- Add unit tests in `tests/PayCore.Tests` covering `TradeState` snapshot encode/decode, invalid inputs, furniture money fields, and `COOPTRADE1` wrap/unwrap round-trips (no Unity runtime types in the pure snapshot/codec class so `PayCore.Tests` compiles it directly under `net10.0` while the mod compiles under `net472`/C# 5).
- Build both BepInEx 6 and BepInEx 5 variants and run `tests/PayCore.Tests`.

## Left to the builder

- Exact `TradeState` serialization details (e.g., whether to extract pure `TradeSnapshot` into a standalone file or keep pure + Unity halves cleanly separated for `PayCore.Tests` C# 5 compatibility).
- Whether `SendTradeProgress` needs a light coalesce if a player shift-clicks rapidly, or if sending per `Buy`/`Sell` return is safe within `NetBlob` in-flight limits.
- Finding the cleanest way to avoid cross-component lookup cycles between `ShopHost` and `ContainerHost` when `Trade.furniture != null`.

## In-game checks

- **T1 (Guest buys & sells, host sees it):** Guest opens a trade counter, buys an item and sells an item, closes the counter. Host opens the same counter and sees the exact updated stock and trader cash.
- **T2 (Host trades, guest sees it):** Host buys/sells at a trade counter and closes it. Guest opens it (immediately or after the 20 s digest) and sees the updated stock and cash.
- **T3 (Lock contention):** While guest A has a trade counter open, guest B and the host cannot open it ("Someone else is using that"). Once guest A closes it, both can open it. Same in reverse while host has it open.
- **T4 (Disconnect mid-trade):** Guest buys/sells items at a trade counter and force-closes the game before exiting the trade panel. Host still has the updated trader stock and cash, and the guest's rejoin keeps the saved wallet/items matching the trade.
- **T5 (Free roam):** Guest travels to a different area with a trade counter, buys/sells, and leaves or rejoins the host; state persists when the area is visited later.
- **T6 (Furniture-linked trade counter & `destroyPurchasedItems`):** Test a `Trade` counter with `furniture` set (if present in-game) and one that destroys purchased items (`destroyPurchasedItems`); trader cash updates for all players and no `refused` errors appear in `obenseuer.coop.log`.

## Implementation notes (as built in 0.12.2-dtail.5)

Where the build differs from the design above, and why:

- **No `HostTradeOpened`/`HostTradeClosed` helpers.** `Trade.StartTrade` calls `storage.EnterExternally`, which already raises the framework's `Containers.Opened`/`Closed`, so `ContainerHost` already takes and drops the host's lock. The `StartTrade` prefix on the authority only refuses (with the existing "A guest is using that" notice) before `TradePanel.EnterTrade` opens.
- **No `EndTrade`/`OnExitPanels` postfixes.** Closing goes through `storage.ExitExternally`, which the container hooks already handle. When the lock is lost or another container opens, the guest closes a counter with `Trade.EndTrade()` so the trade panel shuts too (`ContainerGuest.EndPanel`).
- **Progress uses its own blob name (`<lock blob>-p`).** Under the final state's name, a progress blob would set `Final` on the host, and a `CLOSE` arriving next would apply the progress instead of waiting for the final state. Progress is kept in `Held.Progress`, used only when the holder leaves, and ignored once the lock is closed. Sends are coalesced to one a second, and a still-running progress transfer is cancelled before the next.
- **`GuestGateHooks` keeps its `Trade` entries.** `PerPlayerPrefix` always returns true, so it doesn't get in the way. `TradeHooks.StartPrefix` makes the real decision.
- **No `ShopHost` cross-lock for furniture-linked counters.** The furniture shop's cash travels in the snapshot as absolute values. A `BaseShop` trade made at the same furniture shop while a guest holds the counter can be overwritten by the guest's close. This is rare and was left as is.
- **Counters with no shared key** (`ContainerWire.KeyOf` is null) fall back to the old per-player copy instead of refusing the guest.
- The pure codec lives in `TradeSnapshot.cs` and is tested in `PayCore.Tests`. The Unity side lives in `TradeState.cs`, the hooks in `TradeHooks.cs`, and the guest flow in `ContainerGuestTrade.cs`.
