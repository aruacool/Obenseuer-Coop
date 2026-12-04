# Guest Recycler, Respawning Loot, Currency Exchange and /pay — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Guests in the host's world can use the bottle recycler, pick up respawning loot, exchange OC↔RM at the bank, and send money with `/pay`. Ship one build that works on BepInEx 5 and 6.

**Architecture:** Recycler, loot and exchange are per-player. The guest's own game runs them, and the money lands in the profile the host already saves (`GuestProfile.AfterTransfer()`). `/pay` adds a `pay` channel that goes through the host, like chat. The pure parsing, wire format and retry ledger live in `PayCore.cs` (no Unity), so a small console test project can test them. Everything else is Harmony hooks, checked by building and by one in-game test round.

**Tech Stack:** C# 5 (`LangVersion 5`), net472, HarmonyX, BepInEx 5/6, Obenseuer Modding Framework 0.12.1, game 0.5.19. Test project: .NET 10 console, no NuGet test framework.

**Spec:** `docs/superpowers/specs/2026-12-04-recycler-loot-design.md`

## Global Constraints

- C# 5 only in mod sources: no `$""`, no `=>` members, no `?.`, no `nameof`. `TreatWarningsAsErrors` is on.
- Build with `-p:GameDir="D:/SteamLibrary/steamapps/common/Obenseuer"`; BepInEx 5 variant with `-p:Loader=BepInEx5` (output `bin/be5/`).
- Lobby version string `0.12.2-dtail.1`; `[BepInPlugin]` version stays `0.12.2`.
- "Guest" means `GuestSession.InHostWorld == true`; the host and solo play must be untouched.
- Recycler pays OC: `Money.AddMoney(amount, false)`.
- Blocked bank text exactly: `Bank accounts are not in co-op yet`.
- `/pay` caps: OC ≤ 1000000, RM ≤ 100000; RM to 2 decimals; retries 3 × 10 s; then refund.
- Notes exactly: `You paid {name} {amount} {OC|RM}.` · `{name} paid you {amount} {OC|RM}.` · `Payment to {name} failed, refunded.`

## Review Focus

1. **A guest closes the recycler while the payout is still ticking.** Expect no double pay: stop the coroutine, then pay what's left exactly once. *Test: in-game step T4.*
2. **`/pay` is sent while the recipient is on the main menu or still loading.** Expect no money taken, or a refund. Recipient side: no `Money.instance` means no apply and no `OK`. *Test: `Ledger_NoAck_RefundsAfterThreeRetries` + in-game T9.*
3. **A duplicate `PAY` arrives (a retry after the `OK` was lost).** Expect it applied once and `OK` sent again. *Test: `Ledger_DuplicateIncoming_AppliesOnce`.*
4. **`/pay` parsing:** a decimal amount for OC, a negative amount, `1e9`, a name with spaces, or a missing amount. Expect a usage or error note and nothing to move. *Tests: the `Parse_*` cases.*
5. **A guest talks to the bank teller and picks a loan or account option.** Expect a refusal with the note; the wallet is unchanged. *Test: in-game T7.*

---

## File Map

| File | Change |
|---|---|
| `nuget.config` (new) | BepInEx package feed for the BepInEx 5 build |
| `ObenseuerCoop.csproj` | `<Compile Remove="tests/**" />` |
| `PowerSync.cs:51` | `#pragma warning disable/restore 0618` around the `FurnitureStats` use |
| `Plugin.cs` | `LobbyVersion` const; install/register/tick the new hooks |
| `Session.cs:168,186`, `WorldShip.cs:365`, `CoopPlayersPanel.cs:39,233`, `CoopDebug.cs:127` | use `Plugin.LobbyVersion` |
| `ItemGuest.cs`, `ItemGuestRoam.cs` | local pickup of respawning loot and coins first |
| `GuestGateHooks.cs` | recycler and bank entries get their own prefixes |
| `RecyclerHooks.cs` (new) | auto-payout on close, profile capture |
| `BankHooks.cs` (new) | exchange-only bank for guests, account/loan refusals, profile capture |
| `PayCore.cs` (new) | pure: command parse, wire encode/decode, ledger |
| `PaySync.cs` (new) | Unity side of `/pay`: channel, routing, money, notes, retries |
| `CoopChat.cs` | `/pay` command and `/help` text |
| `tests/PayCore.Tests/` (new) | console tests for `PayCore.cs` |

---

### Task 1: Build setup and lobby version

