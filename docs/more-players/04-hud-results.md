# More players 04: fight HUD, results, end of run, codex, pause, hints

Static research only (decompile in `decomp/src`, layouts in `decomp/rva_dump.txt`). Nothing was run. "Slot" means
`ClientIdentifier.playerIndex` (`Player.PlayerIndex`, +0x20 of the identifier); "colour" means `PlayerData.colorIndex` (+0x20 of
`PlayerData`), which MoreColors already handles. Serialized array and list lengths cannot be read statically: every "length 4" below
is PLAUSIBLE until measured live (section 4).

## 1. Summary

- Most per-player UI here is built in a loop over clients or players and has no cap: result pages, final stats pages, pause info
  bar, off-screen markers, world target markers, history records. These only need layout work.
- Four hard failures come from slot-indexed serialized tables: `UIManager.markerLayouts[slot]` in `Player.OnNetworkSpawn`,
  `UIGameHUD.playerHealthBarPrefabs[slot]` / `playerClientHealthBarPrefabs[slot]`, `UIAgentHealthBar.targetMarkers[slot]` in
  `Player.SetTarget`, and `UIGroupDialogue.playerCursors[i]` / `UIGroupReady.indicators[slot]`. All throw at slot 4. All can be
  fixed by growing the table at runtime; no native literal is involved.
- Literal fours in native code: `RunEndPoses.Initialise` (one model set per player count 1-4, nothing for 5+),
  `UIReveal.SetPlayerName` (`if (3 < playerIndex) return`), `UIInputActionGlyph` (slot 4 collides with `eInputSource.GLOBAL = 4`,
  outline index capped at 3), `UIGameHUD.InitCrowdMeters` (2P/3P/4P templates, local co-op only), the stab-scene formula
  `5 - clientCount`, `UITutorialPopup` P1..P4 fields, `SROptions.TestRunEndFromMenu` clamp 1..4.
- Save rule: a history record with 5+ beasts loads without the mod but breaks the unmodded History codex page
  (`listBeastIcons[i]`). It needs a save guard like the MoreColors one.
- Every array sized by client or player count is indexed by slot, so slots must stay dense (0..N-1) after a disconnect.

## 2. Screens and systems

Columns: What | Where | Index | Kind | At slot 4+ | Remedy | Confidence.
Kinds: **S** serialized array or list on a prefab or scene object (can be grown at runtime); **C** array allocated in code;
**L** literal in native code; **P** prefab with fixed children; **A** one asset set per player count; **O** other.

### 2.1 Fight HUD (`UIGameHUD`, `UIAgentHealthBar`)

