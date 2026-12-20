# What Obenseuer saves, and what co-op syncs

Date: 2026-12-20. Branch: `feature/coop-phases`. Research for the live area copies design
(`2026-12-19-coop-prediction-design.md`, Part B). Game version 0.5.19.

Sources: the game's `Assembly-CSharp.dll` (read with Mono.Cecil), the framework's `ObenseuerCore.dll`, and one
single-player character's 38 save files (read-only copies; no save data is in this repository).

## How the game saves

- **One file per area, plus one world file.** A save slot holds `<area>.tnmt` for every visited area, `Globals.tnmt`
  (the world and the player), `Globals.dialogue` and `Info.tnmt`.
- **Plain JSON, one record per object.** Every file is
  `{"SaveName","LevelName","NewlevelEntrypoint","CharacterName","Date","ApplicationVersion","Data":[...]}`
  (`SaveController/SaveDataHeader`). `Data` is a list of `{"GUID": "<object id>", "Data": {..., "$type": "<class>"}}`
  (`SaveController/ObjectDataHeader`, which also has `Persistent`, unused in these files).
- **Who writes a record.** Every class that derives from `SavableScript` and calls
  `SaveController.SerializeData(this, global, ...)` from one of its save steps. 155 classes do; 46 always write to the
  world file, 93 to the area file, 16 decide per object (a `global` field).
- **Which fields are saved.** FullSerializer rules in `SaveController.GetFieldRule`: every public field unless it has
  `[fsIgnore]`, plus private fields that have `[fsProperty]`.
- **Save steps.** Almost every class saves in `OnSavingGame`. Six use another step, so a capture must call that step:
  `DestructibleList` (`OnSavingGameDestructibleList`), `FurniturePlaceable` and `TenementUpgradeCleanupArea`
  (`OnSavingGameLatePrimary`), `FurnitureManager` and `GrowingSpot` (`OnSavingGameTertiary`), `BuildingSystem`
  (`OnSavingGameSecondary`, world), `Achievements` and `NPC.NPCDirector` (`OnSavingGameSpecial`, world),
  `ItemsUIPanel` (`OnSavingGameLatePrimary`, world).
- **The framework's per-object capture** (`ObenseuerCore.SaveData.Capture`) swaps in an empty
  `SaveController.tempSavedata_*` list, calls `OnSavingGame`, takes the entry with the object's GUID and serializes
  it with `SaveController.Serialize`. So it covers every class except the six above.
- **Cross-record references (the trap).** FullSerializer numbers shared objects with `"$id"` and points at them with
  `"$ref"`, and the numbering runs across the **whole file** (ids in the hundreds appear inside single records).
  555 records in the sample are nothing but `{"$ref": "<id>"}`. A record can't be swapped on its own. Its ids have to
  be renumbered so they don't collide with the rest of the file, and anything another record points into has to be
  copied out first. `GuestSplice`/`SpliceIds` already do both for the world file and can be reused.

## Size

- Sample: 38 files, 156 record types. The biggest area, `Open Sewer Mines`, is 12.8 MB with 14,217 records.
- In that file, ore rocks (`WorkableResourceSource`, 5,790 records) are about 10 MB, 70% of the file. `Relay` has
  6,073 small records (logic that remembers it fired). Next come `Storage` (194 records, 1 MB) and `CollectibleItem`
  (301 records, 0.7 MB).
- So a sync has to send changed records, not whole files, and has to scan the big, rarely-changing types slowly.

## The things you asked about

| Thing | Where it's saved | Live sync in the mod today | Reaches other players' copies today |
|---|---|---|---|
| Items lying in the world (dropped, thrown, spawned) | `DestructibleList.prefabs` in the area file: prefab path, position, rotation, and the `ItemStack` (item id, amount, metadata) | `ItemHost`/`ItemGuest` (pickups, drops, the manifest), while someone is in the area | Only with the next ticket |
| Map items someone picked up | `DestructibleList.DestroyedGuids` | same | Only with the next ticket |
| Minecart position and speed | `TrackTrain` (position on a track segment, speed, target speed, axles, couplers); `Minitrain` (`isOn`, `playerUsing`) | `TrainHost`/`TrainGuest`, host only (the known "host in the same area" limit) | Only with the next ticket |
| Minecart fuel | `MinitrainFuelTank.currentFuelAmount` | `MachineSync` (`MFUEL`/`MTANK`), while someone is in the area | Only with the next ticket |
| Minecart loaders | `MinitrainWagonLoader` (stock, direction, active) | **none** | Only with the next ticket |
| Track switches | `MinitrainSwitch.currentBranchIndex` | `TrainHost`/`TrainGuest` | Only with the next ticket |