**Files:** Create `nuget.config`. Modify `ObenseuerCoop.csproj`, `PowerSync.cs:51`, `Plugin.cs:20`, `Session.cs:168,186`, `WorldShip.cs:365`, `CoopPlayersPanel.cs:39,233`, `CoopDebug.cs:127`.

**Interfaces:** Produces `Plugin.LobbyVersion` (`public const string`, value `"0.12.2-dtail.1"`).

- [ ] **Step 1:** Run the BepInEx 6 build. Expected: FAIL `CS0618 'FurnitureStats' is obsolete` at `PowerSync.cs(51,46)`.
- [ ] **Step 2:** Wrap the obsolete use in `#pragma warning disable 0618` / `restore 0618`. Add `nuget.config`, copied from the framework repo's (nuget.org plus `https://nuget.bepinex.dev/v3/index.json`, with `BepInEx.*` mapped to the BepInEx feed). Add `<Compile Remove="tests/**" />`.
- [ ] **Step 3:** Add `LobbyVersion` and point the listed uses at it. `[BepInPlugin]` keeps `Version`.
- [ ] **Step 4:** Run both builds. Expected: `0 Error(s)` each, with `bin/ObenseuerCoop.dll` and `bin/be5/ObenseuerCoop.BepInEx5.dll` present.
- [ ] **Step 5:** Commit `build: compile on game 0.5.19, BepInEx 5 feed, dtail lobby version`.

### Task 2: Respawning loot and coins picked up locally

**Files:** Modify `ItemGuest.cs` (`PickupPrefix`), `ItemGuestRoam.cs` (`LocalLoot`).

**Interfaces:** Consumes `ItemHost.Respawns(Collectible)` and `ItemHost.Spawned(Collectible)` (both `internal static bool`).

- [ ] **Step 1:** `LocalLoot(Collectible)` also returns true for a `CollectibleCoin` where `ItemHost.Respawns(coin) || ItemHost.Spawned(coin)`.
- [ ] **Step 2:** In `PickupPrefix`, right after `if (!shared) return true;`, add `if (LocalLoot(item)) { ItemDiag.Info(...); return true; }`. Local loot no longer waits on `Active`, `pending` or an ID. Leave the later no-ID `LocalLoot` branch as is.
- [ ] **Step 3:** Both builds. Expected: `0 Error(s)`.
- [ ] **Step 4:** Commit `items: guests pick up respawning loot and coins locally`.

### Task 3: Recycler for guests

**Files:** Create `RecyclerHooks.cs`. Modify `GuestGateHooks.cs:32` and `Plugin.cs` (install).

**Interfaces:** Produces `RecyclerHooks.Install() : bool`, plus `GuestGateHooks.RecyclerPrefix() : bool` (the host goes through `HostPass("shop")`; a guest gets `true` with no notice).

- [ ] **Step 1:** Point the `BottleRecycling.Interact` entry at `RecyclerPrefix`.
- [ ] **Step 2:** In `RecyclerHooks`, add a Harmony prefix on `BottleRecyclingPanel.Close(BottleRecycling bottleRecycling)`. For a guest with `bottleRecycling != null`:
  - Stop `currentCoroutine` (via `AccessTools.Field`) on `BottleRecyclingPanel.instance`.
  - `left = bottleRecycling.bottleRecyclingMoney`. If `left > 0`: `Money.instance.AddMoney(left, false)`, set the field to 0, and post a notification `Paid out {left} OC left in the machine.`
  - Always call `GuestProfile.AfterTransfer()`.

  Catch exceptions with `CoopLog.Once`, and never stop the original `Close`.
- [ ] **Step 3:** Call `RecyclerHooks.Install()` next to `GuestGateHooks.Install()`. On failure, log an error.
- [ ] **Step 4:** Both builds. Expected: `0 Error(s)`.
- [ ] **Step 5:** Commit `recycler: guests use the bottle recycler, leftover credit paid on close`.

### Task 4: Exchange-only bank for guests

**Files:** Create `BankHooks.cs`. Modify `GuestGateHooks.cs:42` and `Plugin.cs` (install).

**Interfaces:**
- `GuestGateHooks.BankEnterPrefix(Bank __instance) : bool`. The host gets `HostPass("bank")` and `true`. A guest gets `false`, plus `GuestGate.Notice(GuestGate.KindBank, "Bank accounts are not in co-op yet")`, when `__instance.mode` is `Deposit` or `WithdrawOnly`; otherwise `true`.
- `BankHooks.Install() : bool`.