There are no fixed per-player panels in a fight. Each agent gets a `UIAgentHealthBar` instantiated under `healthBarLayer` (+0x68)
and kept in `healthBars` (+0x150, keyed by `NetworkObjectId`). `LateUpdate` places it with `Camera.WorldToScreenPoint`
(`UIAgentHealthBar.c:2058`). The prefab for a player's bar is picked by slot. `Awake` (93F0A0, `UIGameHUD.c:1778`) runs
`InitCrowdMeters`, subscribes to the player spawn events, creates a bar for every existing player, then sets up the mission tracker
and wave markers. Fill colour and name come from `playerColors[colorIndex]` and the transport's display name. Money, mission
tracker, wave markers and boss bars are shared, not per player.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `playerHealthBarPrefabs` (+0x48), owner's own bar | `CreateAgentHealthBar` 93FF50, `UIGameHUD.c:3834`, read at `:4061-4064`; same body reached from `OnPlayerSpawned` 941AC0 (`:2909`) | slot | S | `IndexOutOfRangeException`. No bar for that player. Inside `Awake` it aborts the rest of `Awake` (mission tracker, wave markers); inside the spawn event it aborts the rest of `Player.OnNetworkSpawn` | Postfix on `UIGameHUD.Awake` is too late (the loop is inside it): use a prefix on `Awake` or on `CreateAgentHealthBar` that grows both arrays to the player cap with entry `i % 4`. Colour is applied later by colour index, so reusing a prefab is safe if the four differ only in tint | CONFIRMED (code); length 4 and prefab differences PLAUSIBLE |
| `playerClientHealthBarPrefabs` (+0x50), other players' bars and the reduced bar (`GetCantSeeStamAndHealthLevel == 1`) | same function, `:4061` and `:4096-4104` | slot | S | same throw, on every machine that draws that player | same prefix | CONFIRMED |
| `UIAgentHealthBar.targetMarkers` (+0x120): one "player N targets this" marker per slot on every bar (enemy, boss, player) | `SetTarget` 91C060 `UIAgentHealthBar.c:2403` (bounds `:2438`); `HideTarget` 919450 `:2511`; callers `Player.SetTarget` 787820 `Player.c:20813`, `Player.ClearTarget` 763A90 | slot | S, P | `IndexOutOfRangeException` inside `Player.SetTarget`. First target: thrown after `NetworkAgent.SetTarget`, so the target is set but the caller is cut short. Later changes: `HideTarget` throws before `NetworkAgent.SetTarget`, so the target can never change | Cheapest: prefix on `SetTarget` and `HideTarget` that rewrites `playerIndex` to `playerIndex % targetMarkers.Length` (shares a marker). Proper: in a prefix on `UIAgentHealthBar.Initialise` (9194A0) clone the last marker under its parent and grow the array, then offset it | CONFIRMED (code); length 4 PLAUSIBLE |
| Marker setup loop `for i < min(targetMarkers.Length, PlayerCount)` → `TargetMarkerOnHealthBar.Setup(i)` | `UIAgentHealthBar.c:636-652`; `Setup` 8CD400 | slot, then colour | clamp in code | no throw; markers past the array are never coloured | fixed by growing the array | CONFIRMED |
| Bar fill and name tint `playerColors[colorIndex]` | `UIAgentHealthBar.c:432-436` | colour | colour table | MoreColors | none | CONFIRMED |
| Off-screen marker, one per owned player with skill 0xD7 | `RefreshOffscreenPlayerMarkers` 941D80 `UIGameHUD.c:2618`; `UIOffscreenPlayerMarker.Initialise` 9D1FC0 | colour (`PlayerData.PlayerColor`) | instantiated per player, dictionary by object id | works | none | CONFIRMED |
| Crowd meters: one per LOCAL player. 1 local: the scene's `crowdMeter` (+0x138). 2: clones of `crowdMeter2P` (+0xD8). 3: `crowdMeter3P` (+0xE0). 4 or more: `crowdMeter4P` (+0xE8), `count` clones under the template's parent | `InitCrowdMeters` 941220 `UIGameHUD.c:1649`, chain at `:1710-1719`; bound in `CrowdManager.StartLevel` BA1FF0 `CrowdManager.c:1199` (`allCrowdMeters[i].Init(localPlayers[i].PlayerIndex)`) | local player order | L, A | no throw. 5+ local players get 5+ clones of the 4P template in a container sized for four. Online with one local player per machine is unaffected | layout only: postfix on `InitCrowdMeters` scales or re-spaces the clones' parent when `allCrowdMeters.Count > 4` | CONFIRMED (code); container layout PLAUSIBLE |
| `CrowdManager.playerCrowdDatas` (+0xB0) = `new PlayerCrowdData[PlayerCount]`, indexed by slot | `CrowdManager.c:1062-1063`, `CrowdAnimator.c:1034`, `:1063` | slot | C, sized by count | fine while slots are dense | none (fight-mechanics area) | CONFIRMED |
| Wave markers: `Exception` when non-boss waves > 4 | `UIGameHUD.c:2049` | not per player | L | n/a unless another mod part adds waves | none | CONFIRMED |

### 2.2 Afflictions and buffs strip (`UIPlayerInfoBar`, `UIPlayerInfoPage`)

The strip of injuries, skills, tattoos and health is `UIPlayerInfoBar`. It is not in the fight HUD: its holders are `UIGamePause`
(+0xC8), the hub screens and the result pages (UI types `LOBBY..EVIL_OWNER`, `RESULTS = 8`). `Start` (9D4E80,
`UIPlayerInfoBar.c:15`) instantiates `pagePrefab` once per `NetworkSession.Clients` entry under `pageLayout` (+0x28, a
`LayoutGroup`) and sets the sibling index to the slot. Status icons in a fight are `UIStatusEffectPopup`s spawned on the agent's
own health bar (`statusEffectRoot` +0xC8).

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| One page per client | `UIPlayerInfoBar.c:15-170` | slot (sibling order) | loop, `LayoutGroup` | N pages; no throw | layout only (section 3) | CONFIRMED |
| `decalOverrides` (+0x40) applied when `pages.Count > 3` and camera aspect below the entry's threshold | `UIPlayerInfoBar.c:210` | player count | L (threshold) | still applied at 5+ | none | CONFIRMED |
| Compact page mode when `PlayerCount > 3`: container padding 6 instead of 10, tighter spacing | `UIPlayerInfoPage.Initialise` 9D6940, `UIPlayerInfoPage.c:944-975` | player count | L (threshold) | 5+ uses the same compact mode as 4 | none; a postfix can shrink further | CONFIRMED |
| `GetPlayerInfoPage(int)` searches pages by slot | 9D4810 `UIPlayerInfoBar.c:473` | slot | list search | works | none | CONFIRMED |

