# Shared quest talks — design (target 0.12.2-dtail.8)

## Why
Quests are the story of the game, and the group wants to experience them together, not have one player read the dialogue while the others watch a quest pop into their journal. The user's own words: quests should "require everyone to be in the same map firstly, then trigger a request of yes no to every player of starting the quest, and the dialogue pops up for everyone, synced, the person who started the quest chooses the dialogue options and everyone gets to see + hear them together".

## Decisions by the user (2026-12-04)
- **Which talks are group talks:** a talk that can start a quest, plus later talks that move that quest forward. Vendors, shops and small talk stay solo.
- **Someone says No (or doesn't answer in 30 seconds):** nobody starts it. The talk is cancelled for everyone, and the starter is told who said no.
- **How the others see it:** a copy of what the starter sees, in the game's own dialogue box, with the NPC's voice. Only the starter runs the real conversation, so quest changes, items and money happen once.
- **Who can start one:** any player, not only the host. This follows from "the person who started the quest chooses the dialogue options".

## Goals
- G1. Before a group talk starts, every player in the lobby is on the same map as the starter. If not, the starter is told who is missing and where they are, and nothing starts.
- G2. Every player gets the game's own Yes/No box (`ConfirmationNotification`) naming the starter, the NPC and that it's a quest talk. The starter's own answer is implied.
- G3. All Yes → the starter's talk opens, and at the same moment a copy opens for everyone else. Lines, speaker names, the voice blips (`VoiceTypewriterEffect` with the NPC's `RandomAudio`) and the answer list show for everyone.
- G4. Only the starter can continue or choose answers. The others see which answer was picked.
- G5. When the starter's talk ends (normally, by leaving, by disconnecting, or by a map change), everyone's copy closes and their controls come back.
- G6. A quest started or advanced in a group talk counts for the whole group through the existing quest sync. A guest starter is allowed to start it (today `QuestStart.Refuse` blocks guests).

## Non-goals
- Shared shop, trade or vendor talks; barks; NPC small talk.
- Replaying camera moves, NPC gestures and animations on the others' screens. They happen in the starter's game only. The NPC's lips may still move if SALSA follows the voice locally.
- A voting UI with names and live tallies. The Yes/No box is enough; the starter gets a short result message.
- Letting a watcher leave a group talk halfway. They are in it until it ends; the timeouts below make sure it always ends.

## Anti-goals (would make this a failure even if it works)
- Double rewards, double quest steps or double item hand-ins because more than one game ran the talk's effects.
- A watcher stuck with frozen controls after the starter crashes, leaves or changes map.
- An invite popping up for vendors or chit-chat.
- A solo player, or a lobby of one, seeing any change at all.

## How it works

### 1. Is this a quest talk? (`QuestTalkScan`)
Before the game opens a talk the player started (`InteractableTalk.Interact` → `StartDialogue("")`), the mod works out which conversation will play and scans it:
- The title is `ConversationTrigger.conversation` on the NPC (or the `dialogue` argument when the game passes one).
- Read the conversation from `DialogueManager.masterDatabase` and collect every `Relay_<name>` and `Condition_<name>` call in its entries' Script, Conditions and Sequence text.
- Match them to the NPC's own `InteractableTalk.dialogueRelays` (`RelayDialogue.relayName`) and `dialogueConditions` (`DialogueCondition.name`).
- Follow each relay's outputs (`Outputs.output.OnTrigger`, a UnityEvent) through their persistent targets, at most 4 hops deep: a `Relay` target is followed into its own outputs, an `EditTask` target is checked, and an `EditTask.onTriggered` relay is followed too.
- It is a quest talk if any `EditTask` reached would either start a task the group doesn't have yet (`createNewTask`, or `taskStatus == Active` on a task that isn't active) or change a task that is active now (objective, counter or status). A `DialogueCondition` whose `taskItem` belongs to an active task also counts (handing in quest items).
- Tasks that are already finished or failed don't count, so an NPC whose quest is done goes back to solo talk.
- The result is cached per NPC and conversation for a few seconds, so the yes/no and the real start use the same answer.