- [ ] **Step 1:** Point the `Bank.EnterBank` entry at `BankEnterPrefix`.
- [ ] **Step 2:** Add a prefix on `BankPanel.EnterBank(Bank bank, BankPanel.Mode mode)` with `ref BankPanel.Mode mode`: for a guest, `Both` becomes `Exchange`.
- [ ] **Step 3:** Add guest refusal prefixes. Each returns `false`, sets `__result = false` where the method returns `bool`, and posts the same note. They cover `Bank.DepositWithdraw(int,float)`, `TakeLoan(Money.money)`, `TakeRMLoan(int)`, `TakeOCLoan(int)`, `PayLoan(int)`, `CreateAccount()` and `CreateAccountWithMoney(int,int)`.
- [ ] **Step 4:** Add a postfix on `Bank.Exchange(int ExhangeAmount, bool toRM)`: a guest with `__result == true` calls `GuestProfile.AfterTransfer()`.
- [ ] **Step 5:** Install it next to the recycler. Both builds. Expected: `0 Error(s)`.
- [ ] **Step 6:** Commit `bank: guests can exchange OC/RM, accounts and loans stay blocked`.

### Task 5: PayCore (pure) with tests

**Files:** Create `PayCore.cs`, `tests/PayCore.Tests/PayCore.Tests.csproj` (net10.0 console, `<Compile Include="../../PayCore.cs" />`) and `tests/PayCore.Tests/Program.cs`.

