# Shared notes, recipes, packages and glow — design (as built in 0.12.2-dtail.7)

## Why
Guests in the host's area got "not in co-op yet" on 9 collectible kinds. This is the first part of the backlog item "every item syncable".

## Decisions by the user (2026-12-04)
- **Recipes:** everyone learns them. There is one recipe book for the group, which is also where the game keeps it: `RecipeController` is in the host's world save.
- **Notes:** nobody should miss the story. Every player keeps their own journal (`NoteController` is a player entry).

## How it works
- **Notes and recipes are shared by broadcast (`JournalSync`, channel `journal`, codec `JournalWire`).**
  - A postfix on `NoteController.AddNote` sends the note's addressable asset path to every lobby member. A postfix on `RecipeController.AddRecipe(Recipe, bool, bool)` does the same with the recipe id and the learned flag.
  - Receivers add the note or recipe under a guard, so nothing echoes back. Messages that arrive during a load wait until the game is back.
  - Any source counts: picking one up, dialogue, books. So does any player, host or guest.
  - The note object stays in the world for everyone who hasn't picked it up. Picking it up again just opens the note they already have.
- **Packages (`CollectiblePackage`) and Wasteland glow are claimed (`SharedPickups.WayOf == Claim`).**
  1. The guest sends the existing `REQPICK`.
  2. The area authority takes the object out of the world (`ItemHost.PickOther`), answers `ITAKE|req`, and broadcasts `GONE`.
  3. The guest then runs the game's own `Interact` locally, so the items, money or stats land in their own profile.
  - `ITAKE` is resent until acknowledged, like the existing item grants.
  - A glow that respawns is the guest's own local copy, like respawning loot.
- **Still refused:**
  - `CollectibleTaskItem` (quest items): quest state is the host's, so it waits for the shared quest feature.
  - `CollectibleStartPackage`: the new-game box.
  - `FurnitureCollectable`, and packages that carry quest items or furniture: a guest's copy of the furniture inventory isn't kept between joins.

## In-game checks
- **J1:** A guest picks up a note. Every player gets "New note" in their own journal, and the note stays readable on the floor for others.
- **J2:** The host picks up a recipe. A guest can craft it right away, and after rejoining.
- **J3:** A guest picks up a recipe book or sheet. The host and the other guests learn it.
- **J4:** A guest picks up a package. Its contents land in the guest's inventory, and it disappears for everyone else.
- **J5:** Two guests click the same package at the same time. Only one gets it; the other gets "already taken" or "not found".
- **J6:** A guest picks up a glow. The SMV effect applies to the guest only, and the glow is gone for the others (unless it respawns).