The pattern holds across the board. The mod already syncs most things live while players share an area. What's
missing is getting that state into other players' copies of the area, and the 51 record types with no live sync at all.

## Saved, with no live sync

51 record types in the sample (39 area, 12 world) have no mod code at all. A few more classes that write records had
none in the sample and are listed too.

- **Moved or shown objects:** `PersistLocation` (70, objects that keep where they were moved),
  `GameObjectStateSave` (127, objects shown or hidden by story events), `FurnitureSurfaceArea` (57), `RotateObject`,
  `TarpDoor`.
- **Triggers that remember they fired:** `TriggerMultiple` (184), `TriggerMultipleTrain` (24), `LandmarkTrigger`,
  `OsratTrigger`, `TrespassingArea`, `SoundscapeTrigger`, `TriggerAutosave`.
- **Scripted logic:** `logic_branch` (49), `logic_branch_listener`, `logic_state`, `logic_gauge`, `Logic_gate`,
  `Logic_math`, `Logic_Sequence`, `Logic_storage_transfer`, `logic_receipt_maker`, `CounterRelay`, `DateRelay`,
  `RelayTaskStatus`, `RelayRandom`, `RelayRandomValue`, `RelayDialogueVariable`, `RelayPlayerDistance`,
  `DialogueConditionStatus`, `RandomAudioPlayer`.
- **Machines and places:** `MinitrainWagonLoader`, `TrackTrainSpeedRelay`, `Autofarm`, `AnimalBreeder`,
  `BatteryPowerSource`, `GasStation`, `SaunaCooling`, `Drone`, `SurveilanceCamera`, `point_radiation`, `HotelRoom`,
  `Hotel`, `Doctor`, `SleepEventController`, `RatFightArena`, `TenementUpgradeCleanupArea`.
