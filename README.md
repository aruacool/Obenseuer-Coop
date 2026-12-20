# Obenseuer Co-op (dtail)

Play Obenseuer with your friends. One player hosts their save, and up to three friends join their world through a Steam lobby.

This is DTail's build of [Obenseuer Co-op](https://github.com/NomadsReach/Obenseuer-Coop), version **0.13.0-dtail**, built on upstream 0.12.2. Downloads are on the [releases page](https://github.com/aruacool/Obenseuer-Coop/releases).

The host's world is the real one. Guests play inside a copy of it, and what they do goes through whoever runs the area they are in. A guest's own saves are never touched. The host keeps each guest's inventory, money and progress, so a guest who rejoins later picks up where they left off.

## What is shared

**Joining and travel**
- Friends-only Steam lobbies of up to 4 players. Accepting an invite opens the lobby, and joining is automatic once the host's world is ready, with one progress bar for the whole join.
- Free roam: players split up and travel on their own. Whoever is first in an area runs it, and areas a guest played in alone keep what happened there.
- When you rejoin a host's world, you are put back where you left.

**Players**
- Other players are shown as characters with their name and chosen look. You see their pose, where they look (up, down and to the side), what they hold, their flashlight beam, smoking, guitar playing and tool swings.
- Sitting on seats, and lying in beds: up to four players can share one.
- `/twerk` dances (three random styles, everyone sees the same one).
- Text chat, players on the map, and a players panel (F9).

**Time and sleep**
- The host's clock and weather. Beds work like Minecraft: time only skips once everyone is lying down. You can also sleep on your own for one real minute, without skipping anyone's time.
- Waiting only speeds up time while everyone is resting.
- Pause for everyone: anyone can pause or resume the whole lobby from the co-op actions beside the Esc menu.
- Crafting takes about 10 real seconds in co-op and never moves the clock. Timed processes can be sped up with `TimerSpeed`.

**The world**
- Building: placing, moving and removing furniture.
- Floor items, coins and containers, with a lock so only one player uses a container at a time. Picked map items and respawning items stay gone for everyone.
- Doors, locks, wall switches, buttons, keypads, signs, lamps, candles and station power. Broken walls, boards and glass stay broken.
- Crafting stations, liquids, machines, the tenement and its renovations, rent and mail.
- Shops, vending machines and furniture shops show the same stock for everyone. A guest trades with their own money.
- Elevators, mine trains, the sauna, floodgates, slot machines and paid gates.
- Death and respawn, plus a separate prison for each player. Dying costs part of your wallet and a couple of random stacks.

**Talks and quests**
- Quests, and what you learn by talking to people (passwords, names, new answers), are shared both ways.
- When someone starts a conversation, a bubble over their head offers to let you watch it. Within 5 m you join it straight away. Doorbells and doorphones send the talk to the player who rings.

## Requirements

