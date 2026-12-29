# 02 - Hub and between-round screens with more than four players

Static analysis only (decompile in `decomp\src`, RVAs from `decomp\FUNC_INDEX.txt`, fields from `decomp\rva_dump.txt`).
Nothing was run. File references are `File.c:line` inside `decomp\src`. N = wanted player count (6 or 8).

## 1. Summary

- No hub screen has a fixed-size network state. Every `UIState` sizes its arrays from `clientCount` (`NetworkSession.Clients.Count`) in both the constructor and `NetworkSerialize`. Nothing to patch on the wire.
- Three hard stops in game logic at 5+ players: `InjuryGenerator.GeneratePotions` throws (switch on player count has no case above 4), `RunDataManager.weaponSpawnTypes` is `new PickupType[4]` while `weaponSpawnCount = max(2, playerCount)`, and `NetworkSceneRoot.clientStates` is `new int[4]` with a `min(count, 4)` loop.
- The hub scene indexes `GameLevelLobbyExtras.spawnPositions[playerIndex]` and the HUD indexes `playerHealthBarPrefabs[playerIndex]`; both are serialized arrays, presumably of length 4.
- Every screen view has a serialized per-player cursor/indicator list (`playerCursors`, `playerIndicators`, `UIGroupReady.indicators`, card indicator lists) indexed by player index. These throw at index 4 if they hold four entries. All can be grown at runtime by cloning the last entry.
- The trainer picks a room layout with `layouts[clientCount-1]` and has three more per-player prefab arrays. The surgeon only activates a set piece when `k == clientCount-1` and spaces models with a literal 1.15.
- The bottom info bar, player pages (surgeon, trainer, doctor), potion cards and the 3D player models are instantiated per player or per item. Their limit is layout width, not code.
- XP, training option count, money income, ready gates and shop purchases all scale with the player list. Shop passives are party-wide.
- Balance tables stop at 4: evil owner values and the difficulty multiplier fall back to the solo value for 5+.

Kinds used in the tables:
`PREFAB` = array or list on a prefab or scene object (serialized field), can be grown at runtime.
`ALLOC` = array allocated in code with a literal size.
`LITERAL` = literal loop bound or comparison inside native code.
`UI4` = UI prefab with exactly four slots.
`OTHER` = anything else.
(No `fixed-size network serialisation` case was found in this area.)

For every `PREFAB` row: the indexing by player index is CONFIRMED from code, the length of four is PLAUSIBLE until measured live (section 4).

## 2. Screens and systems

### 2.1 Shared: network state of the hub screens

Each RPC class (`UIGameLobbyDoctorRpc`, `...TrainerRpc`, `...SurgeonRpc`, `...ShopRpc`, `...MissionsRpc`, `...EvilOwnerRpc`, `UIGroupDialogueRpc`) holds a `UIState` with `clientCount` at +0x10. `Open()` sets it from `NetworkSession.Clients.Count` (doctor `UIGameLobbyDoctorRpc.c:1846`, trainer `UIGameLobbyTrainerRpc.c:1968`, surgeon `UIGameLobbySurgeonRpc.c:1805`, shop `UIGameLobbyShopRpc.c:1089`). All per-player arrays are `new T[clientCount]`; the reader re-allocates from the serialized count.

UIState ctor / NetworkSerialize RVAs: doctor 84A670 / 1152C30, trainer 85E5A0 / 1152500, surgeon 85EA00 / 1153240 (SurgeryData 84B380 / 11501A0), shop 84AD10 / 11529A0, missions 84ABD0 / 1153080, evil owner 84AB40 / 1152350, group dialogue 85EE30 / 1153550.

Result: nothing to change. CONFIRMED.

### 2.2 Shared: scene state machine (`NetworkSceneRoot`, base of `GameLobby` / `GameLevelLobby`)

Each client reports a scene state with `NotifyStateRpc(clientID, state)`; when all agree the server broadcasts `BroadcastStateChangedRpc`. `GameLobby.UpdateStateCheck` (6D4390, `GameLobby.c:1904`) sends state 1 once every entry of `weaponRackNetworkObjects` is spawned.

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `clientStates = new int[4]` (+0xB0) | `NetworkSceneRoot..ctor` A34DA0 `NetworkSceneRoot.c:684`; the subclass constructors (`GameLobby`, `GameLevelLobby`, `GameLevel`, `GameLevelTutorial`, `GameServerLobby`) call this one, so the single site A34E01 covers them | ALLOC | `clientStates[clientID.playerIndex] = state` in `NotifyStateRpc` (A34250, `NetworkSceneRoot.c:562-569`) throws IndexOutOfRange on the server for that client's report | Postfix on `NetworkSceneRoot.Awake` (A33EF0) or `OnNetworkSpawn` (A34930): replace the field with `new int[N]` | CONFIRMED |
| `min(Clients.Count, 4)` loop bound | `NotifyStateRpc` `NetworkSceneRoot.c:545-579` | LITERAL | With the array grown, the server still only waits for players 0-3; the state advances without players 4+ | Prefix that replaces the body in the Execute stage (set stage to Send, write the slot, compare all `Clients.Count` slots, call `BroadcastStateChangedRpc` if server) | CONFIRMED |

This class is shared with the arena and the server lobby, so it probably belongs to the networking area too; it is listed here because it gates every hub transition.

### 2.3 Hub scene: spawn points, ready gates, HUD