### 2.3 World-space per-player UI

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `UIManager.markerLayouts` (`List<UIMarkerLayout>` +0x78) read as `markerLayouts[playerIndex]`, twice: parent for the new `InteractionMarker` (`markerLayoutRoot` +0x30) and its home layout | `Player.OnNetworkSpawn` 77F4F0, `Player.c:4365` and `:4383` (owner only) | slot | S, P | `ArgumentOutOfRangeException` on the owner's machine. Everything after it in `OnNetworkSpawn` is skipped: target marker, beast model and colour, `PlayerManager.OnPlayerSpawned` (`:4506`). The player is never registered | Prefix on `Player.OnNetworkSpawn` (or postfix on `UIManager.Awake`): clone the last `UIMarkerLayout` under the same parent and add it to the list until `Count` reaches the cap | CONFIRMED (code); count 4 PLAUSIBLE |
| Marker pool by target: `FindLayoutForMarker` reuses a layout already on the same target, else the marker's home layout, else any free one; none free logs an error and shows nothing | A6B500 `UIManager.c:2786` | target | S | fine once the list has one layout per player | same fix | CONFIRMED |
| `InteractionMarker` colours `playerColors` / `playerColorsDark` | `Initialise` B53010 `InteractionMarker.c:153` | colour | colour table | MoreColors | none | CONFIRMED |
| World `TargetMarker` (one per owned player, `GameLibrary.targetMarkerPrefab` under `agentOverlayRoot`), `AttractMarker`, `TelegrapherArc` | `OnTargetSet` 8CDCA0, `Activate` 671340, `TelegrapherArc.c:459` | slot → `GetPlayerDataByIndex` → colour | search by slot, colour table | works; `GetPlayerDataByIndex` (7FACB0) is a search, no cap | none | CONFIRMED |
| Ground ring `playerIndicator` (+0x6B0): `playerIndicatorColorP1` if slot 0, else `...P2` | `Player.c:4492-4503` | slot (0 or not) | L | works | none | CONFIRMED |
| Popups above a player (`ShowBuffPopup` stack index, `UINewInjury`, damage popups, downed/revive state on the health bar) | `UIGameHUD.c:3415-3833` | agent reference | instantiated per event | works | none | CONFIRMED |
| `PlayerIndicatorSwap.sprites[idx]` | 8999F0 | own counter, cycles modulo length | S | not per player | none | CONFIRMED |

### 2.4 Cursors and glyphs

`UIPlayerCursor` instances belong to the lobby, hub, group dialogue and reconnect screens (other reports, and 2.10). The class
itself is colour-indexed except `InitialiseLocal`. `UIInputActionGlyph.inputSource` (+0x20) stores the slot directly in an enum
`PLAYER_ONE..PLAYER_FOUR = 0..3, GLOBAL = 4`.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `inputSource = playerIndex`; value 4 means GLOBAL | `SetInputSource` 975380 / 975500 (`UIInputActionGlyph.c:774`, `:846`); `RefreshInputSource` 974D20 `:911` (`!= 4` at `:1002`) | slot | L (enum value) | Slot 4 is read as GLOBAL: with 2+ local players its glyphs show the last active device, not that player's. Slots 5+ resolve correctly through `GetClientByPlayerIndex`. With one local player per machine the global input is already that player's | Prefix on `RefreshInputSource` with a side table (glyph → real slot, filled by prefixes on both `SetInputSource`): for slot 4 run the body with `GameInput.GetClientInput(GetClientByPlayerIndex(4))` | CONFIRMED |
| Outline colour: `GetPlayerColourFromInputSource` returns the colour index (4 for GLOBAL); `SetOutlines` does nothing for GLOBAL, replaces any value above 3 with `inputSource`, then renames sprites to `<name>_<outline>` | 974630 `:1236` (`:1282`); 975650 `:1125` (`:1161-1163`) | colour, falling back to slot | L | Slot 4: no outline pass. Slots 5-7 with a colour above 3: sprite `<name>_5..7`, which the TMP sprite asset probably lacks, so the outline glyph is blank or a fallback | Prefix on `SetOutlines`: pass `outline % 4` (or the nearest stock colour) | CONFIRMED (code); missing sprites PLAUSIBLE |
| `UIPlayerCursor.SetColor(colourIndex)`: `playerColors`, `pointerHands` (+0x60), `readyHands` (+0x68) | 9D3830 `UIPlayerCursor.c:315` | colour | S | MoreColors grows these | none | CONFIRMED |
| `UIPlayerCursor.InitialiseLocal(playerIndex)`: label "P{n+1}", `playerColors[playerIndex]`, `SetColor(playerIndex)` | 9D3040 `UIPlayerCursor.c:253`; only caller `UIGameServerLobby.Initialise` 965450 | slot used as colour | colour table | throws when slot >= table length (stock: 4). With MoreColors it shows colour number = slot until `RefreshCursors` sets the real one | lobby report; tables of at least max players, or a prefix that clamps | CONFIRMED |
| `UIPlayerColourise.Set(...)` | 9D2D50 `UIPlayerColourise.c:1` | colour | colour table | MoreColors | none | CONFIRMED |
| `UIControlGlyph.SetControlText`: text side chosen by `slot != 0` / `slot != 2` | 927FE0, `UIControlGlyph.c:265-268` | slot | L | slots 4+ take the "other" side; cosmetic (tutorial) | none | CONFIRMED |
| `UIClientNavigation`, `UIClientNavigationButton.ownerPlayerIndex`, `GameInput.clientInputs` | type layouts | client id | dictionaries | no fixed tables | none | CONFIRMED |

