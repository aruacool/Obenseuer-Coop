# Pick an NPC body — design (target 0.12.2-dtail.11)

## Why
The user wants each player to be able to look like one of the game's NPCs to the others, picked from a co-op screen. A character creator with new features would be its own project, so this only reuses the game's NPC bodies.

## Decisions by the user (2026-12-05)
- Pick from the game's NPC bodies (not a new character creator).
- A picker shows up the first time you are in co-op on a save, so you choose right away instead of finding it in settings.

## How it works
- **NPCs:** the game's `CharacterDatabase.Characters` (each a `Character`, built from the same sliders and clothing slots as the player). Listed by full name, with the job when it has one, sorted by name, with a search box.
- **The picker:** a co-op window with "My own character" first, then the NPC list, and a Confirm button. While it is open the mouse is free and the player cannot move (`GameController.ControlsDisabled`, as the co-op chat does).
- **When it shows:** once per save, the first time this player is in it with co-op: a guest when they are in the host's world; the host when a guest is in its lobby. The choice is remembered per save on this player's PC (`BepInEx/config/obenseuer.coop.bodies.txt`): a guest's save is the host plus the host's world id (the guest's local co-op folder name), the host's save is its save folder.
- **Changing later:** a "Change look" button next to "Co-op players (F9)" in the pause menu opens the same picker (my call, so a pick is never stuck).
- **What others see:** the look message becomes `NPC|<id>`; every other player dresses this player's puppet with a copy of that NPC (`Instantiate(character)`, then `Appearance.LoadCharacter`). A copy, because the game writes the body back into the character it loads. "My own character" sends the normal look, as today.
- **First person:** unchanged; nobody sees their own body.

## Non-goals
- New character creator features, or changing your own character's look in co-op.
- NPCs whose body is not built from this system (if any).

## In-game checks
- **B1:** A guest joins a save for the first time → the picker opens; choosing an NPC → the host sees the guest as that NPC.
- **B2:** The same guest rejoins → no picker, still the NPC.
- **B3:** Pause → "Change look" → "My own character" → the others see the guest's own character again.
- **B4:** The host's picker opens the first time a guest is in its lobby on that save; the guest sees the host as the chosen NPC.