`GameLobby.OnStateChanged` (6D28C0, `GameLobby.c:1262`) places the players, generates the day's options, spawns racks and shields. `UIGameLevelLobby` is the hub HUD (health bars, rack tooltips, info bar).

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `GameLevelLobbyExtras.spawnPositions[player.PlayerIndex]` (Transform[] +0x20), teleport on entry | `GameLobby.c:1612-1628` (`Player.TeleportRpc`) | PREFAB | IndexOutOfRange inside the player loop; later players are not placed and the rest of the handler is skipped | Grow the array on every `GameLevelLobbyExtras` (one per hub variant: Carthage, Germania, Rome, RomeAlt, Senate) before the state change: clone transforms with an offset | CONFIRMED (length PLAUSIBLE) |
| Same array, walk-in target | `GameLobby.c:1793-1830` (`Player.AutoMove`) | PREFAB | Same | Same fix covers it | CONFIRMED |
| `playerHealthBarPrefabs[playerIndex]` (+0x78), `playerClientHealthBarPrefabs[playerIndex]` (+0x80) | `UIGameLevelLobby.CreateAgentHealthBar` 9487A0 `UIGameLevelLobby.c:1160-1185` | PREFAB | IndexOutOfRange when the bar for player 5+ is created; called from `Initialise` for each player, so the HUD init aborts | Postfix on the view's creation or prefix on `CreateAgentHealthBar`: extend both arrays to N (reuse entry `i % 4`, or clone and recolour) | CONFIRMED (length PLAUSIBLE) |
| `int[4]` filled by `PlayerIndex` in the clever-monkey reveal | `GameLevelLobby.<RevealCleverMonkey>d__12.MoveNext` 6DE900 `GameLevelLobby.c:163`, write at `:223` | ALLOC | Throws only if a player with index 4+ has beast type 6 with variant 0; the reveal coroutine dies | Rare. Prefix-replace the coroutine step, or accept (reveal skipped for that case) | CONFIRMED |
| `equipmentTooltips.Length != 4` throws | `UIGameLevelLobby.Initialise` 949200 `UIGameLevelLobby.c:165-180` | LITERAL | Not per player (four equipment racks). Do NOT resize this array | None | CONFIRMED |
| `playerBounds = new BoxCollider[4]` (+0xF0) | `GameLevelLobbyExtras..ctor` 6CC1F0 `GameLevelLobbyExtras.c:2560` | ALLOC | Not per player: four walls around the group (`InitialiseCamera`, `UpdatePlayerBounds`) | None. The walls keep the group together; `playerBoundsSize` (+0xE4) may feel tight with 8 players (live check) | CONFIRMED |

Not limited (CONFIRMED): the ready gate `GameLobby.OnPlayerReady` (6D22F0, `GameLobby.c:2139-2151`) compares `playerReadyCount` with `PlayerManager.PlayerCount`; `InteractionMarker.PlayerCount()` (B53F50) just counts live players and is only tested `> 1`; `UIGameLevelLobby.SetupPickupTooltips` (949E00) loops over its own `pickupTooltips` length; character details are a dictionary per client.

### 2.4 Bottom info bar (afflictions, skills, tattoos)

`UIPlayerInfoBar.Start` (9D4E80, `UIPlayerInfoBar.c:15`) loops over `NetworkSession.Clients`, instantiates `pagePrefab` (+0x20, `UIPlayerInfoPage`) under `pageLayout` (+0x28, a LayoutGroup), calls `Initialise(clientID, uiType)` and `SetSiblingIndex(playerIndex)`. Lookup is by search (`GetPlayerInfoPage` 9D46A0 / 9D4810). Each page has its own fixed slot arrays (`injurySlots` +0x40, `skillSlots` +0x48, `tattooSlots` +0x50, all `UIGameLevelLobbySlot[]`) with an overflow window and left/right buttons. The bar is used by the hub HUD, doctor, trainer, shop, surgeon and evil owner views.

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `if (pages.Count > 3 && cameraAspect < override.aspectRatio)` apply `decalOverrides` (+0x40) | `UIPlayerInfoBar.c:210` | LITERAL | Harmless: the override for narrow screens also applies for 5+ | None | CONFIRMED |
| Width of `pageLayout` for N pages | prefab layout data | UI4 | Pages overflow or squeeze; nothing throws | Postfix on `Start`: scale the layout (section 3a) | PLAUSIBLE (needs live check) |

### 2.5 Doctor and potions

`RunDataManager.GenerateOptionsForTrainingRoom` (7F5AA0, `RunDataManager.c:5264`) calls `InjuryGenerator.GeneratePotions(runData, playerCount, seed, out punishment)` (AEFD90, `InjuryGenerator.c:712`; call at `RunDataManager.c:6117`) on every peer with a shared seed and stores the list in `potions` (+0x148). The count per severity level comes from a switch on `playerCount`:

| Players | Level 1 / 2 / 3 potions | Total + shared water | Tutorial ease-in period |
| --- | --- | --- | --- |
| 1 | 1 / 1 / 1 | 3 + water | 1 / 2 / 0 |
| 2 | 1 / 2 / 1 | 4 + water | 2 / 2 / 0 |
| 3 or 4 | 2 / 2 / 1 | 5 + water | 2 / 3 / 0 |
| 5+ | `throw new Exception` | - | `throw` |