### 2.5 Level result (`UIGameResult`, `GameLevel` result steps)

`UIGameResult` is the victory or defeat banner and a "waiting for <player>" line; no per-player widgets. The host tracks who has
finished each result step in `GameLevel.resultStepComplete` (+0x178), `new bool[Clients.Count]`, indexed by slot.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `resultStepComplete[playerIndex]` | alloc `GameLevel.c:5363` (OnNetworkSpawn 6BEC50); write `GameLevel.c:10316` (ResultStepCompleteRpc 6C17A0) | slot | C, sized by count | fine while slots are dense, else `IndexOutOfRange` on the host | none | CONFIRMED |
| Wait name `Clients[playerIndex]` after a `< Clients.Count` check | `UpdateWaitName` 9502E0 `UIGameResult.c:609` | slot | list lookup | works | none | CONFIRMED |

### 2.6 Crowd result page (`UIGameResultCrowd`, `UIGameResultCrowdPage`)

`Initialise` (94F0B0, `UIGameResultCrowd.c:1677`) loops over `NetworkSession.Clients`, instantiates `pagePrefab` (+0x30) under
`pageLayout` (+0x38, `LayoutGroup`) and adds it to `pages` (+0xA8). Only the anchored Y is set in code. Each page has its own
`UI3DView` / `UI3DCamera` / `UI3DRoot` and its own model; `UI3DRoot.Update` follows the view's screen position.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| One page per client | `UIGameResultCrowd.c:1986` | client order | loop, `LayoutGroup` | N pages | layout only | CONFIRMED |
| Name, health bar, heart tints | `UIGameResultCrowdPage.Initialise` 954EB0 `UIGameResultCrowdPage.c:776` | colour | colour table | MoreColors | none | CONFIRMED |
| Pose trigger `poseIndex` (+0x158) = day + slot, `% 4` and `% 8` | `UIGameResultCrowdPage.c:1999`, `:2010`, `:2099` | slot | modulo | players share poses | none | CONFIRMED |
| MVP indexes into `pages` | `AnimateIn` 9398A0 `UIGameResultCrowd.c:915` | position in Clients | list | works | none | CONFIRMED |

### 2.7 Final stats and awards (`UIGameResultFinalStats`, `...Page`, `...Value`)

`GameLevel.FinalStatsCoroutine` (6DB700, `GameLevel.c:1951`) only opens the view. `Initialise` (959540,
`UIGameResultFinalStats.c:620`) makes one solo page for the local client and one group page per client under
`groupPlayerPageLayout` (+0xC0, `LayoutGroup`), kept in `groupPlayerPages` (+0xD0). Awards come from
`RunDataManager.AssignEndRunAwards` (7F16E0), which sizes its arrays by `PlayerManager.PlayerCount` and gives each player up to
three awards, shown in the page's serialized `awards[]` (+0x70). Each page embeds a `UIPlayerInfoPage` (+0xC0, UI type 8).

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| Group page per client | `UIGameResultFinalStats.c:818-845` | client order | loop, `LayoutGroup` | N pages | layout only | CONFIRMED |
| `awards[clientID.playerIndex]` | `UIGameResultFinalStats.c:846-850`; array from `RunDataManager.c:17827` | slot | C, sized by count | fine while slots are dense | none | CONFIRMED |
| Award pick for a player with few candidate categories: random pick retried while already chosen | `RunDataManager.c:18287` | slot | loop in code | not a player-count limit by itself; the decompile does not settle whether fewer than 3 candidates ends in duplicates or a stall | watch `Player.log` with 6-8 players; replace the body by a prefix if it stalls | PLAUSIBLE |
| Page tint and model | `UIGameResultFinalStatsPage.Initialise` 957030 `UIGameResultFinalStatsPage.c:346` | colour | `PlayerColor`, `AgentModel.SetColor` | MoreColors | none | CONFIRMED |

