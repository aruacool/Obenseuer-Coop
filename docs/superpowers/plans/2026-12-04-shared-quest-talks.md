# Shared Quest Talks Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Quest-starting and quest-advancing NPC talks become group talks: same map, everyone votes yes, the starter's dialogue is mirrored to everyone with the NPC's voice.

**Architecture:** The host coordinates every group talk on a new `grouptalk` channel. The starter's own talk is gated in the existing `GuestGateHooks.DialoguePrefix` until the vote passes, then it runs through the normal talk path (`TalkGuest` lock for guests). Postfixes on PixelCrushers `StandardDialogueUI` capture lines, menus and picks on the starter. The host relays them, and watchers draw them on the game's own subtitle and menu panels.

**Tech Stack:** C# 5 / net472, BepInEx 5 + 6, HarmonyX, PixelCrushers Dialogue System (`Assembly-CSharp-firstpass`), net10.0 pure-logic tests in `tests/PayCore.Tests`.

**Spec:** `docs/superpowers/specs/2026-12-04-shared-quest-talks-design.md`

## Global Constraints
- C# 5 syntax only (no `?.`, no `$""`, no `nameof`, no expression bodies), `TreatWarningsAsErrors`.
- Every game-facing entry point is wrapped in try/catch with `CoopLog.Once(key, e)`.
- Wire fields are cleaned of `|`, `\r`, `\n` like `TalkWire.Clean`. Max line text 400 chars, max name 60, max menu 8 answers.
- Timings from the spec: 30 s to answer; 120 s of silence ends a mirror.
- A lobby of one, or a talk that isn't a quest talk: zero behaviour change.
- `LobbyVersion = "0.12.2-dtail.8"`.

## Review Focus
1. The starter's own talk replay re-enters `DialoguePrefix` (twice for a guest: once on `GTGO`, once on `TOK`). The gate must pass both and nothing else. The test is `GroupTalkVote_ApprovedPassWindow` in Task 2.
2. A watcher's controls must always come back: on `GTEND`, a starter disconnect, a scene change, the host leaving, or 120 s of silence. Task 5's mirror `Tick` timeout is the backstop.
3. A member leaving mid-vote counts as No and cancels. The test is `GroupTalkVote_LeaverCancels`.
4. A guest in their own world with the same scene name must not join. The watcher auto-answers No when `!GuestSession.InHostWorld`.
5. The quest-start bypass is limited to the starter of the live (or just-ended, 15 s grace) group talk. The test is `GroupTalkVote_StarterGrace`.

---

### Task 1: `GroupTalkWire` (pure codec)

**Files:**
- Create: `GroupTalkWire.cs`
- Modify: `tests/PayCore.Tests/PayCore.Tests.csproj` (add `<Compile Include="../../GroupTalkWire.cs" />`), `tests/PayCore.Tests/Program.cs`

**Interfaces — Produces:**
- `GroupTalkMsg { string Kind; int Id; int Seq; ulong Starter; string Npc; string Title; string Label; string Reason; string Speaker; string Text; bool Yes; int Index; List<string> Answers; List<bool> Enabled; }`
- `static class GroupTalkWire`: `Channel = "grouptalk"`; builders `Req(int id, string npc, string title)`, `Ask(int id, ulong starter, string npc, string label)`, `Ans(int id, bool yes)`, `Go(int id, ulong starter, string npc)`, `Cancel(int id, string reason)`, `Line(int id, int seq, string speaker, string npc, string text)`, `Menu(int id, int seq, IList<string> answers, IList<bool> enabled)`, `Pick(int id, int seq, int index)`, `End(int id)`, `Deny(int id, string reason)`; `bool TryParse(string raw, out GroupTalkMsg m)`.
- Kinds: `GTREQ GTASK GTANS GTGO GTCANCEL GTLINE GTMENU GTPICK GTEND GTDENY`.

- [ ] **Step 1: Write the failing tests** `GroupTalkWire_RoundTrips` (every kind encodes then parses back with equal fields; a `Menu` with 3 answers and enabled `[true,false,true]`), `GroupTalkWire_CleansAndCaps` (text with `|` and a newline comes back without them, text over 400 chars is cut to 400, a menu over 8 answers keeps 8), `GroupTalkWire_RejectsBad` (`""`, `"GTGO"`, `"GTGO|x|1|n"`, `"NOPE|1"`, and a `GTMENU` whose count disagrees with its fields all return false).
- [ ] **Step 2:** Run `dotnet run --project tests/PayCore.Tests`. Expected: build error, `GroupTalkWire` is not defined.
- [ ] **Step 3:** Implement `GroupTalkWire.cs` (invariant culture, ids 1..999999999).
- [ ] **Step 4:** Run the tests. Expected: ALL PASS.
- [ ] **Step 5:** Commit: `feat: group talk wire codec`.