A potion taken by one player is unavailable to the others (`IsIndexAvailable` 829F20, `UIGameLobbyDoctorRpc.c:4947`); water (`Potion.shared`) is always available. `SetupEnvironment` (82C1B0, `UIGameLobbyDoctorRpc.c:5574`) spreads one beast model per player over `playerSpacingWidth` (+0xC8) and one potion per entry over `potionSpacingWidth` (+0xCC). `UILobbyDoctor.Build` (97EDA0, `UILobbyDoctor.c:451`) instantiates one `selectionPagePrefab` card per potion under `selectionLayoutGroup` (+0x48).

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Switch on `playerCount`, default throws | `InjuryGenerator.c:1677-1777` (throws at `:1684-1690` and `:1760-1766`) | LITERAL | Exception on every peer inside `GenerateOptionsForTrainingRoom`, before shop, enemy, weapon and training-skill generation. The whole day's options are missing | Prefix on `GeneratePotions`: clamp the `playerCount` argument to 4. Postfix adds potions (section 3b) | CONFIRMED |
| `potionPlacements[i]` (GameObject[] +0x138), `potionPointLights[i]` (Light[] +0x140), i < potions.Count | `SetupEnvironment` `UIGameLobbyDoctorRpc.c:5574`; `GetPotionPlacementPosition` 825DD0 `:6030` | PREFAB | Only matters when more potions are generated than there are placements (at least 6 exist today) | Before `SetupEnvironment`: clone the last placement and light until both arrays hold potions.Count entries | CONFIRMED (length PLAUSIBLE) |
| `playerCursors[i]` (List +0x98), i < clientCount | `UILobbyDoctor.ShowCursors` 981E80 `UILobbyDoctor.c:2772`; `Refresh` 980CE0 `:1663` | PREFAB | ArgumentOutOfRange; the view stops refreshing | Grow the list by cloning the last cursor (prefix on `Build`) | CONFIRMED (length PLAUSIBLE) |
| `focusedPlayerIndices = new bool[4]` (+0x258) | `UILobbyDoctorSelectionPage..ctor` 97EAB0 `UILobbyDoctorSelectionPage.c:4688` | ALLOC | `Refresh` (97CCE0, `:1245-1279`) writes `focusedPlayerIndices[playerIndex]`: IndexOutOfRange | Postfix on `Initialise` (97A5E0, `:212`): replace with `new bool[N]` | CONFIRMED |
| `playerIndicatorsFocus[playerIndex]` (+0x80), `playerIndicatorsSelected[playerIndex]` (+0x88), lists of `UIPlayerColourise` on each card | `Refresh` `:1245-1279`, `GetCursorTarget` 979E70, `GetFocusPosition` 979F10, `PlayerSelected` 97BF20 | UI4 | ArgumentOutOfRange when player 5+ focuses or selects a card | Same postfix: clone the last indicator child on each card until N | CONFIRMED (length PLAUSIBLE) |
| Card row width for N+1 cards | `selectionLayoutGroup` | UI4 | Squeeze or overflow | Scale the layout group (live check) | PLAUSIBLE |

Not limited (CONFIRMED): `HasEveryoneSelected` (829D80) loops the state array; models are placed by formula for any count.

### 2.6 Trainer (strength training, levelling)

XP is one shared pool (`RunDataManager.totalExperience` +0xE0). Level = `totalExperience / (PlayerManager.PlayerCount * 5)` (`get_CurrentPlayerLevel` 80EF30, `GetExperienceLevel` 7FA170, `get_ExperienceToLevel` 80F140, `RunDataManager.c:11919-11975`). Each player trains for himself: `ExecuteTraining(clientID)` (84FAB0, `UIGameLobbyTrainerRpc.c:5570`) rolls the reps, adds XP through `AddExperienceRpc`, and writes `trainingRepCount[i]` and `experienceGained[i]` in arrays sized by `clientCount`. On level-up the party gets `GladiatorConsts.NumberOfTrainingOptions` (9F2170) = `PlayerCount + 1` skill options (solo uses `TRAINER_SOLO_UPGRADE_COUNT`).

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `layout = layouts[clientCount-1]` (`LobbyTrainerLayout[]` +0x100), then `layout.positions[i]` (playerTransform, dummyTransform) | `UIGameLobbyTrainerRpc.SetupEnvironment` 856790 `UIGameLobbyTrainerRpc.c:2878` | PREFAB | IndexOutOfRange with 5+ players: no models, no barbells, room not set up | Prefix: append layouts for 5..N by cloning the four-player layout object and adding cloned positions (second row or tighter spacing) | CONFIRMED (length PLAUSIBLE) |
| `playerCursors[i]` (List +0x70) | `UILobbyTrainer.HandleStateInitialise` 9A6FD0 `UILobbyTrainer.c:4538`; `HandleStateTrainingAdvanced` 9A8AC0 `:4800` | PREFAB | ArgumentOutOfRange | Clone to N in a postfix on `Initialise` (9AA0C0, `:2751`) | CONFIRMED (length PLAUSIBLE) |
| `playerUpgradePages[i]` (`UILobbyTrainerPlayerUpgrade[]` +0x50) | `HandleStateInitialise`; `HandleStateLevelUp` 9A7420 `:5031` (anchors option i to `playerUpgradePages[i].pageAnchor`) | UI4 | IndexOutOfRange | Clone the last page to N in the same postfix; the level-up row needs room for N+1 options | CONFIRMED (length PLAUSIBLE) |
| `progressLayoutGroups[i]` (`LayoutGroup[]` +0x48) | `HandleStateTrainingAdvanced` `:4800` | UI4 | IndexOutOfRange | Clone to N | CONFIRMED (length PLAUSIBLE) |
| `levelUpBarP3Padding` (+0x130) active if count > 2, `levelUpBarP4Padding` (+0x138) if count > 3 | `HandleStateInitialise` | LITERAL | Cosmetic: no padding object for players 5+ | Clone the P4 padding per extra player, or ignore | CONFIRMED |
| 5 x N experience segments instantiated under `experienceSegmentLayout` (+0x1B0) | `UILobbyTrainer.Initialise` `:2751` | OTHER | 30 segments at 6 players, 40 at 8; segments get thin | Live check; widen the bar or accept | CONFIRMED (look PLAUSIBLE) |