### 2.8 End-run poses (`RunEndPoses`, `EndRunPlayerModel`, `PlayerEndPoses`)

`RunEndPoses.Initialise` (818B90, `RunEndPoses.c:79`) runs once, from `SenateEntrance.ExitAnim` (final-boss win). Each of the four
model sets is switched on only when `players.Count == N`. It then walks the players, calls `PushInputBlock`, picks the set with an
`if count == 1..4` chain and applies `set[PlayerIndex]`. `PlayerEndPoses` is a second system reached only from the debug option
`SROptions.SpawnEndGamePoses` (8AF560).

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `modelsPlayerCount1..4` (+0x48..+0x60) | toggles `RunEndPoses.c:158-224`; `PushInputBlock` `:242`; selection `:247-268`; `LogError` and return `:281` | slot, set chosen by player count | A, L | with 5+ players every set stays off, the first player gets an input block, the error is logged and the loop exits. No throw: empty podium, the other players keep input | Postfix when count > 4: switch on the 4-player set and its parents, clone `EndRunPlayerModel`s for the extras and place them, `ApplyPlayerData` for each, `PushInputBlock` for every player after the first. The literals cannot be changed from a prefix | CONFIRMED |
| Crown material, hair | `EndRunPlayerModel.ApplyPlayerData` 699490 `EndRunPlayerModel.c:316`, `ApplyLook` `:421` | colour | S | MoreColors | none | CONFIRMED |
| `PlayerEndPoses.playerModelTransforms` (+0x20), `List[i]` | `InitialisePlayerModels` 7D3BB0 `PlayerEndPoses.c:201` (read `:289`) | position in the sorted player list | S | `ArgumentOutOfRange` once players exceed the list | debug only | CONFIRMED |

### 2.9 Meta progression reveal and unlock popups

`GameLevel.MetaProgressionCoroutine` (6DCB70) uses only the local client's data: one reveal per machine.
`GameLevel.UnlocksCoroutine` (6E08A0) plays one `RevealExperience` per entry of `PlayerManager.localPlayers`, in sequence, no cap.
`UIItemAscensionIncrease`, `UIAchievementPopup`, `UIDemoComplete`, `YouDiedAnim`, `UIDayTransition` have no per-player slots.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `UIReveal.SetPlayerName(playerIndex)`: `if (3 < playerIndex) return;` after hiding the label. Callers: RevealInjury, RevealUpgrade, RevealPotion, RevealSurgery, RevealForgottenSkill | A0CC20 `UIReveal.c:11655` (test at `:11696`) | slot | L | name label stays hidden for slots 4+; no throw | Prefix that runs the body for slot > 3: find the client, set `playerNameText` (+0x2F8) text and colour, show it | CONFIRMED |
| Name colour in the same function | `UIReveal.c:11787` | colour | colour table | MoreColors | none | CONFIRMED |
| Meta bar fill colour | `UIMetaProgressionReveal.Setup` 9CEEC0 `UIMetaProgressionReveal.c:1834` | colour | colour table | MoreColors | none | CONFIRMED |

### 2.10 Codex history

`NetworkSession.SaveHistoryCodexRpc` (753780, `NetworkSession.c:11419`) builds one `PersistentData.CodexHistory` per finished run
with `beastHistoryData = new CodexHistoryBeast[playerDatas.Count]`, one entry per player (`PlayerData.FillHistoryCodex` 7AE3B0).
`Data.AddHistoryCodex` caps the list at 500 records. `UICodexHistory.InstantiatePages` (coroutine, 24 per batch) creates one
`UICodexHistoryPage` per record. The collapsed row shows one beast icon per player from the serialized `listBeastIcons`; the
expanded view instantiates one `UICodexPlayerInfoPage` per beast under a `HorizontalLayoutGroup`.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| Record array `beastHistoryData` (+0x10) | `NetworkSession.c:11419` | iteration order | C, sized by count | N entries | none in a modded game | CONFIRMED |
| Collapsed row `listBeastIcons` (`List<Image>` +0x70), `listBeastIcons[i]` for every beast | `UICodexHistoryPage.Initialise` 900180 `UICodexHistoryPage.c:438`, loop `:623-668` | beast order | S, P | `ArgumentOutOfRangeException` at beast index = list count, inside the coroutine: that page is half-built and no later page of the batch is created | Prefix on `Initialise`: clone the last icon under `listBeastIconGroup` (+0x58) and add it until `Count >= beastHistoryData.Length` | CONFIRMED (code); count 4 PLAUSIBLE |
| Expanded per-beast pages | `SetExpanded` 900BC0 `UICodexHistoryPage.c:691` | beast order | loop, parent `playerInfoGroup` (+0x68) | N pages in one horizontal group | layout only | CONFIRMED |
| Name tint `playerColors[beast.colorIndex]` | `UICodexPlayerInfoPage.Initialise` 91E280 | colour | colour table | MoreColors | none | CONFIRMED |
| `UICodexPlayerInfoPage.Initialise(Checkpoint, playerIndex)` hides itself when `playerIndex >= checkpoint players` | 91E3C0 | slot | range check | nothing shown | none | CONFIRMED |