### Task 2: `GroupTalkVote`, `GroupTalkGate`, `QuestTalkRules` (pure)

**Files:**
- Create: `GroupTalkVote.cs`, `GroupTalkGate.cs`, `QuestTalkRules.cs`
- Modify: the test csproj (3 includes) and `Program.cs`

**Interfaces — Produces:**
- `enum VoteState { Pending, Go, Cancel }`
- `sealed class GroupTalkVote(int id, ulong starter, string npc, IList<ulong> voters, float now, float answerSeconds)`: `Answer(ulong who, bool yes)`, `Left(ulong who)`, `Tick(float now)`, `VoteState State`, `string Reason` (for example `"LordBoi said no"` or `"LordBoi didn't answer"`, names via a `Func<ulong,string>` passed to the constructor), `Starter`, `Npc`, `Id`, `IList<ulong> Voters`.
- `sealed class GroupTalkLive(int id, ulong starter, string npc, float now)`: `Touch(float now)`, `bool Stale(float now, float silence)`, `void Ended(float now)`, `bool LetsStart(ulong who, float now)` (true while live, and for 15 s after `Ended`).
- `static class GroupTalkGate.Missing(string starterArea, IList<KeyValuePair<string,string>> nameAndArea)` returns null when all match, else `"Everyone needs to be in <area>. Missing: A (X), B (somewhere else)"`. A null area becomes `"somewhere else"`.
- `static class QuestTalkRules.Counts(bool taskKnown, bool taskActive, bool taskDone, bool createNewTask, bool setsActive)`: true if (not done) and (active, or createNewTask and not known, or setsActive and not active).

- [ ] **Step 1: Write the failing tests:**
  - `GroupTalkVote_AllYesGoes`: 2 voters, both yes, gives `Go`.
  - `GroupTalkVote_NoCancels`: one no gives `Cancel`, with Reason "Bob said no".
  - `GroupTalkVote_TimeoutCancels`: Tick at now+30.1 gives `Cancel`, "Bob didn't answer".
  - `GroupTalkVote_LeaverCancels`: `Left(bob)` gives `Cancel`, "Bob left".
  - `GroupTalkVote_IgnoresStrangers`: an answer from a non-voter changes nothing.
  - `GroupTalkVote_StarterGrace`: `LetsStart(starter)` is true live, true 10 s after `Ended`, false at 16 s, and false for anyone else.
  - `GroupTalkVote_ApprovedPassWindow`: covered by `GroupTalkLive.Stale(now, 120)`, which is false at 119 s and true at 121 s after the last `Touch`.
  - `GroupTalkGate_Missing`: all same gives null; one away gives the exact string above.
  - `QuestTalkRules_Counts`: a truth table of the 5 cases (done gives false, active gives true, a new start gives true, already active plus setsActive with nothing else gives true, inactive and not createNewTask and not setsActive gives false).
- [ ] **Step 2:** Run the tests. Expected: build error, types missing.
- [ ] **Step 3:** Implement the three files.
- [ ] **Step 4:** Run the tests. Expected: ALL PASS.
- [ ] **Step 5:** Commit: `feat: group talk vote, map gate and quest talk rules`.

### Task 3: `QuestTalkScan` (game-facing detection)

**Files:**
- Create: `QuestTalkScan.cs`

**Interfaces — Produces:** `static bool QuestTalkScan.IsQuestTalk(InteractableTalk talk, out string title)`, with a cache per (instance id, title) for 5 s; `static string QuestTalkScan.SelfCheck()`.