Not limited (CONFIRMED): per-player pages (`playerPagePrefab` +0x30 under `playerLayoutGroup` +0x38) and progress pages are instantiated per player; `IsExhausted` (854000) and `UpdateMustTrainMoreThanAllies` (857110) loop `clientCount`. `SkillGenerator.GenerateTrainingSkills` (8B63B0) builds lists and takes the count from `NumberOfTrainingOptions`; whether the skill pool is large enough for 9 distinct options was not read (PLAUSIBLE).

### 2.7 Surgeon

`SetupEnvironment` (847AB0, `UIGameLobbySurgeonRpc.c:4960`) instantiates one model per player under `playersRoot` (+0x110) at local `x = (i - (count-1)/2) * 1.15`, `y = -0.2`, `z = 0.4`. The camera is fixed. `UILobbySurgeon.HandleStateInitialise` (999A20, `UILobbySurgeon.c:1744`) instantiates one `playerPagePrefab` (+0x38) per player under `playerLayoutGroup` (+0x40); each page holds its own action buttons.

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `perPlayerEnvironments[k].environment.SetActive(k == clientCount-1)` (`PerPlayerEnvironmentSet[]` +0x118) | `SetupEnvironment` `:4960` | PREFAB + LITERAL | No throw. With 5+ players no set is active (tables or props missing) | Postfix: activate the last set when `clientCount > Length`, then widen or duplicate its props | CONFIRMED (visual effect PLAUSIBLE) |
| Model spacing 1.15 (constant at VA 183CDFFD0) | same | LITERAL | Row is 3.45 wide at 4 players, 5.75 at 6, 8.05 at 8: outer models leave the fixed camera frame | Postfix: re-place the models with a smaller step, or scale `playersRoot`, or move the camera back | CONFIRMED (framing PLAUSIBLE) |
| `playerCursors[i]` (List +0x60) | `UILobbySurgeon.HandleStateInitialise` `:1744` | PREFAB | ArgumentOutOfRange; pages for later players are not created | Clone to N before the handler runs | CONFIRMED (length PLAUSIBLE) |
| `surgeonAvatar.localScale = 0.75` when `playerPages.Count > 3` | same | LITERAL | Already the game's own squeeze for 4 pages; stays 0.75 for 5+ | Postfix: smaller scale or hide the avatar for 6+ | CONFIRMED |
| Width of `playerLayoutGroup` for N pages | prefab layout data | UI4 | Pages overflow the screen (four already fill it) | Section 3d | PLAUSIBLE |

`bloodPFX` (+0xC8) is used as entries [0] and [1] in sequence, not per player. `preexistingInjuries` is allocated per `clientCount`. `PerPlayerEnvironmentSet.playerPositions` (+0x18) was not seen in use.

### 2.8 Shop and passives

Items come from `PurchaseGenerator.GenerateShopOptions(seed, shopNumber)` (89EB10): no player-count input. Money is one shared pool (`RunDataManager.money` +0xE8). `MakePurchaseRpc(purchaseType, cost)` (7FCE40, `RunDataManager.c:9974`) subtracts the cost, then:

- heal items: `foreach client in NetworkSession.Clients: HealRpc(client, amount)` (`:10120-10145`, `:10168-10244`, `:10401-10421`);
- remove-injury items: `foreach PlayerData in playerDatas` (`:10250-10297`);
- random skill item (type 0x14): `foreach PlayerData` add a skill (`:10300-10326`);
- everything else: appended once to the party list `purchases` (+0x140) (`:10330`).

`HasPurchase` (7FC4D0, `RunDataManager.c:10496`) searches that one list; `Player.HasPurchase` and `PlayerData.HasPurchase` forward to it.

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `playerCursors[i]` (List +0xC0), i < clientCount | `UILobbyShop.ShowCursors` 994460 `UILobbyShop.c:3691`; `Update` 994D50 `:1655-1688` | PREFAB | ArgumentOutOfRange every frame in `Update` | Clone to N in a postfix on `Initialise` (993570) | CONFIRMED (length PLAUSIBLE) |
| `readyIndicatorTransforms[i]` (List +0xC8) | `Update` `:1669-1670` | UI4 | ArgumentOutOfRange | Clone to N | CONFIRMED (length PLAUSIBLE) |
| `UIGroupReady.indicators[playerIndex]` (RectTransform[] +0x28) | `UIGroupReady.SetFocus` 973FE0 `UIGroupReady.c:433-451` (throws); `GetCursorTarget` 973DA0 `:663` (returns null out of range) | UI4 | IndexOutOfRange when player 5+ focuses the ready button | Postfix on `UIGroupReady.Awake` (973BC0): clone indicators to N. One fix covers shop, group dialogue and evil owner | CONFIRMED (length PLAUSIBLE) |
| `playerIndicatorsFocus[playerIndex]` (List +0x58) on each item card | `UILobbyShopSelectionPage.SetPlayerFocused` 990BA0 `UILobbyShopSelectionPage.c:1310`; `GetCursorTarget` 98F430 `:1681` | UI4 | ArgumentOutOfRange | Postfix on the card's `Initialise` (98F7A0): clone to N | CONFIRMED (length PLAUSIBLE) |

Not limited (CONFIRMED): models are spread over `playerSpacingWidth` by formula (`SetupEnvironment` 83FE80, `UIGameLobbyShopRpc.c:4013-4118`); `selectionPagePositions` (+0x120) is indexed by item, not by player; `focusedPlayerIndices` on the card is a `List<int>`.

### 2.9 Missions