**Save without the mod.** Newtonsoft loads an array of any length, so the save loads. Opening Codex > History in an unmodded game
then throws at the first record with 5+ beasts and the list stops there. To keep the project rule, write at most four entries in
`beastHistoryData` and park the rest under an extra key the game ignores (as MoreColors `SaveGuard` does), restoring them after
load.

### 2.11 Pause, reconnect, group ready and dialogue

`UIGamePause` has no player list, kick or invite; its only per-player part is the info bar (2.2). `UIGameReconnectLobby` shows one
status row per client from a serialized array. `UIGroupDialogue` is the shared "everyone press to continue" dialogue;
`UIGroupDialogueRpc.TriggerDialogue` (85C700) builds a state with `clientCount = Clients.Count` and `ready[]` / `stabsCompleted[]`
of that size, and `Refresh` loops `i < clientCount` over two fixed tables. `UIGroupReady` is also used by the hub shop and
evil-owner screens.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `UIGroupDialogue.playerCursors` (`List<UIPlayerCursor>` +0x80), `playerCursors[i]` | `Refresh` 971E80 `UIGroupDialogue.c:346`, loop about `:790-880` | slot | S, P | `ArgumentOutOfRangeException` on first show; the refresh aborts on every state update. This dialogue gates progress in hub and story scenes | Postfix on `UIGroupDialogue.Initialise` (971B70) or prefix on `Refresh`: clone a cursor and add it to the list | CONFIRMED (code); count 4 PLAUSIBLE |
| `UIGroupReady.indicators` (`RectTransform[]` +0x28), `SetFocus(playerIndex, ...)` | 973FE0 `UIGroupReady.c:416` | slot | S, P | `IndexOutOfRangeException` | Postfix on `UIGroupReady.Awake` (973BC0): clone the last indicator and grow the array | CONFIRMED (code); length 4 PLAUSIBLE |
| `UIGroupReady.GetCursorTarget(playerIndex)` | 973DA0 `UIGroupReady.c:663` | slot | range-checked | returns null | fixed by growing the array | CONFIRMED |
| Stab scene: `requiredStabs = clientCount == 2 ? 2 : 5 - clientCount` | `UIGroupDialogue.c:698-704`; `< 5` gate in `Update` `:1107` | player count | L | 5 players need 0 stabs, 6 need -1: nobody stabs | Postfix on `Refresh`: set `requiredStabs` (+0xB4) to 1 when below 1 | CONFIRMED (formula); in-game effect PLAUSIBLE |
| `UIGameReconnectLobby.playerStatuses` (+0x48) | `Refresh` 94DE90 `UIGameReconnectLobby.c:425` | slot | S, P; loop bound is the array length | clients past the array get no row; connected count and "all connected" ignore them | Postfix on `UIGameReconnectLobby.Awake` (94DA30): clone the last row and grow the array | CONFIRMED (code); length 4 PLAUSIBLE |
| `GameReconnectLobby.UIState` arrays (`displayNames`, `connected`, `navState`, `ready`) | ctor 741B50 | slot | C, sized by count | fine | none | CONFIRMED |
| `UIProfileSwap`, `UIErrorMessage`, `UISceneTransition`, `UIDayProgress(+Page)`, `SupportReportPanel` | type layouts | n/a | no per-player fields | none | none | CONFIRMED |

### 2.12 Hints, Twitch, tutorial

`HintContext.Build` (AEE8E0) sets `playerCount = PlayerManager.PlayerCount`; `HintPlayerCount.Test` (AEF890) is
`min <= playerCount && (max < 0 || playerCount <= max)`, defaults min 1 and max -1. `PollResult.votes` is sized by option count
(injuries, not players); `TwitchManager.NewPoll` (A63830) only checks the choice count; there is no poll UI in fights.
`TutorialManager.State(clientCount)` sizes its counters by client count and `UIGameTutorial` makes one glyph per player.
`TutorialManager.StartChainFollow` (8D90B0) indexes `GameLevelTutorial.playerWaitTransforms` (four in the scene) by
player index; `Hub.WaitSpots` adds spots for players 5 and 6. `UITutorialPopup.SetProgressText` has no live caller.