- [ ] **Step 1:** Dump `ConversationTrigger`/`DialogueSystemTrigger` fields, `DialogueEntry` (`userScript`, `conditionsString`, `currentSequence`/`Sequence`), and `Outputs.outputEvent`'s base type with `dumpfp.ps1`/`dump.ps1`. Expected: field names to use. Ledger them.
- [ ] **Step 2:** Implement:
  - The title comes from `talk.conversationTrigger` (`conversation` field).
  - Read the conversation from `DialogueManager.masterDatabase.GetConversation(title)`.
  - Use the regex `(Relay|Condition)_([A-Za-z0-9_]+)` over every entry's script, conditions and sequence.
  - Relays: match `talk.dialogueRelays[i].relayName`, then walk `outputs[k].OnTrigger` persistent targets (`UnityEventBase.GetPersistentEventCount/GetPersistentTarget`), at most 4 hops and 64 targets. `Relay` → its `outputs`; `EditTask` → `QuestTalkRules.Counts` from `TaskController.instance.allTasks`, and `onTriggered` is followed; a `GameObject`/`Component` target → its `EditTask`/`Relay` components.
  - Conditions: `talk.dialogueConditions[i].name` with a `taskItem` whose task is active counts.
  - Any exception means false, logged once. Each scan logs one Info line: `coop: quest talk scan <npc> <title>: yes/no (<why>)`.
- [ ] **Step 3:** Build: `bash .superpowers/sdd/2026-12-04-recycler-loot-exchange-pay/build.sh`. Expected: 0 Error(s) on both loaders.
- [ ] **Step 4:** Commit: `feat: detect quest talks from dialogue relays`.

### Task 4: Gather, ask, vote, run (`GroupTalkHost`, `GroupTalkClient`)

**Files:**
- Create: `GroupTalkHost.cs`, `GroupTalkClient.cs`, `GroupTalkPrompt.cs`
- Modify: `GuestGateHooks.cs` (`DialoguePrefix`, the three quest refusals), `QuestHost.cs:212,213,235`, `Plugin.cs` (register channel, Tick, OnSceneChanged, Reset, `LobbyVersion`)

**Interfaces:**
- Consumes: Task 1 and Task 2 types, `QuestTalkScan.IsQuestTalk`.
- Produces:
  - `GroupTalkClient.Gate(InteractableTalk talk) : bool` (true = let the talk run).
  - `GroupTalkClient.Approved(string npc) : bool`.
  - `GroupTalkClient.Started(string npc)` / `Ended(string npc)` (from `TalkHooks`).
  - `GroupTalkHost.LetsStart(ulong guest) : bool`.
  - `GroupTalkClient.LiveId : int` (0 if none), `GroupTalkClient.IsStarter : bool`.
  - `GroupTalkHost.Relay(ulong from, GroupTalkMsg m)`.

- [ ] **Step 1:** `GroupTalkClient.Gate`:
  - Pass if not in a lobby, or `Session.Peers.Count == 0`, or `Approved(npc)`.
  - If a request is pending for this NPC, show "Waiting for everyone to answer" and block.
  - If `!QuestTalkScan.IsQuestTalk`, pass.
  - Otherwise keep the `InteractableTalk`, send `GTREQ` to the host (or handle it locally when the host is the starter), show "Asking everyone to join the talk…", and block.
- [ ] **Step 2:** `GroupTalkHost`, one vote or live talk at a time:
  - On `GTREQ`, check: not busy, the NPC lock free (add `TalkHost.HeldBy(string npc) : ulong`, 0 if free), and `GroupTalkGate.Missing` over every lobby member's area (`Session.AreaOf`, the host's `GameRefs.AreaId`). A failure sends `GTDENY` with the reason.
  - Otherwise start a `GroupTalkVote` over everyone but the starter and send them `GTASK`.
  - On `GTANS` call `Answer`. A member-left callback (Tick checking `Session.Peers`) calls `Left`.
  - `Go` sends `GTGO` to all, including the starter, and a `GroupTalkLive` is created. `Cancel` sends `GTCANCEL` to all.
- [ ] **Step 3:** `GroupTalkPrompt`:
  - Shows `ConfirmationNotification` (find with `Object.FindObjectOfType<ConfirmationNotification>(true)`, or `Resources.FindObjectsOfTypeAll`), using `ShowNotification("Group quest talk", "<starter> wants to talk to <npc>. Join the talk? Everyone has to say yes.", "Join", action)`.
  - Yes = the action. No = poll `active` going false without the action, or a Harmony postfix on `OnCancelPressed`.
  - With no notification object, fall back to `CoopPopup` text and auto-No, logged.
  - A watcher with `!GuestSession.InHostWorld` auto-answers No.