One mission is offered; each player accepts or rejects. State arrays are per `clientCount`.

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `for (i = 0; i < 4; i++)` hide `acceptIndicators[i]` (+0x30), `rejectIndicators[i]` (+0x38), `playerIndicators[i]` (+0x40) | `UILobbyMissions.Initialise` 98D920 `UILobbyMissions.c:538-571` | LITERAL | Cloned entries 4+ are not hidden by this loop | After growing the arrays, hide the clones in the postfix | CONFIRMED |
| `playerIndicators[clientID.playerIndex]` | `Initialise` `:649-676` | PREFAB | IndexOutOfRange | Prefix on `Initialise`: grow the three arrays to N | CONFIRMED (length PLAUSIBLE) |
| `playerIndicators[i]`, `acceptIndicators[i]`, `rejectIndicators[i]`, i < clientCount | `Refresh` 98E010 `:908-980` | UI4 | IndexOutOfRange | Same | CONFIRMED (length PLAUSIBLE) |

### 2.10 Evil owner

`EvilOwner.GenerateOptions(runData, clientCount, seed)` (8E7DF0, `EvilOwner.c:703`; called at `RunDataManager.c:6150`) builds the options. `InjuryOption` and `RemoveMaskOption` allocate per `clientCount`.

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Injury level by count: 2 players 3, 3 players 4, 4 players 5, otherwise 2 | `EvilOwner.c:909-915`, `:1223-1229` (`GenerateInjureSinglePlayerOption` 8E7C90) | LITERAL | No throw. 5+ players get the solo value (2) | Balance only. Postfix on `GenerateOptions` can rewrite the option, or leave | CONFIRMED |
| Tax amount by count: 2 players 100, 3 players 125, 4 players 150, otherwise 50 | `EvilOwner.c:974-980`, `:1415-1421` (`GenerateTaxPlayerMoneyOption` 8E8EB0) | LITERAL | 5+ players get the solo value (50) | Balance only, same | CONFIRMED |
| `for (i = 0; i < 4; i++)` hide `playerCursors[i]` (`UIPlayerCursor[]` +0x30) | `UILobbyEvilOwner.Initialise` 98BB10 `UILobbyEvilOwner.c:1236-1246` | LITERAL | Clones 4+ are not hidden | Hide clones in the postfix | CONFIRMED |
| `playerCursors[clientID.playerIndex]` | `Initialise` `:1325-1331`; `Refresh` 98C1B0 `:1829-1878` | PREFAB | IndexOutOfRange | Prefix on `Initialise`: grow to N | CONFIRMED (length PLAUSIBLE) |
| `playerInteractionAnchors[playerIndex]` (RectTransform[] +0x28) on each option page | `UILobbyEvilOwnerPage.SetSelected` 98B120 `UILobbyEvilOwnerPage.c:789` | UI4 | Range-checked: no throw, the marker of player 5+ is simply not shown | Clone to N in a postfix on the page's `Initialise` (98A840) | CONFIRMED |

`previousSelections` (+0x90) is re-allocated to `clientCount`. The view has no `UIGroupReady`: the call at `UILobbyEvilOwner.c:1867` is
`UILobbyEvilOwnerPage.GetPlayerInteractionAnchor` (973DA0, folded with `UIGroupReady.GetCursorTarget`).

Built (`Screens.OwnerUi`, `OwnerPage`, `OwnerOptions`): `playerCursors` and each page's `playerInteractionAnchors` grow to six, and the
two count-dependent values continue the game's own steps in a postfix on `EvilOwner.GenerateOptions` (tax 50 + 25 per player, single
injury level players + 1). The caller (`RunDataManager.c:7005-7020`) turns a level of four or more into a forced pick at level 3, as
for three and four players. The offer comes on day 7 from difficulty 5 and also on day 4 from difficulty 9
(`GladiatorConsts.IsEvilOwnerDay` 9F0B40).

### 2.11 Group dialogue

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `playerCursors[i]` (List +0x80) | `UIGroupDialogue.Refresh` 971E80 `UIGroupDialogue.c:794-864` | PREFAB | ArgumentOutOfRange | Clone to N in a postfix on `Initialise` (971B70) | CONFIRMED (length PLAUSIBLE) |
| `groupReady.SetFocus(i, ...)` | same, `:864` | UI4 | See `UIGroupReady` in the shop table | Same fix | CONFIRMED |

The literal `< 4` at `UIGroupDialogue.c:551` compares the dialogue line index, not a player.

### 2.12 Weapon spawns in the preparation room

The tail of `GenerateOptionsForTrainingRoom` (`RunDataManager.c:7099-7193`) sets, on every peer:

- `shieldSpawnCount` (+0x190) = `playerCount / 2`, plus one with 50 % chance when the count is odd;
- `weaponSpawnCount` (+0x184) = `max(2, playerCount)`;
- `weaponSpawnTypes[i]` for i = 0..3 only: a random choice from `GenerateWeaponPickupChoices()` (7F9D30) when `i < weaponSpawnCount`, else -1. Slots 0 and 1 are forced to the mission's required weapon when there is one.

The scene object `GameLevelLobbyExtras` holds one in-scene `NetworkObject` per rack (`weaponRackNetworkObjects` +0x90) and one position array per weapon class (`weaponRackPositionsSword` +0x50 ... `Crossbow` +0x88), all indexed by rack slot. The host calls `SpawnWeaponRacks` and `SpawnShields` from `GameLobby.OnStateChanged` (`GameLobby.c:1683-1688`).