| What | Where | Index | Kind | At slot 4+ | Remedy | Confidence |
| --- | --- | --- | --- | --- | --- | --- |
| `HintPlayerCount` range | AEF890 `HintPlayerCount.c:1` | player count | data on hint assets | a hint with `max = 4` is not offered at 5+ | none; optionally raise `max` | CONFIRMED |
| `UITutorialPopup.progressTextP1..P4` (+0x100..+0x118), `tickP1..P4` (+0x120..+0x138), picked by `if index == 1/2/3 else P1` | `SetProgressText` A1F2C0 `UITutorialPopup.c:347` | slot | L, P | slot 4+ overwrites player 1's line | low priority; replace the body by a prefix and clone a line | CONFIRMED |
| `UIDialogueManager.SetTutorialProgress(current[], max, player)` | 9351F0 `UIDialogueManager.c:690` | slot | C, sized by count | fine | none | CONFIRMED |

### 2.13 Debug options for result screens (`SROptions`)

- `RunEndWin` (8AE6F0): needs a level not yet in results; forces the final day and calls `EnemyManager.DebugSkipRpc`.
- `RunEndLoss` (8AE660): calls `GameLevel.Debug_ForceRunLossRpc`.
- `TestRunEndFromMenu(win)` (8AFB50, state machine 8CB1C0 `SROptions.c:683`): main menu only. Clamps `TestRunEndPlayers` to 1..4
  (`SROptions.c:913-927`), hosts solo or local, adds players, starts a run, sets beasts and crowd score, loads the arena, waits one
  second, then calls `RunEndWin` or `RunEndLoss`.
- `AddTestRunEndLocalPlayers(int)` (8A15C0, static, `SROptions.c:13773`): no cap of its own. Adds the keyboard, then creates virtual
  gamepads (`InputSystem.AddDevice<Gamepad>(TestRunEndPadName)`) and calls `transport.AddLocalClient(device)` until
  `ConnectedClients.Count` reaches the target; logs an error and stops if a join does not raise the count. The real cap is inside
  `AddLocalClient` (session report).

### 2.14 Seen on the way, other reports' areas

- `NetworkSceneRoot..ctor` (A34DA0, `NetworkSceneRoot.c:665`): `clientStates = new int[4]`; `NotifyStateRpc` (A34250) indexes it by
  slot with a literal `< 4`. Every scene root inherits it.
- `PersistentData.SessionData..ctor` (8B1EA0, `PersistentData.c:8836`): six seat arrays of literal size 4 (`SeatSelected`,
  `BeastsSelected`, `BeastVariantsSelected`, `GendersSelected`, `CosmeticsSelected`, `ColourSelected`).

## 3. Layout proposals

No screen here positions players with per-index anchors in code. Everything that fills up is a `LayoutGroup` child or a fixed
prefab child, so the limits are prefab data.

| Screen | What the code allows | Cheapest |
| --- | --- | --- |
| Pause info bar (and hub bars) | Pages under one `LayoutGroup`; the page already has a compact mode for 4 players and pages its injury and skill icons (`visualIndexBegin/End`, overflow arrows). No pagination of players | Scale the `pageLayout` transform by `4 / N` in a postfix on `UIPlayerInfoBar.Start` (0.67 at 6, 0.5 at 8). Second row: reparent into a grid; costs vertical space the hub screens may not have |
| Crowd result pages | `LayoutGroup`; code sets only Y. 3D models follow their page | Scale the layout container by `4 / N` in a postfix on `UIGameResultCrowd.Initialise`; the per-page render texture size is fixed, so 8 views cost 8 textures |
| Final stats group pages | `LayoutGroup`; solo view is one page for the local client and is unaffected | Same scale in a postfix on `UIGameResultFinalStats.Initialise`. A second row is possible but each page embeds a full info page |
| Codex history | Both rows are `HorizontalLayoutGroup`s | Collapsed: icons flow in once cloned. Expanded: scale `playerInfoGroup` |
| Crowd meters (local co-op) | Clones of the 4P template under the template's parent | Scale or re-space the parent when more than 4; only matters with 5+ players on one machine |
| Target markers on health bars | Fixed children per slot on each bar | Share markers (`slot % 4`) first; clone and offset later |
| Group ready indicators, reconnect rows | Fixed children | Clone under the same parent; if the parent has no layout group, offset by the spacing of the last two children |
| End-run podium | Fixed model transforms per player count | Clones offset behind or beside the 4-player set; needs a look at the scene |

Result and dialogue animations stagger per page, so they get longer with more players.

## 4. Live checks needed

All through `tools\dev\cb.ps1`. A probe method that prints a field's array or list length and the child count and layout
components of a transform would cover most of these.