A missed quest talk (wired some other way) just plays solo, with the quest synced as it is today. That is the accepted cost.

### 2. Gather and ask (`GroupTalk`, channel `grouptalk`)
- A lobby of one, or a talk that isn't a quest talk: nothing changes.
- The starter's game blocks its own talk and asks the host: `GTREQ|req|npc|title` (the host asks itself when it is the starter).
- The host is the coordinator, because it already owns quest state and the per-NPC talk locks (`TalkHost`). It checks:
  - No other group talk is running.
  - The NPC's talk lock is free.
  - Every lobby member's presence area (`Session.AreaOf`, and the host's own `GameRefs.AreaId`) equals the starter's area.
  - On a failure the starter gets a reason, for example "Everyone needs to be in O Market. Missing: LordBoi (Tenement)".
- On success the host takes the NPC's talk lock for the starter, then sends `GTASK|id|starter|npc|label` to everyone but the starter. Each of them shows the Yes/No box.
- Answers come back as `GTANS|id|1/0`. A closed box, a No, the starter's own cancel, a member leaving, or 30 seconds without an answer all count as No.
- All Yes → `GTGO|id` to everyone. Any No → `GTCANCEL|id|reason` to everyone. The starter sees "LordBoi said no" (or "...didn't answer"), and the lock is released.

### 3. Run and mirror
- **Starter:** on `GTGO` the starter's game runs the real talk (the blocked `Interact`, replayed with a pass flag). While it runs, postfixes on the dialogue UI send what the starter sees, all on `grouptalk` and all reliable:
  - Each line: `GTLINE|id|seq|speaker|npcKey|text`. The speaker name is the one shown on screen.
  - Each answer menu: `GTMENU|id|seq|n|text1|en1|...`.
  - Each chosen answer: `GTPICK|id|seq|index`.
  - The end: `GTEND|id`.
  - These are sent to the host, which relays them to the watchers. The host is also a watcher when it isn't the starter.
- **Watchers:** on `GTGO` they open a mirror view.
  - They force the game's dialogue box open the way `DialogueController.OnDialogueOpen` does (controls off, canvas on). They keep `CheckDialogueStatus` from closing it while no local conversation is active.
  - They set the NPC's voice (`SetCharacterSound(talk.characterSound)`, plus SALSA if found) from their own copy of the NPC, found by `TalkWire.NpcKey`.
  - Each `GTLINE` and `GTMENU` is shown through the dialogue UI's own subtitle and response panels, so it types out with the voice.
  - Watchers can't press continue or pick an answer (prefixes on `DialogueController.ContinueButton` and `ResponseButtons` while mirroring, and the response buttons are not clickable). `GTPICK` highlights the chosen answer briefly before the next line.
  - On `GTEND`, a map change, the host leaving, or 120 seconds with no message, the mirror closes the way `OnDialogueClosed` does.
- **Quest permission:** while a group talk is running for a guest starter, `QuestStart` lets that guest's quest starts through. They are forwarded to the host by the existing `QuestGuest.ForwardEdit`/`ForwardStatus` path instead of being refused. Everything else about quest sync stays as it is.
- **Ending:** the existing talk-end hook (`TalkHooks.EndPostfix`) sends `GTEND`, and the host releases the lock. If the starter disconnects or changes map, the host ends the group talk itself and sends `GTEND`.

### 4. Pure, testable parts
- `GroupTalkWire`: encode and parse for every message, with field limits and `|` and newline cleaning like `TalkWire`.
- `GroupTalkVote`: the host's yes/no state for one request. It tracks members, answers, a deadline, the leaver rule and the result (`Pending`, `Go`, `Cancel(reason, names)`).
- `GroupTalkGate`: the same-map check, given the starter's area, each member's area and their names. It returns OK or the "Missing: ..." text.
- `QuestTalkRules`: the "does this EditTask count" decision, from plain inputs (createNewTask, target status, current status known or not).