- **World file, shared, no sync:** `NPC.NPCDirector`, `GlobalState`, `RelationshipController`, `StartManager`,
  `JanitorController`, `LegalServicesController`, `InvoiceController`, `BlackoutController`, `AnimalController`,
  `FurnitureBlueprintController`, `ItemsUIPanel`, `DialogueCommonMethods`. Some of these are per-player in practice
  (`GuestSplice.RemoveGuids` keeps relationships, invoices and legal services each player's own).

## Never mirrored: each player's own

The world-file records in `GuestSplice.RemoveGuids` (identity, stats, inventory, hands, money, crime, notes, the
character slots, effects, tutorial, bags, relationships, mail, invoices, legal services) and `SeedGuids` (map,
subscriptions) belong to each player, and the live copies never overwrite them.

## What this means for the design

1. **A generic record sync covers everything at once.** The game already turns every saved object into one JSON
   record keyed by its GUID. So the area's authority can capture records with the game's own save code, hash them,
   and send only the changed ones, and every player patches their copy of the area. That reaches all 93+16 area
   types, including the 51 with no live sync, without writing a sync per type.
2. **Live apply stays selective.** Patching a file nobody has loaded is safe. Pushing a record into a loaded,
   running object is not safe for every class. So corrections to a loaded area go through the existing live syncs,
   or `SaveData.ApplyByGuid` for an allow-list of classes checked one by one. Anything else gets fixed in the file
   and is right after the next load.
3. **Hashes must ignore `$id` numbering.** The same object gets different ids in a live capture and in the game's
   own file. Records are hashed in a canonical form: ids renumbered from 1 in order, and outward references copied in.
4. **Time-advancing fields need measuring first.** Plants, growing spots and storages carry `savedTimeAndDay` and
   ages that change on their own. On load the game catches up from the saved time, so a copy with an older time is
   not wrong. A measuring build finds which fields change with nobody touching them, before any of them are left
   out of the "changed" test.

## Full list (156 record types in the sample save)

"Mod code that touches it" means a mod file names the class or one of its base classes. That shows where a sync
probably lives, not that the sync is complete.

| Record type | Saved in | Records | Saved data (main fields) | Mod code that touches it |
|---|---|---|---|---|
| `Storage` | both | 1839 | savedTimeAndDay, _Lock, LockOnExit, StorageSettings, powerOff, storageSlots | ContainerGuest, ContainerGuestLock, ContainerGuestRevert, ContainerGuestTrade |
| `WorkableResourceSource` | area | 5867 | savedTimeAndDay, owner, permissionToTake, currentStock, useSpawnInfo, spawnSettings | Harvest, InteractableGuard, CombatSync, WorldBreak |
| `CollectibleItem` | area | 1620 | savedTimeAndDay, DisableSpawnItem, owner, dontAddToDestructibleList, prefabPath | GuestServe, InteractableGuard, ItemGuest, ItemGuestRoam |
| `Relay` | area | 8497 | global, firedOnce | CoopChat, DoorSync, DynamiteSync, GroupTalkHost |
| `manufacturing` | area | 250 | owner, PermissionToTake, On, broken, _Power, PowerConsumptionIdle | CraftGuest, CraftHooks, CraftHost, CraftPace |
| `grow` | area | 158 | savedTimeAndDay, ownerId, PermissionToTake, Age, Paused, Rotting | InteractableGuard, PlantPick, PlantWire, StationState |
| `CollectibleItemSpawner` | area | 1228 | spawnedList, spawnPositions, spawnRotations, savedTimeAndDay, spawnSettings, initialized | ItemHost, DoorSyncScan |
| `Growing` | area | 147 | owner, PermissionToTake, On, broken, _Power, PowerConsumptionIdle | CraftHooks, InteractableGuard, PlantPick, StationState |
| `FurnitureShop` | area | 4 | savedTimeAndDay, currentOcMoney, currentRmMoney, restockedDay, timeToRestock, initialized | InteractableGuard, TradeState, GuestGateHooks, ShopGuest |
| `FurniturePlaceable` | area | 830 | furniture, meta, cantTake, managerGUID, parentGUID, childFurnitureGUIDs | BuildGuestMove, BuildGuestRecon, BuildHooks, BuildHost |
| `Door` | area | 378 | savedAngles, savedPosition, saved, allowStopPosition, State, _Lock | DoorSync, DoorSyncScan, InteractableGuard, RelayAllow |
| `RecipeController` | world | 1 | collectedRecipes, learnedRecipes | JournalSync |
| `Button` | area | 343 | toggleMessage, pressMessage, unpressMessage, _Lock, PressedIn, PlayerCanUnpress | BodyPicker, CoopAlert, CoopMenu, CoopPlayersPanel |
| `InteractableChair` | area | 651 | disableStopSit, playerSitting, playePosition, entryPosition, entryRotation, cameraMoveToPosition | Emote, EmoteView, InteractableGuard, SeatLoad |
| `TenementController` | world | 1 | general, apartments, currentContractor, resourceStorageSnapshotsByContractor, allResidents, evictedResidents | RenovationApplyGame, RenovationGuard, RenovationGuestFlow, RenovationHostFlow |
| `LiquidStorage` | both | 171 | savedTimeAndDay, minDispenserAmount, StorageOwner, PermissionToTake, _Lock, LockOnExit | InteractableGuard, LiquidSync, LiquidSyncLease, UnsharedHooks |
| `DestructibleList` | area | 35 | DestroyedGuids, prefabs | ItemGuestRoam, ItemWire, WorldShipDefer |
| `TaskItemsManager` | world | 1 | taskItems | BuildGate, BuildGuestRecon, BuildRecon, GuestSplice |
| `EditTask` | area | 484 | triggered | GuestGateHooks, QuestHooks, QuestHost, QuestTalkScan |
| `Breakable` | area | 210 | strength, repairAfterTime, _damage, _direction, _point, _originalstrength | WorldBreak, WorldBreakWire, CombatSync, Harvest |
| `GrowingSpot` | area | 667 | savedPlant, ConstrainSize | StationState |
| `FurnitureManager` | area | 27 | isActive, placedFurniture, upgradeOriginsChecked, placedFurnitureGUIDS | BuildGate, BuildGuest, BuildGuestRecon, BuildHooks |
| `NPC.NPCDirector` | world | 1 | - | **none** |
| `DoorChangelevel` | area | 163 | _Lock | DoorSync, DoorSyncScan, InteractableGuard, GuestSaveHooks |
| `Track_Segment` | area | 411 | Branches, activeBranchIndex, activePreviousSegment, maxSpeed | TrainGuest, TrainHost |
| `FurnitureBlueprintController` | world | 1 | spawnedBlueprints | **none** |
| `TimeOfDayAzure` | world | 1 | savedTimeAndDay, dayLenghtInMinutes, timeSpeedOverrideFactor, currentOverrideSkyProfile, dayCounter, startTimeAndDay | ClockStep, CraftPace, EffectWatch, GuestSplice |
| `TaskController` | world | 1 | allTasks, anyStatusTasksIds, activeTasksIds, failedTasksIds, abandonedTasksIds, finishedTasksIds | GuestGateHooks, QuestGuest, QuestGuestFlow, QuestHooks |
| `Generator` | area | 23 | owner, PermissionToTake, On, broken, _Power, PowerConsumptionIdle | InteractableGuard, ContainerGuestRevert, ContainerHooks, ContainerHost |
| `NPCInfo` | area | 81 | savedTimeAndDay, policeActivity, robberActivity, changeLevelEntrypointName | TenantActions |
| `manufacturingProcess` | area | 16 | owner, PermissionToTake, On, broken, _Power, PowerConsumptionIdle | CraftHooks, CraftPace, InteractableGuard, StationState |
| `SetAnimatorValue` | area | 246 | floatValue, boolParmeterNames, saveAnimatorState, stateAnimationName, saveAnimatorStateValue, animatorSpeed | RelayAllow |
| `TriggerMultiple` | area | 184 | triggerDisabled, outputs, triggeredOnceEnter, triggeredOnceExit, triggeredOnceStay, triggeredOnceAllExit | **none** |
| `BuildingSystem` | world | 1 | availableFurnitures, availableFurnituresGUIDS, inBuildingArea, updateColorDisabled, rotationMode, rotationModeCooldownTest | BuildGate, BuildGuest, BuildGuestMove, BuildGuestRecon |
| `Logic_storage_transfer` | area | 8 | Source, Target, on, secondsPerItem, transferFullStacks, stopWhenAllTransfered | **none** |
| `StartManager` | world | 1 | selectedSelections | **none** |
| `InteractableDynamiteCone` | area | 231 | dynamitePlaced, detonated | DynamiteSync, InteractableGuard |
| `LightTurnOffOn` | area | 433 | on, noPower | DoorSync, DoorSyncScan, LampSync, RelayAllow |
| `(`$ref` to another record)` | area | 555 | - | **none** |
| `Achievements` | world | 1 | achievements | Session |
| `FurnitureTrash` | area | 404 | - | StashStore |
| `Toilet` | area | 60 | disableStopSit, playerSitting, playePosition, entryPosition, entryRotation, cameraMoveToPosition | InteractableGuard, Emote, EmoteView, SeatLoad |
| `WastelandGlow` | area | 47 | savedTimeAndDay, DisableSpawnItem, owner, dontAddToDestructibleList, prefabPath | InteractableGuard, ItemHooks, SharedPickups, Harvest |
| `NoteController` | world | 1 | notes, currentNoteIndex | GuestSplice, JournalSync |
| `RotateObject` | area | 56 | savedRotation, rotateAngle, rotateSpeed, currentStillTime, rotateDisabled, reverse | **none** |
| `SoundscapeTrigger` | area | 208 | currentSoundscape | **none** |
| `FurnitureBlueprintSpawner` | area | 45 | spawnedList, spawnPositions, spawnRotations, savedTimeAndDay, spawnSettings, initialized | DoorSyncScan |
| `CollectibleCoin` | area | 35 | savedTimeAndDay, DisableSpawnItem, owner, dontAddToDestructibleList, prefabPath | InteractableGuard, ItemGuest, ItemGuestRoam, ItemHooks |
| `PrefabSpawner` | area | 42 | spawnedList, spawnPositions, spawnRotations, savedTimeAndDay, spawnSettings, initialized | DoorSyncScan |
| `GlobalState` | world | 1 | state | **none** |
| `MinitrainWagonLoader` | area | 3 | active, direction, wagonType, trainMaxSpeed, secondsPerItem, owner | **none** |
| `VendingMachine` | area | 19 | savedTimeAndDay, Trader, sellableItems, spawnSettings, initialized | InteractableGuard, VendGuest, VendHooks, VendHost |
| `InteractableShower` | area | 56 | savedTimeAndDay, showerOn, waterOn | InteractableGuard, InteractableState |
| `Trade` | area | 16 | savedTimeAndDay, isInteractable, traderMoneyAmountMin, traderMoneyAmountMax, currentMoney, traderMoneySpawnSettings | ContainerGuest, ContainerGuestTrade, GuestGateHooks, InteractableGuard |
| `PersistLocation` | area | 70 | local, pos, rot, sca | **none** |
| `Dishwasher` | area | 4 | owner, PermissionToTake, On, broken, _Power, PowerConsumptionIdle | InteractableGuard, CraftGuest, CraftHooks, CraftHost |
| `TrackTrain` | area | 17 | currentPosition, active, train, braking, currentSpeed, targetSpeed | TrainGuest, TrainHooks, TrainHost, TrainWire |
| `Inventory` | world | 1 | slotAmount, characterSlotAmount, GiveStartingItems, _savingSlots, _savingCharacterSlots | ContainerGuestRevert, GuestProfile, GuestServe, GuestSplice |
| `CollectibleNote` | area | 25 | savedTimeAndDay, DisableSpawnItem, owner, dontAddToDestructibleList, prefabPath | InteractableGuard, ItemHooks, SharedPickups, Harvest |
| `GameObjectStateSave` | area | 127 | gameObjectActive | **none** |
| `AnimalSpawner` | area | 23 | spawnedList, spawnPositions, spawnRotations, savedTimeAndDay, spawnSettings, initialized | ItemHost, DoorSyncScan |
| `InteractableItemGiver` | area | 7 | savedTimeAndDay, canGive, itemsToGive, currentAmount, initialized, useSpawnInfo | InteractableGuard, MachineSync, MachineSyncGiver |
| `PlayerStats` | world | 1 | Godmode, Active, StatsProgressDisabled, AutoConsume, LocalSeconds, health | AnimalSync, BedHold, CraftGuest, CraftHooks |
| `ToiletBucket` | area | 20 | disableStopSit, playerSitting, playePosition, entryPosition, entryRotation, cameraMoveToPosition | InteractableGuard, Emote, EmoteView, SeatLoad |
| `FurnitureSurfaceArea` | area | 57 | savedItemId, savedSkinIndex | **none** |
| `CollectibleRecipeBook` | area | 14 | savedTimeAndDay, DisableSpawnItem, owner, dontAddToDestructibleList, prefabPath | InteractableGuard, ItemHooks, SharedPickups, Harvest |
| `TelevisionNoise` | area | 53 | isOn, powerOn | InteractableGuard, InteractableState |
| `CollectibleRecipe` | area | 12 | savedTimeAndDay, DisableSpawnItem, owner, dontAddToDestructibleList, prefabPath | InteractableGuard, ItemHooks, SharedPickups, Harvest |
| `FloodGateControl` | area | 8 | powerOff, currentCloseTime, currentOpenTime, isBlinking, randomBreak, redLightIntensity | FloodGates |
| `TriggerMultipleTrain` | area | 24 | triggerDisabled, outputs, triggeredOnceEnter, triggeredOnceExit, triggeredOnceStay | **none** |
| `MinitrainSwitch` | area | 59 | currentBranchIndex | TrainGuest, TrainHooks, TrainHost, TrainWire |
| `AnimalBreeder` | area | 24 | savedTimeAndDay, ownerId | **none** |
| `MapController` | world | 1 | mapInfos, loadingMap | GuestSplice |
| `HotelRoom` | area | 45 | reservedDays, rentedForPlayer | **none** |
| `Radio` | area | 29 | soundscapeAreaId, RadioEnabled, CurrentState | InteractableGuard, InteractableState |
| `SaunaCooling` | area | 57 | On | **none** |
| `SelectionButton` | area | 6 | _Lock, AutoCloseUI, ReverseButtons, Options, OutputsDisabled | InteractableGuard, InteractableSync, InteractableSyncPanel |
| `logic_branch` | area | 49 | isTrue | **none** |
| `SleepEventController` | area | 35 | playerInSafeArea, _playerSafetyFactor | **none** |
| `SurveilanceCamera` | area | 46 | active | **none** |
| `Phone` | both | 28 | incomingCall | GuestGateHooks, InteractableGuard, MachineSync |
| `RelayTimer` | area | 13 | global, firedOnce | SaunaHooks, WorldHooks, CoopChat, DoorSync |
| `TenementApartmentPrefabs` | area | 34 | currentExamineCounter | BuildRecon |
| `PlayerHandItems` | world | 1 | primaryUnequipped, auxiliaryUnequipped, righthandItem, lefthandItem | EmoteView, GuestProfile, GuestSplice, HeldSync |
| `LandmarkTrigger` | area | 37 | triggered | **none** |
| `RelayTaskStatus` | area | 20 | global, firedOnce | **none** |
| `TarpDoor` | area | 37 | opened | **none** |
| `Autofarm` | area | 14 | lastCheck, initDone | **none** |
| `ParcelLocker` | area | 1 | lockers | InteractableGuard, MachineSync |
| `AnimalStats` | area | 4 | savedTimeAndDay, animalData | AnimalSync |
| `RandomAudioPlayer` | area | 11 | global, timeUntilNextSound, soundscapeAreaId | **none** |
| `CollectibleTaskItem` | area | 3 | savedTimeAndDay, DisableSpawnItem, owner, dontAddToDestructibleList, prefabPath | InteractableGuard, ItemHooks, Harvest, ItemGuest.Handlers |
| `TrespassingArea` | area | 6 | severity, crimeType, dialogue, startDialogueConversation, genericDetection, areaDisabled | **none** |
| `InteractableLadder` | area | 6 | playerClimbing, playePosition, blocked, cameraMoveToPosition | InteractableGuard, SeatLoad |
| `PlayerSubscriptionsController` | world | 1 | activeSubscriptions, lastCheck | GuestSplice |
| `logic_state` | area | 2 | currentState | **none** |
| `InvoicePaymentMachine` | area | 1 | AlwaysOn, On, _Power, EquipmentQuality, allOptions, _Lock | InteractableGuard, MachineSync |
| `Bank` | area | 2 | BankName, TotalOCSupply, TotalRMSupply, DailyAverageOcIncome, DailyAverageOcSpending, DailyAverageRmIncome | BankHooks, GuestGateHooks, InteractableGuard, TalkHooks |
| `Elevator` | area | 5 | Floors, AutoOpenCloseDoors, Speed, Position, QueueMax, WaitTime | ElevatorGuest, ElevatorHooks, ElevatorHost, ElevatorWire |
| `point_radiation` | area | 7 | active, visible, radiation, maxRange, minDistance, wallsBlock | **none** |
| `Crime` | world | 1 | crimeRecord, timesInJail, triedBribe, bribeQuality | GuestGateHooks, GuestSplice, PrisonLocal, WorldShipDefer |
| `MarketShop` | area | 2 | conveyorItems, marketLock, retainOwner, retainIfSpawnsItemValueGreaterThan, currency, priceFactor | GuestGateHooks, InteractableGuard, ShopLocal |
| `logic_branch_listener` | area | 7 | allTrue, allFalse, mixed | **none** |
| `Logic_math` | area | 4 | currentValue, operation, currentOperand1, currentOperand2, currentOperandN, multiplyIncomingValue | **none** |
| `InteractableWaitWork` | area | 7 | - | InteractableGuard |
| `Logic_gate` | area | 7 | computeManually, values | **none** |
| `InvoiceController` | world | 1 | invoices, lastChecked, highestID | **none** |
| `DateRelay` | area | 4 | lastFired, fired | **none** |
| `FurnitureCrafting` | area | 4 | currentBlueprint, currentCraftingTime, craftingLength | InteractableGuard |
| `OsratTrigger` | area | 7 | lightEvents, IsDisabled | **none** |
| `MailController` | world | 1 | receivedMail, receivedPackages, sentMail, unprocessedMail | MachineSync, MailSync |
| `TriggerAutosave` | area | 8 | disabled | **none** |
| `RelayStartSelection` | area | 4 | global, firedOnce | RelayAllow, CoopChat, DoorSync, DynamiteSync |
| `logic_gauge` | area | 2 | savedTimeAndDay, minValue, maxValue, speed, threshold, value | **none** |
| `Tutorial` | world | 1 | TutorialActive, LookAroundTutorial, looked, MoveTutorial, moved, UseTutorial | GuestSplice |
| `DifficultyController` | world | 1 | customDifficultySettings, currentDifficultyIndex | EffectWatch, GuestBackstory, RenovationQuoteGame, Session |
| `BreakableLock` | area | 1 | _Lock, strength | InteractableGuard, InteractableSync.Push, InteractableSync, InteractableSyncGuard |
| `TrackTrainSpeedRelay` | area | 2 | active, thresholdSpeed, requirePlayer | **none** |
| `DialogueConditionStatus` | area | 5 | conditionDisabled | **none** |
| `InteractableWait` | area | 4 | - | InteractableGuard |
| `Money` | world | 1 | bankAccounts, OCMoneyAmount, rMoneyAmount, lastCheck, lastInvoices | Backstory, BankHooks, GuestProfile, GuestSplice |
| `ItemsUIPanel` | world | 1 | categoryOpenStatus | **none** |
| `ThirdPersonCameraController` | world | 1 | rotX, rotY, rotZ, controlsDisabled, followPlayerDisabled, clampChairEnabled | SaveLocks, SeatLoad, WatchLook |
| `GasStation` | area | 1 | changePriceTimeAndDay, savedTimeAndDay, currentFuelPrice, priceChangeSettings, priceToPayOc, priceToPayRm | **none** |
| `MinitrainFuelTank` | area | 3 | currentFuelAmount | InteractableGuard, MachineSync |
| `Hotel` | area | 2 | lastCheck, dailyPricefactor | **none** |
| `InteractableTicketMachine` | area | 2 | waiting, hasTicket, passportValidTime, currentPassport | GuestGateHooks, InteractableGuard |
| `Drone` | area | 1 | active, howerInPlace, targetNodeRef, deActivateOnPathEnd, currentPosition, currentRotation | **none** |
| `Minitrain` | area | 3 | playerUsing, isOn, currentFuelShow | TrainGuest, TrainHooks, TrainHost, TrainWire |
| `ThirdPersonCameraCollision` | world | 1 | savedCurrentDistance, distance, currentDistance, controlsDisabled, firstperson, firstpersonOnly | EmoteView, LobbyKeys, OwnBody, SaveLocks |
| `JanitorController` | world | 1 | janitorActionsInLevels, savedActions | **none** |
| `logic_receipt_maker` | area | 1 | receiptBase, itemsOnReceipt, ignoreOwner, canCashOut, receiptName, receiptID | **none** |
| `BatteryPowerSource` | area | 1 | savedTimeAndDay, powering, drainEnabled | **none** |
| `FuelPump` | area | 1 | filledAmount, currentTankGUID, filling, dropStop, attached | InteractableGuard |
| `RelayOnDayChange` | area | 1 | global, firedOnce | CoopChat, DoorSync, DynamiteSync, GroupTalkHost |
| `RelationshipController` | world | 1 | relationships, lastCheck | **none** |
| `BlackoutController` | world | 1 | pendingWakeUp, pendingAutoWakeUp, pendingFadeOutSpeed, pendingWakeUpDelay, pendingWakeUpAnimation | **none** |
| `PlayerIdentity` | world | 1 | mainMenuInitDone, firstName, lastName, age, gender, clothes | GuestProfile, GuestSplice, NewGameAdopt, Session |
| `RandommailSender` | world | 1 | lastSend | MailSync |
| `Prison` | area | 1 | clearStorage, onPassTimeCooldownRemaining, inPrison, activeCellIndex | PrisonLocal, PrisonStoreLocal |
| `WeatherManager` | world | 1 | savedWeather, currentWheatherLenght, thunder, currentLightningTime | WorldHooks, WorldSync |
| `BottleRecycling` | area | 1 | bottleRecyclingMoney | GuestGateHooks, InteractableGuard, RecyclerHooks |
| `InteractableWaitResident` | area | 1 | - | InteractableGuard |
| `FaceSlotController` | world | 1 | unequipped | GuestSplice |
| `TenementEventController` | world | 1 | currentTime, nextEventTime | TenementState |
| `CounterRelay` | area | 1 | global | **none** |
| `Notifications` | world | 1 | visibleNotifications, upcomingNotifications | BuildGuest, BuildHost, ContainerGuest, ContainerHost |
| `LegalServicesController` | world | 1 | actionQueue, debt | **none** |
| `OrangeMushroomEffect` | world | 1 | shroomsEnabled | GuestSplice |
| `Doctor` | area | 1 | clearDoctor | **none** |
| `AnimalController` | world | 1 | savedFollowingAnimals | **none** |
| `WatchSlotController` | world | 1 | unequipped | GuestSplice |
| `HeadSlotController` | world | 1 | unequipped | GuestSplice |
| `DialogueCommonMethods` | world | 1 | timers | **none** |
| `MushroomEffect` | world | 1 | shroomsEnabled | GuestSplice |
| `DrunkEffect` | world | 1 | drunkEnabled | GuestSplice |