Lengths and prefab data (expected 4 unless noted):
1. `UIManager.markerLayouts.Count`; whether the layouts share a parent with a layout group.
2. `UIGameHUD.playerHealthBarPrefabs.Length`, `playerClientHealthBarPrefabs.Length`; what differs between the entries (sprite,
   frame, number text) to confirm that reusing `i % 4` is harmless.
3. `UIAgentHealthBar.targetMarkers.Length` on `healthBarPrefab`, each player bar prefab, `bossHealthBars[]`, `playerDeadMarker`,
   `bossHealthMarker`; the markers' parent and their X offsets.
4. `UIGroupReady.indicators.Length`, `UIGroupDialogue.playerCursors.Count`, parent layout of the indicators.
5. `UIGameReconnectLobby.playerStatuses.Length` and its parent layout.
6. `UICodexHistoryPage.listBeastIcons.Count`; whether `listBeastIconGroup` lays out a fifth icon.
7. `UIPlayerInfoBar.pageLayout`, `UIGameResultCrowd.pageLayout`, `UIGameResultFinalStats.groupPlayerPageLayout`: component type,
   spacing, padding, child control and expand flags, page prefab width, container width.
8. `UIGameResultFinalStatsPage.awards.Length` (expected 3).
9. `RunEndPoses`: length of each `modelsPlayerCountN`, each model's parent, room on the podium.
10. `UIGameHUD.crowdMeter2P/3P/4P`: parents and their layout components.
11. TMP sprite asset used by `UIInputActionGlyph.outlines`: which `_N` suffixes exist.
12. Any `HintDef` with `HintPlayerCount.max == 4`.

Behaviour, once the session cap is lifted (needs several local players):
13. Do not use `TestRunEndWinFromMenu` (clamped to 4). Enter the local co-op lobby (`invoke UIMainMenu NavigateTo False 0 0 True`,
    then `... True 1 0 True`), call the static `SROptions.AddTestRunEndLocalPlayers(N)` through a new probe method (`Probe.Opt`
    only calls parameterless instance options), ready up and start the run.
14. In the arena: `Player.log` for exceptions from `Player.OnNetworkSpawn`, `UIGameHUD.Awake`, `Player.SetTarget`; screenshot of
    the bars; check that players 5+ can change target.
15. `call MoreColors.Probe.Opt SkipToNextGameState` to reach the crowd result page; screenshot. `Probe.Opt RunEndLoss` and
    `Probe.Opt RunEndWin` for the final stats screen; screenshot both views; check `AssignEndRunAwards` in `Player.log`.
16. A real final-boss win (or `SenateEntrance.ExitAnim`) for `RunEndPoses`; `Probe.Opt SpawnEndGamePoses` for `PlayerEndPoses`.
17. Pause in a fight: screenshot of the info bar with 6 and 8 players at 16:9 and 16:10.
18. A group dialogue in the hub with 5+ players; the stab scene (dialogue trigger 0x12) with 5 and 6 players.
19. Sandbox save: `SaveHistoryCodexRpc` with 5+ players written with `Probe.Save` to a named file, then Codex > History with the
    mod and without it.
20. Local co-op with 5 local players: glyphs of the player in slot 4 (GLOBAL collision) and outline colours of slots 5+.

## 5. Risk ranking

1. **`Player.OnNetworkSpawn` → `markerLayouts[slot]`**: the owner's player is left half-spawned and unregistered. Blocks everything
   for slot 4+ until the list is grown. Fix is small.
2. **`UIGameHUD` health bar prefab arrays**: throws on every machine for every player in slot 4+, and aborts `UIGameHUD.Awake`
   when such a player already exists. Fix is small.
3. **`targetMarkers[slot]` in `Player.SetTarget`**: targeting breaks for slot 4+. Fix is small (index remap) or medium (clone).
4. **`UIGroupDialogue.Refresh` / `UIGroupReady.SetFocus`**: the shared dialogue throws for 5+ clients and it gates progress.
5. **`RunEndPoses`**: empty podium and unblocked input on a final win with 5+; needs cloned models and placement. Medium.
6. **History codex and the save rule**: unmodded game breaks on a 5+ record; needs a save guard plus the icon clone.
7. **Dense slots**: `resultStepComplete`, `awards`, `playerCrowdDatas`, reconnect state are sized by count and indexed by slot.
   A gap after a disconnect throws. Depends on the session layer.
8. **Layout overflow** on the info bar, crowd result and final stats pages: unknown until the layout groups are measured;
   scaling is cheap.
9. **Reconnect lobby rows**: clients past the fourth are invisible and not counted.
10. **Glyphs**: slot 4 is GLOBAL, outline sprites for 5-7 probably missing. Cosmetic online, wrong prompts in local co-op.
11. Cosmetic: `UIReveal.SetPlayerName`, tutorial progress lines, stab count, `UIControlGlyph` side, award pick loop (unconfirmed).
