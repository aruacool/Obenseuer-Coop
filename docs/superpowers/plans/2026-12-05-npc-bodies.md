# Pick an NPC body — implementation plan
> Executed inline (superpowers:executing-plans). Spec: docs/superpowers/specs/2026-12-05-npc-bodies-design.md
Global: C# 5, net472, TreatWarningsAsErrors; lobby `0.12.2-dtail.11`; branch `feature/npc-bodies`.

### Task 1: Pure parts + tests
- `NpcLookText.Text(id)` → `NPC|id`; `TryParse(text, out id)` (id ≥ 0, nothing else).
- `BodyChoices.Parse(text)` / `Format(dict)`: one `key<TAB>choice` per line; choice `own` or `npc:<id>`; `IsValid(choice)`, `NpcOf(choice, out id)`.
- `NpcList.Filter(entries, query)`: case-insensitive contains on name or job, sorted by name.
- Tests: `NpcLookText_*`, `BodyChoices_*`, `NpcList_Filter`. test.sh → ALL PASS.
### Task 2: Puppets wear NPC bodies
- `Look.Npc` (-1 = none); `Look.Parse` accepts `NPC|id`; `Puppet.ApplyLook` → `NpcBody.Apply(ap, id)` for NPC looks; `AppearanceSync.Local` sends `NPC|id` when this player picked one.
### Task 3: Picker
- `BodyPick` (choice per save, store file, when to show), `BodyPicker` (IMGUI window, controls held), `CoopUi` draws it and the "Change look" button; Plugin tick/reset.
### Task 4: Ship dtail.11.