| What | Where | Kind | At player index 4+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `weaponSpawnTypes = new PickupType[4]` (+0x188) | `RunDataManager..ctor` 80E270 `RunDataManager.c:19458` | ALLOC | See next rows | Postfix on the ctor or on `GenerateOptionsForTrainingRoom` can replace it with a longer array | CONFIRMED |
| Fill loop stops at i = 3 | `RunDataManager.c:7099-7193` | LITERAL | Slots 4+ are never filled | A postfix has to fill them itself | CONFIRMED |
| `weaponSpawnCount = max(2, playerCount)` with no upper clamp | same | OTHER | 6 players: count 6 with 4 types and (presumably) 4 racks | Postfix: `weaponSpawnCount = min(weaponSpawnCount, 4)` is the minimal no-crash fix | CONFIRMED |
| `for i < weaponSpawnCount: weaponRackNetworkObjects[i]`, `weaponSpawnTypes[i]` | `GameLevelLobbyExtras.SpawnWeaponRacks` 6CADF0 `GameLevelLobbyExtras.c:1864` | PREFAB + ALLOC | Host throws IndexOutOfRange at i = 4, after four racks; `SpawnShields` and the equipment racks that follow in the handler are skipped | Clamp as above, or grow both | CONFIRMED |
| `weaponSpawnTypes[i]`, i < weaponSpawnCount | `GetWeaponRackPosition(Pickup)` 6C9170 `:2279`; `GameLobby.PickupDistanceToRack` 6D3C30 `GameLobby.c:2734` | ALLOC | IndexOutOfRange on any peer when a pickup is tested against the racks | Clamp as above | CONFIRMED |
| `weaponRackPositions<Class>[i]`; falls back to `weaponRackPositionsSword[i]` with an error log | `GetWeaponRackPosition(type, i)` 6C8FC0 `:2326` | PREFAB | IndexOutOfRange once i is past the sword array | Only relevant if racks are added | CONFIRMED |
| `ShowWeaponRacks`: rack i active if `i < weaponSpawnCount`, else despawned | 6CA900 `:1488` | OTHER | Safe: loops the rack array | None | CONFIRMED |
| `SpawnShields`: `i < shieldSpawnCount && i < shieldSpawnPositions.Length` | 6CAAB0 `:1952` | PREFAB | Safe: capped by the position array (3 shields wanted at 6 players, 4 at 8) | Grow `shieldSpawnPositions` (+0xA0) if the cap is below N/2 | CONFIRMED |

## 3. Answers

### a. Afflictions and buffs UI at the bottom

Built per player in code: `UIPlayerInfoBar.Start` (9D4E80) instantiates one `UIPlayerInfoPage` per client under one LayoutGroup and orders the pages by player index. There is no array of four and no fixed slot per player. The only literal is the `pages.Count > 3` test that switches some decorations to alternate positions on narrow screens (`UIPlayerInfoBar.c:210`). Inside a page, the injury, skill and tattoo slots are fixed arrays with an overflow window, so a page has a fixed minimum width.

What limits it to four is layout width only. With 6 or 8 pages the LayoutGroup either shrinks the pages (if it controls child width) or lets them run off screen.

Recommended: postfix on `UIPlayerInfoBar.Start`; when `pages.Count > 4`, scale the `pageLayout` transform by `4 / count` and widen its rect by `count / 4` so the row still spans the screen, and re-run the `decalOverrides` placement. Alternative for 8 players: two rows (replace the layout with a grid, needs vertical room on every screen), or show a compact page (hide the tattoo row) above four players. Which one works depends on the measurements in section 4.

### b. More affliction potions between rounds

The count comes from the switch in `InjuryGenerator.GeneratePotions` (table in 2.5). It is per player count, but only for 1-4: 3, 4, 5, 5 potions plus one shared water. With 5-8 players the function throws, and because it is called from `GenerateOptionsForTrainingRoom`, the shop items, weapon spawns and training skills for the day are not generated either. This happens on every peer.

Recommended:
1. Prefix on `GeneratePotions` (static, `List<Potion> GeneratePotions(RunDataManager, int playerCount, int seed, out InjuryType)`): remember the real count, pass `min(playerCount, 4)`. That alone removes the crash and gives 5 potions plus water for any party. Since water is always available nobody is blocked, but five afflictions for six or eight players means more players drink water than the design intends.
2. Postfix: when the real count is above 4, call the original again (guard against re-entry) with a derived seed, take from the second list the non-shared potions whose `injury` (+0x1C) is not already present, and add them until the list holds `realCount + 1` afflictions. Keep the water entry and the `out` value from the first call. Re-sort with the game's own comparer (`InjuryGenerator.<>c.<GeneratePotions>b__2_0(Potion, Potion)`) so every peer has the same order. The result is deterministic because every peer runs the same two calls with the same seeds; all peers need the mod.
3. Grow `potionPlacements` and `potionPointLights` on `UIGameLobbyDoctorRpc` to the new potion count before `SetupEnvironment`, and fix the per-card arrays (2.5).

Alternative: keep five potions and make more of them shared. Not recommended, it changes the rule that a potion belongs to one player.

Also note `playerCount` is used once more inside the function (`InjuryGenerator.c:1322`, an exclusion test against the number of players carrying a flag); with the clamp that test uses 4.

### c. Strength training UI

Each player trains for himself and all XP goes into one pool. The level threshold is `5 x PlayerCount` per level, so extra players contribute exactly like the first four and the pace per player stays the same. Skill options on level-up are `PlayerCount + 1`. None of this needs a change.

Four is assumed in the presentation:
- the 3D room: `layouts[clientCount-1]` and its `positions[i]` (throws at 5+);
- the view: `playerCursors`, `playerUpgradePages`, `progressLayoutGroups` (fixed prefab arrays, throw at index 4), the P3/P4 padding objects, and the bar with `5 x N` segments.

Recommended: a prefix on `SetupEnvironment` that appends layouts for 5..N (clone the four-player layout, add positions), and a postfix on `UILobbyTrainer.Initialise` that clones the three arrays to N. The level-up row (N+1 options plus N player pages) will need scaling at 6+; measure first.

### d. Surgery UI