**Interfaces (all `internal`, C# 5, no Unity):**
- `static class PayCommand { static bool TryParse(string rest, out string name, out double amount, out bool real, out string error); }`. The format is `<name> <amount> [rm]`. The name is everything before the last one or two tokens, so names may contain spaces. OC must be a whole number, `1..1000000`; RM must be `0.01..100000`, rounded to 2 decimals. Parsing uses `CultureInfo.InvariantCulture`. On failure, `error` is the usage or reason text.
- `static class PayWire { string Pay(string id, ulong from, ulong to, double amount, bool real); string Ok(string id, ulong from, ulong to); bool TryParse(string text, out PayMsg m); }`. The format is `PAY|id|from|to|amount|R or O` and `OK|id|from|to`.
- `sealed class PayMsg { string Kind, Id; ulong From, To; double Amount; bool Real; }`.
- `sealed class PayLedger`:
  - `string Begin(ulong me, ulong to, double amount, bool real, float now)`. Returns the id `me:seq` and stores it as pending with `Attempts = 1` and `NextAt = now + 10`.
  - `bool Ack(string id, out PayPending p)`. Removes and returns the pending payment.
  - `List<PayPending> Resend(float now)`. Returns the due entries still under 3 attempts, after `Attempts++` and `NextAt += 10`.
  - `List<PayPending> Expired(float now)`. Returns and removes the due entries at 3 attempts.
  - `List<PayPending> DropFor(ulong peer)`. Returns and removes the pending payments to a peer who left.
  - `bool FirstTime(string id)`. Returns true once per incoming id and keeps the last 256.
- `sealed class PayPending { string Id; ulong To; double Amount; bool Real; int Attempts; float NextAt; }`.

- [ ] **Step 1:** Write the tests in `Program.cs`. Each one is a method returning a pass/fail line, and `Main` exits 1 on any failure.
  - `Parse_Oc`: `"Jeff 50"` → name `Jeff`, 50, real false.
  - `Parse_Rm`: `"Jeff 2.5 rm"` → 2.5, real true.
  - `Parse_SpacedName`: `"Lord Boi 10"` → `Lord Boi`.
  - `Parse_Rejects`: `""`, `"Jeff"`, `"Jeff -5"`, `"Jeff 0"`, `"Jeff 1.5"` (OC decimal), `"Jeff 1e9"`, `"Jeff 2000000"` → false with an error.
  - `Wire_RoundTrip`: PAY and OK both survive a round trip, and `"PAY|x"` fails to parse.
  - `Ledger_Ack_ClearsPending`.
  - `Ledger_NoAck_RefundsAfterThreeRetries`: Resend at t=10 and t=20, then Expired at t=30 returns 1.
  - `Ledger_DropFor_ReturnsPending`.
  - `Ledger_DuplicateIncoming_AppliesOnce`: `FirstTime` gives true, then false.
- [ ] **Step 2:** `dotnet run --project tests/PayCore.Tests`. Expected: FAIL (`PayCore.cs` is missing).
- [ ] **Step 3:** Implement `PayCore.cs` to the interfaces above.
- [ ] **Step 4:** `dotnet run --project tests/PayCore.Tests`. Expected: all PASS, exit 0. Then both mod builds. Expected: `0 Error(s)` (the tests folder is excluded).
- [ ] **Step 5:** Commit `pay: pure command, wire and ledger with tests`.

### Task 6: /pay in game

**Files:** Create `PaySync.cs`. Modify `CoopChat.cs` (`Command`, `/help`) and `Plugin.cs` (register channel `pay`, tick).

**Interfaces:**
- Consumes `PayCommand`, `PayWire`, `PayLedger` (Task 5); `Session.Register/Send/Me/HostId/IsHost/Peers/DisplayName/AreaOf`; `CoopChat.Note(string)`; `GuestProfile.AfterTransfer()`.
- Produces `PaySync.Channel = "pay"`, `PaySync.Command(string rest)`, `PaySync.Handle(ulong from, string text)`, `PaySync.Tick()`.

- [ ] **Step 1:** `CoopChat.Command`: `/pay` → `PaySync.Command(rest)`. Add `/pay name amount [rm]` to the `/help` text.
- [ ] **Step 2:** `Command` runs the checks in spec item 11:
  - The recipient is resolved like `/mute` (display name or ID suffix), isn't you, and `Session.AreaOf(peer)` is neither null nor `Main Menu`.
  - `Money.instance.CheckMoney(amount, real, false)` passes.

  Then `RemoveMoney(amount, real)`, `ledger.Begin`, and send `PayWire.Pay` to the host (or handle it locally when you are the host and the recipient). Guests call `AfterTransfer()`.
- [ ] **Step 3:** `Handle` routes messages:
  - The host forwards a `PAY` whose `From == from` to `To`, and an `OK` to `From`.
  - The recipient applies a `PAY` only if `PayLedger.FirstTime(id)` and `Money.instance != null`: `AddMoney`, a note, `AfterTransfer()` for a guest. It always replies `OK` when `Money.instance != null`.
  - The payer, on `OK`: `Ack` and the success note.
  - A guest accepts messages only from `Session.HostId`.
- [ ] **Step 4:** `Tick`:
  - `Resend`: send the same `PayWire.Pay` again.
  - `Expired` and `DropFor`, for peers no longer in `Session.Peers`: refund with `AddMoney`, post the failure note, `AfterTransfer()`.
- [ ] **Step 5:** Register the channel in `Plugin.cs` next to the others, with the same "owned by another mod" error. Add `PaySync.Tick()` to the in-lobby tick block.
- [ ] **Step 6:** Tests still pass; both builds pass with `0 Error(s)`.
- [ ] **Step 7:** Commit `pay: /pay command between players through the host`.

### Task 7: Package

- [ ] **Step 1:** Both builds in Release. Stage `BepInEx/plugins/ObenseuerCoop/` with `ObenseuerCoop.dll`, `ObenseuerCoop.BepInEx5.dll`, `web/` and `README-dtail.txt` (what's in this build, the lobby version note, install steps).
- [ ] **Step 2:** Zip to `../ObenseuerCoop-0.12.2-dtail.1.zip` with forward-slash entries. Test-extract it; the DLL hashes must match the build output.
- [ ] **Step 3:** Commit `release: package 0.12.2-dtail.1`.

### Task 8: In-game test round (you and a friend)

Everyone installs the zip and the patched framework, then you host or join on the same map:

- T1 Recycle bottles and take the payout. Money goes up and the bottles are gone.
- T2 Grab a respawning floor item and a respawning coin. The host doesn't see a change.
- T3 A normal dropped item still goes through the host and disappears for everyone.
- T4 Recycle, leave credit in the machine and close it. You're paid once, and the note shows.
- T4b The host leaves credit in a machine and saves. A guest joins and opens it. No payout to the guest.
- T5 Bank: OC→RM and RM→OC both work.
- T6 A bank that only does deposits refuses with the note.
- T7 Choosing a loan or account option is refused with the note; the wallet is unchanged.
- T8 `/pay` guest→host and host→guest. `/pay` with too much, a wrong name or yourself gives a note.
- T8b `/pay x 0.5 rm`: both balances change by exactly 0.5. `/pay x 0.05 rm` is refused (steps of 0.1).
- T9 `/pay` to a player on the main menu is refunded after about 30 s.
- T10 The guest quits and rejoins. Money and items are kept.
- Send `BepInEx\logs\obenseuer.coop.log` from both players.