- [ ] **Step 4:** The starter, on `GTGO`: set approved = npc for 15 s, then call `talk.Interact()`. On `GTCANCEL`/`GTDENY`, show the reason with `GuestGate.Notice(GuestGate.KindDialogue, reason)`.
- [ ] **Step 5:** Wire up the rest:
  - `DialoguePrefix` calls `GroupTalkClient.Gate` first, for host and guest.
  - The three `QuestStart.Refuse` sites skip the refusal when `GroupTalkClient.IsStarter && GroupTalkClient.LiveId != 0`, and fall through to the forward.
  - `QuestHost` lines 212, 213 and 235 skip the `OnlyHost` ack when `GroupTalkHost.LetsStart(from)`.
  - `TalkHooks.StartPostfix`/`EndPostfix` call `GroupTalkClient.Started`/`Ended`. On end the starter sends `GTEND`, and the host broadcasts it and calls `live.Ended`.
  - The host ends the talk itself when the starter leaves or `Stale(120)`.
- [ ] **Step 6:** Run `bash .superpowers/sdd/2026-12-04-recycler-loot-exchange-pay/test.sh`. Expected: ALL PASS, both loaders at 0 Error(s).
- [ ] **Step 7:** Commit: `feat: group quest talk vote and run`.

### Task 5: Starter capture and watcher mirror

**Files:**
- Create: `GroupTalkHooks.cs` (capture), `GroupTalkMirror.cs` (watcher view)
- Modify: `Plugin.cs` (install, Tick)

**Interfaces — Consumes:** `GroupTalkClient.LiveId/IsStarter`, `GroupTalkWire.Line/Menu/Pick`, `TalkWire.NpcKey`.

- [ ] **Step 1:** Dump `StandardDialogueUI` (`conversationUIElements`, `ShowSubtitleImmediate`), `StandardUISubtitleControls` (panels / `GetPanel`), `StandardUISubtitlePanel.ShowSubtitle`, `StandardUIMenuPanel.ShowResponses`/`MakeButtonsNonclickable`, `Subtitle`/`CharacterInfo`/`Response`/`FormattedText` constructors, and `DialogueController.OnDialogueOpen/OnDialogueClosed` visibility. Expected: the exact members to use. Ledger them.
- [ ] **Step 2:** Capture postfixes on `StandardDialogueUI.ShowSubtitle(Subtitle)`, `ShowResponses(Subtitle, Response[], float)` and `OnClick(object)`. They only send when `IsStarter && LiveId != 0`:
  - `ShowSubtitle` sends `GTLINE` (speaker = `subtitle.speakerInfo.Name`, text = `subtitle.formattedText.text`).
  - `ShowResponses` sends `GTMENU`.
  - `OnClick` sends `GTPICK` with the index of `data` in the last menu.
  - The host relays to watchers. When the host is the starter, it sends directly.
- [ ] **Step 3:** `GroupTalkMirror` on watchers:
  - Open: call `DialogueController.OnDialogueOpen` and `ui.Open()`; set the voice with `SetCharacterSound`/`SetSalsaAudio` from the local NPC (`InteractableTalk.interactableTalks` matched by `TalkWire.NpcKey`).
  - Each line goes to the NPC subtitle panel's `ShowSubtitle` with a built `Subtitle` (empty `DialogueEntry`, `CharacterInfo` NPC type with the NPC transform).
  - A menu goes to the menu panel's `ShowResponses`, then `MakeButtonsNonclickable`.
  - A pick sets `DialogueController.currentResponse` highlight (best effort).
  - Close: `ui.Close()` and `OnDialogueClosed`.
  - Prefixes while mirroring: `DialogueController.CheckDialogueStatus`, `ContinueButton` and `ResponseButtons` return false (skip).
  - Close on `GTEND`, a scene change, a lobby reset, or 120 s silent.
- [ ] **Step 4:** Run `test.sh`. Expected: ALL PASS, 0 Error(s) on both loaders.
- [ ] **Step 5:** Commit: `feat: mirror group quest talks to watchers`.

### Task 6: Ship dtail.8
- [ ] **Step 1:** Set `LobbyVersion = "0.12.2-dtail.8"`. Add a dtail.8 section with checks Q1–Q8 to `pkg/README-dtail.txt`. Append implementation notes to the spec.
- [ ] **Step 2:** Run `test.sh`, then `package.sh`, then build `ObenseuerCoop-0.12.2-dtail.8-with-framework.zip` the dtail.7 way. Expected: zip entries list both loaders and the framework.
- [ ] **Step 3:** Commit: `release: 0.12.2-dtail.8 shared quest talks`. Update the memory file.