The code shows: one page prefab per player instantiated under a single `playerLayoutGroup`; one cursor per player from a prefab list; one model per player on a line with a fixed 1.15 step; a fixed camera; a set piece chosen by exact player count; and the surgeon avatar scaled to 0.75 as soon as there are four pages. So the game already squeezes at four.

What must change for 6-8:
- clone `playerCursors` to N (otherwise the handler throws);
- activate a set piece (none matches 5+);
- fit N pages and N models into the frame.

Options for the fit:
1. Scale down (recommended for 6): scale `playerLayoutGroup` by `4 / N` (0.67 at 6) and widen its rect by `N / 4`; shrink the model step to `3.45 / (N-1)` (0.69 at 6) or scale `playersRoot`. Text gets small; check legibility.
2. Pull back: move `cameraFollow` / lower the virtual camera's framing so a 5.75 or 8.05 wide row fits, and put the canvas pages in two rows. More work, keeps sizes readable.
3. Paginate (most likely needed for 8): show four pages at a time and switch page set per local player or on a timer. This needs new navigation code and is the most invasive.

The choice needs the measurements in section 4 (page width, layout group type, canvas reference size, camera frustum width at the model row).

### e. Where the per-player slots come from

Three patterns, all present:
- Instantiated per player in code (no limit): info bar pages, surgeon pages, trainer player pages and progress pages, doctor/shop/surgeon/trainer 3D models, hub character details.
- Fixed serialized arrays or lists on the view prefab, indexed by player index (limit = prefab length): `playerCursors` (doctor, trainer, surgeon, shop, evil owner, group dialogue), `playerIndicators` / `acceptIndicators` / `rejectIndicators` (missions), `UIGroupReady.indicators`, `readyIndicatorTransforms` (shop), `playerUpgradePages` and `progressLayoutGroups` (trainer), per-card `playerIndicatorsFocus` / `playerIndicatorsSelected` (doctor, shop), `playerInteractionAnchors` (evil owner), `playerHealthBarPrefabs` (hub HUD), `spawnPositions` (hub scene), `layouts` (trainer room), `perPlayerEnvironments` (surgeon room).
- Arrays allocated in code with a literal 4: `UILobbyDoctorSelectionPage.focusedPlayerIndices` (`new bool[4]`), `RunDataManager.weaponSpawnTypes`, `NetworkSceneRoot.clientStates`.

`UIPlayerCursor.Initialise(clientID)` (9D31F0) takes its colour and gender from the player's `PlayerData`, so a cloned cursor works for any player once initialised.

### f. Weapon spawns in the preparation room

Racks wanted = `max(2, playerCount)`; types are generated for at most four slots; racks are in-scene network objects (four expected). Shields = `playerCount / 2` (rounded up half the time), capped by the number of shield positions. At 6 players the host throws in `SpawnWeaponRacks` at the fifth rack, and any peer throws in `PickupDistanceToRack`.

Recommended:
1. Postfix on `GenerateOptionsForTrainingRoom`: clamp `weaponSpawnCount` to 4 (and to the rack array length). This is required in any case.
2. For more weapons, do not clone the rack objects: they are in-scene `NetworkObject`s and a runtime clone would not exist on the other peers under a matching id. Instead add a host-only postfix on `SpawnWeaponRacks` that spawns `N - 4` extra weapons as ordinary pickups with `PickupManager.CreatePickupRpc` (7A2BF0), the same call `SpawnShields` uses, at positions offset from the existing racks. The host picks the types (reuse `GenerateWeaponPickupChoices()`), so no cross-peer determinism is needed.
3. Shields: grow `shieldSpawnPositions` if it holds fewer than `N / 2 + 1` entries.

Alternative: grow `weaponSpawnTypes` to N and add real racks. That requires extra network objects spawned by the host from a registered prefab plus entries in all eight position arrays and in `pickupTooltips`; `PickupManager.SpawnWeaponRack` (7A7290) was not read, so the cost is unknown.

### g. Shop passives

Applied to the whole party, by loop or by a shared list, never by fixed slots. Instant effects loop over `NetworkSession.Clients` (heals) or over `playerDatas` (injury removal, random skill). Lasting passives are stored once in `RunDataManager.purchases`, and every check (`HasPurchase`, 25 call sites, including the per-player wrappers) reads that one list. Extra players get every passive without changes. Money is shared, and income is summed over all `playerDatas` (`GetTotalCrowdIncome` 7FB7D0), so it grows with the party.

## 4. Live checks needed

Object names in the hierarchy are not in the decompile. Find each object with the harness `tree` verb by component type, then read the listed field. Use a four-player local co-op session where possible.