## In-game checks
- **Q1:** Two players on the same map. One talks to a quest giver. The other gets the Yes/No box; Yes, Yes → both see the same lines, hear the voice, and only the starter can pick answers. The quest lands in both journals once.
- **Q2:** Same, but the other says No → the talk doesn't open, and the starter sees who said no. Waiting 30 seconds without answering does the same.
- **Q3:** One player on another map → the starter sees "Everyone needs to be in ..." with who is missing. No box pops up for anyone.
- **Q4:** Talking to a vendor or a random NPC with no quest → solo talk, no box, as today.
- **Q5:** A guest starts a group quest talk → the quest starts for the group (no "only the host can start quests" message).
- **Q6:** The starter quits the game mid-talk → watchers' dialogue closes within a few seconds and they can move again.
- **Q7:** A follow-up talk (handing in a quest item or reporting back) → group talk; the quest advances once and the item is taken only from the starter.
- **Q8:** Solo play, or a lobby of one → nothing changes.

## Left to the builder
- Exact Harmony targets in PixelCrushers (`Assembly-CSharp-firstpass`): which dialogue UI class the game uses, and its `ShowSubtitle`, `ShowResponses` and `OnClick`, or `ConversationView` instead. Check with the Cecil dump first.
- How to build the watcher's `Subtitle` and `Response` objects (an empty `DialogueEntry`, `FormattedText.Parse`), or show text another way if the UI needs a live conversation. Found while checking: the game's UI classes are PixelCrushers `StandardDialogueUI` (in `Assembly-CSharp-firstpass`). `StandardUIResponseMenuControls.ShowResponses` reads `DialogueManager.conversationModel`, which is null with no conversation running. So the watcher should drive the panels directly (`StandardUISubtitlePanel.ShowSubtitle`, `StandardUIMenuPanel.ShowResponses`) instead of going through `DialogueManager.dialogueUI`. The voice is the game's `VoiceTypewriterEffect` (a TextMeshPro typewriter whose `currentAudio` comes from `DialogueController.SetCharacterSound`), so it plays as the text types, with no conversation needed.
- Message sizes: long lines may need splitting; the existing net layer's limit decides.
- Copy for the Yes/No box and the messages, in the same tone as the existing `CoopPopup` text.

## Calls I made (not asked)
- The host coordinates every group talk, even when a guest starts it, because the host already owns quest state and talk locks.
- 30 seconds to answer; 120 seconds of silence ends a mirror.
- Watchers can't leave a group talk halfway (see Non-goals).
- One group talk at a time in the lobby.

## As built in 0.12.2-dtail.8 (differences from the design above)
- **The Yes/No box is the mod's own** (`GroupTalkPrompt`, styled like `CoopAlert`, Y joins and N declines, with buttons too). The game's `ConfirmationNotification` only exists inside shop screens (`ShopBaseUI.notification`), which may be inactive.
- **`Condition_` calls are not used for detection.** `TaskItem` has no link to its task. Hand-ins fire relays with `EditTask` anyway. Each dialogue entry's own `onExecute` UnityEvent is scanned too.
- **The group id is the starter's random request id.** The host runs one vote or talk at a time.
- **Gate:** `GroupTalkClient.Gate` runs first in `GuestGateHooks.DialoguePrefix` (the `InteractableTalk.Interact` prefix), for both host and guests. An approved NPC passes for 15 s, which covers a guest's extra `TREQ`/`TOK` round trip.
- **Capture:** postfixes on `StandardDialogueUI.ShowSubtitle`/`ShowResponses`, and a prefix on `OnClick`. Player lines are sent with an empty NPC key.
- **Mirror:** lines and answers are drawn on `defaultNPCSubtitlePanel`/`defaultPCSubtitlePanel`/`defaultMenuPanel` with built `Subtitle`/`Response` objects. If the menu can't be drawn, the answers are shown as one line instead. A picked answer is shown as a player line, and an identical echoed player line is skipped.
- **Quest permission:** `GroupTalkClient.StarterMayStart` (guest side) and `GroupTalkHost.LetsStart` (host side, live plus 15 s grace) lift "only the host starts quests" for the starter only.