- Obenseuer on Steam (game 0.5.19)
- BepInEx 6 (Unity.Mono, x64) or BepInEx 5.4.23 or newer (Mono, x64)
- [Obenseuer Modding Framework](https://github.com/NomadsReach/Obenseuer-Modding-Framework) 0.12.1 **with the save-data fix**: `ObenseuerModdingFramework-0.12.1-savefix.zip` from this fork's releases. On game 0.5.19 the official 0.12.1 counts every save-data load as failed, which breaks containers and machine syncing for guests. The fixed zip is the official 0.12.1 except for that one fix.

Everyone in a lobby needs the same version of this mod. A lobby refuses a player on a different version, including the earlier 0.12.2-dtail builds and the official 0.12.2. Mixing BepInEx 5 and BepInEx 6 players is fine.

## Install

Every player, host and guests:

1. Install BepInEx.
2. Close the game and back up your saves and existing plugin folders.
3. Download both zips from the [latest release](https://github.com/aruacool/Obenseuer-Coop/releases/latest): `ObenseuerCoop-0.13.0-dtail.zip` and `ObenseuerModdingFramework-0.12.1-savefix.zip`.
4. Extract both into the Obenseuer game folder (the one with `Obenseuer.exe`) and allow replacement. The files go into `BepInEx\plugins\ObenseuerCoop\` and `BepInEx\plugins\ObenseuerCore\`. BepInEx loads the DLL that matches your loader.
5. Launch Obenseuer normally through Steam. The title screen shows "Multiplayer 0.13.0-dtail".

## Playing

1. The host opens Multiplayer in the main menu, presses Host lobby and then Invite friends.
2. Friends accept the Steam invite.
3. The host presses Load world and picks a save.
4. Friends join by themselves as soon as the host's world can be sent. If several friends join at once, the host sends the world to them one at a time.

When the host leaves or closes the game, everyone else goes back to the main menu.

### Keys

| Key | What it does |
|---|---|
| F8 | Host a lobby |
| F7 | Leave the lobby (press twice within 4 seconds while in a world) |
| Enter | Open chat, then send and close it |
| T | Open chat |
| / | Open chat with a command started |
| Y / N | Watch or decline a conversation, while its bubble is on screen. A quest vote, which everyone must answer, is a card in the middle. |
| F9 | Co-op players panel while paused. Change look is there and in the pause menu. |
| F8 | In bed or waiting: get up |
| F6 | Host only: ask everyone in other areas to come to you |
| F7 / F8 | When asked to gather: go / stay |
| F7 / F8 | After dying: respawn outside your apartment door / load a save (host) or rejoin the host (guest) |
| F10 | Turn the co-op debug lines in the log on or off |

F8 and F7 can be rebound under Mod Keybinds in the Mods menu, which opens from the Mods button under Options in the Esc menu. The chat keys are in the config file.

### Chat commands

| Command | What it does |
|---|---|
| `/help` | Lists the commands |
| `/me text` | An action line |
| `/pay name amount` | Sends OC to a player. Add `rm` to send RM. |
| `/mute name`, `/unmute name` | Hides or shows a player's lines on your own screen |
| `/clear` | Clears your chat |
| `/twerk` | Dances. Type it again or move to stop. |

## Settings

These are in `BepInEx\config\obenseuer.coop.cfg`.

| Setting | Default | What it does |
|---|---|---|
| `[Co-op] TimerSpeed` | 1 | Speeds up timed processes: upgrades, station crafting, furniture blueprints and plant growth. The host's value applies to everyone. 1 is normal speed. |
| `[Co-op] DeathMoneyPercent` | 20 | Share of your wallet (OC and RM) lost when you die in co-op. The host's value applies to everyone. 0 turns it off. |
| `[Co-op] DeathItemsLost` | 2 | Random inventory stacks (pockets and bags, not worn clothes or keys) lost when you die in co-op. The host's value applies to everyone. 0 turns it off. |
| `[Coop] SendLook` | true | Sends your character's look to the other players. |
| `[Map] ShowOtherPlayers` | true | Shows the other players on the map. The host is shown in gold. |
| `[Chat] OpenKey` | T | Also opens chat, next to Enter. |
| `[Chat] OpenKeyAlt` | / | Opens chat with a slash already typed. |
| `[General] ClockSnapMinutes` | 5 | Guests only: if the clock drifts from the host's by more than this many game minutes, it jumps straight to the host's time. |
| `[General] ClockSmoothSeconds` | 2 | Guests only: how quickly a smaller clock drift is smoothed out. |
| `[Debug] Enabled` | true | Writes co-op details to the log. |
| `[Debug] ToggleKey` | F10 | Turns the debug lines on and off in game. |
| `[Debug] RecordCensus` | true (test builds) | Measures every saved object of the area you run and writes `BepInEx\coop-census\<area>.csv`. Turn it off if it costs frames. |

The log is in `BepInEx\logs\obenseuer.coop.log`. If something goes wrong, please send it from every player.

## Known limits

- Thunder is rolled separately on each machine, so it can differ between players.
- A guest plays in a copy of the host's world. After leaving, your own save is exactly where you left it, its clock included.
- A bank or shop alarm set off by a guest's keypad code is charged to the player running that area.
- `README-dtail.txt` in the mod zip lists each build's changes, and which ones have not been tested by two players in the game yet.

## Building from source

The mod's code is in `src/`, the tests in `tests/` and the design notes in `docs/`. You need the .NET SDK and the game with BepInEx and the Obenseuer Modding Framework installed.

    dotnet build -c Release

That builds the BepInEx 6 version to `bin\`. For BepInEx 5:

    dotnet build -c Release -p:Loader=BepInEx5

That one goes to `bin\be5\`.

The build looks for the game in the default Steam folder. Set it with `-p:GameDir=...`, the `OBENSEUER_DIR` environment variable, or a `GameDir.user.props` file in the repo root.

## License

MIT, see [LICENSE](LICENSE).