| # | Screen | Object and field | What to measure |
| --- | --- | --- | --- |
| 1 | Hub (any) | `UIGameLevelLobby` -> `playerInfoBar` -> `pageLayout` (+0x28) | LayoutGroup type, spacing, padding, childControlWidth, childForceExpandWidth; rect width; width of one `UIPlayerInfoPage` (LayoutElement min/preferred); CanvasScaler reference resolution; `decalOverrides` length |
| 2 | Hub | each `GameLevelLobbyExtras` (Carthage, Germania, Rome, RomeAlt, Senate) | lengths of `spawnPositions`, `weaponRackNetworkObjects`, each `weaponRackPositions<Class>`, `shieldSpawnPositions`, `equipmentRackPositions`; world positions of the spawn points (spacing for clones); `playerBoundsSize` |
| 3 | Hub | `UIGameLevelLobby` | lengths of `playerHealthBarPrefabs`, `playerClientHealthBarPrefabs`, `pickupTooltips` |
| 4 | Doctor | `UIGameLobbyDoctorRpc` | lengths of `potionPlacements`, `potionPointLights`; `playerSpacingWidth`, `potionSpacingWidth`, `potionPlacementOffset`; camera frustum width at the potion row |
| 5 | Doctor | `UILobbyDoctor` | `playerCursors.Count`; `selectionLayoutGroup` type, rect width, card width; on one `UILobbyDoctorSelectionPage`: counts of `playerIndicatorsFocus` and `playerIndicatorsSelected`, and their parent layout |
| 6 | Trainer | `UIGameLobbyTrainerRpc` | `layouts.Length`; for the last layout: `positions.Length` and the local positions of each `playerTransform` / `dummyTransform` |
| 7 | Trainer | `UILobbyTrainer` | `playerCursors.Count`, `playerUpgradePages.Length`, `progressLayoutGroups.Length`; parents and layout types of those entries; `experienceSegmentLayout` rect width and segment width; `unassignedUpgradeAnchor` row width |
| 8 | Surgeon | `UIGameLobbySurgeonRpc` | `perPlayerEnvironments.Length`, what each `environment` contains, `playerPositions` lengths; world width visible at `playersRoot` (camera FOV and distance) |
| 9 | Surgeon | `UILobbySurgeon` | `playerCursors.Count`; `playerLayoutGroup` type, spacing, child control flags, rect width; `UILobbySurgeonPlayerPage` width and height; free vertical space (for two rows) |
| 10 | Shop | `UILobbyShop` | `playerCursors.Count`, `readyIndicatorTransforms.Count`; `groupReady.indicators.Length` and its layout; on one `UILobbyShopSelectionPage`: `playerIndicatorsFocus.Count` |
| 11 | Missions | `UILobbyMissions` | lengths of `acceptIndicators`, `rejectIndicators`, `playerIndicators`; their parent layout |
| 12 | Evil owner | `UILobbyEvilOwner` / `UILobbyEvilOwnerPage` | `playerCursors.Length`; `playerInteractionAnchors.Length`; `playerIndicatorLayoutGroup` |
| 13 | Group dialogue | `UIGroupDialogue` | `playerCursors.Count`; `groupReady.indicators.Length` |
| 14 | All | any cloned `UIPlayerCursor` | after `Initialise(clientID)` for a fifth client: colour and name correct (depends on the colour work for players 5+) |

Behaviour checks once a 5+ session can be started in the dev instance: hub entry log for the three exceptions in section 5 (items 1-3); doctor with N+1 potions; trainer room with the generated layout; surgeon framing; pickup of an extra loose weapon and returning it near the racks (`PickupDistanceToRack`).

## 5. Risk ranking

Built (`Racks.cs`): `LobbyExtras` and `LobbyExtras_Rome` each hold two switched-off spare racks (`WeaponRack (2) (off)` at x -5.74 and
`WeaponRack (5) (off)` at x 5.89, z 2.23) with their own in-scene `NetworkObject`. NGO's `PopulateScenePlacedObjects` (308CB90) skips
inactive objects, so a prefix on it dresses and activates them and grows the position and rack arrays first; they then register and
spawn as racks 5 and 6 on every peer and the game's own show/despawn loop handles them. A postfix on `GenerateOptionsForTrainingRoom`
grows `weaponSpawnTypes` to six and picks slots 4 and 5 from the run seed. `LobbyExtras_Senate` has no spares: the count is clamped to
its four racks and the host drops the extra weapons beside them. `shieldSpawnPositions` gets a third spot and `pickupTooltips` two more.

1. `GeneratePotions` throws for 5+ (CONFIRMED). Every peer, every hub entry; takes shop, weapon and skill generation with it. Fix is small (argument clamp) but the added-potion postfix must be identical on all peers.
2. `NetworkSceneRoot.clientStates` `int[4]` plus the `min(count, 4)` wait (CONFIRMED). Server exception on each state report from player 5+, and state changes that do not wait for them. Shared with other scenes; needs a body-replacing prefix.
3. Weapon racks: `weaponSpawnCount` unclamped against a four-entry type array and rack array (CONFIRMED). Host exception in the middle of `OnStateChanged`; shields and equipment racks are then not spawned. One-line clamp fixes the crash; more weapons needs the pickup approach.
4. `spawnPositions[playerIndex]` in `GameLobby.OnStateChanged` (indexing CONFIRMED, length PLAUSIBLE). Aborts the hub setup for everyone.
5. Per-player prefab arrays in the views (cursors, indicators, `UIGroupReady`, trainer pages, health bar prefabs). Each throws inside a view's init or refresh, leaving a half-built screen that cannot be confirmed, which soft-locks the party. Many sites, but one generic "clone last entry to N" helper covers them. The two literal `< 4` hide loops need the clones hidden by hand.
6. Trainer room `layouts[clientCount-1]` (indexing CONFIRMED). Needs new positions designed, not just cloned.
7. Doctor card `new bool[4]` (CONFIRMED). Simple field replacement, but it is per card and must be done on every card instance.
8. Surgeon fit (PLAUSIBLE): four players already fill the screen; 8 probably needs pagination, which is new UI code.
9. Layout squeeze elsewhere (info bar, trainer bar with 30-40 segments, level-up row, potion card row): cosmetic, needs measurement.
10. Balance fallbacks (CONFIRMED): evil owner injury level and tax, and `PlayerCountLevelDifficultyMultiplier` (9F2200, `GladiatorConsts.c:3872`: 2 players 1.6, 3 players 2.15, 4 players 2.6, otherwise 1.0) silently use the solo value for 5+. No crash, but 6 players would be treated as easier than 2.

Not read, so not ranked: `PickupManager.SpawnWeaponRack`, the Twitch poll path on the doctor screen, `SkillGenerator` pool size for 7-9 options, checkpoint and results uses of the info bar.
