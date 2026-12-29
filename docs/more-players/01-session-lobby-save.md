# More players: session, netcode, lobby and save

Static analysis only (decompile in `decomp/src`, machine code of `gh/GameAssembly.dll`). Nothing here was run in the game.
RVAs are for the build the `decomp/` dump was made from. "CONFIRMED" means the code was read; "PLAUSIBLE" means inferred.

## 1. Summary

- The limit is not one constant. `MAX_PLAYERS` is inlined as the literal 4 in about 120 machine-code sites in this area:
  array sizes, loop bounds, `index > 3` guards, three connection gates and two fixed-size network serialisers.
- Nothing at index 4+ corrupts memory. Every array access is bounds-checked, so the failures are exceptions
  (`IndexOutOfRangeException`), silent ignores (`if (playerIndex > 3) return`) or a 5th player that is simply not drawn.
- The slot allocator itself (`ClientIdentifier.Assign`) and the player lists (`PlayerManager`, `NetworkSession.Clients`,
  `GameInput` device maps, `RunDataManager.playerDatas`, the checkpoint types, the reconnect lobby state) are already dynamic.
- Recommended approach: one verified byte-patch table (RVA, expected instruction, new immediate; all or nothing, like
  MoreColors) that raises every literal to a fixed capacity `CAP` (8), plus a small number of Harmony patches where a value
  is a parameter (`SteamMatchmaking.CreateLobby`, Relay allocation) or where logic must change (`AssignPlayerColor`,
  restore names, save guard), plus runtime cloning of the four-of-everything scene and UI objects.
- The patched serialisers change the wire format, so a modded and an unmodded game can never share a lobby. The handshake
  is cheap: tag `GladiatorConsts.BuildFlavour` in the network paths; stock code on both sides then refuses the connection.
- Save: a checkpoint or history entry with more than 4 players breaks the unmodded game (lobby spawn throws, history page
  throws). The mod must keep those out of the stock save fields and hold them in a side store.
- Hardest parts: the lobby scene and UI (four cells, four pages), not the netcode. Cheapest proof: local co-op with a 5th pad.

## 2. Findings

Kinds: **LIT-ARR** array allocated in code with a literal size; **LIT-LOOP** literal loop bound; **LIT-GUARD** literal
`index > 3` check; **LIT-ARG** literal passed as an argument; **NET** fixed-size network serialisation; **PREFAB** serialized
array on a scene or prefab object (can be grown at runtime); **FIELDS** hard-coded separate fields; **OTHER**.

Byte-patch notes: `cmp r32,4` and `cmp [mem],4` carry the 4 as the last byte of the instruction; `mov edx,4` is
`BA 04 00 00 00`; `lea edx,[r8+4]` is `41 8D 50 04` (r8 is zero there). A guard `cmp x,3` becomes `CAP-1`.
The patcher must check the expected instruction at each RVA before writing anything.

### 2.1 Connection gates (transport)

Three transports exist. `NetworkManagerEx.CreateTransport` (0xA32BD0) picks `SteamTransportController` unless
`transportType == 1` (then `UnitySteamTransportController`: Steam lobby plus Unity Relay). `UnityTransportController` is not
created there.

| What | Where | Kind | At player 5+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Steam lobby size: `SteamMatchmaking.CreateLobby(type, 4)` | `SteamTransportController.<CreateOnlineLobby>d__44.MoveNext` 0xA39BF0 (`SteamTransportController.c:352`), arg at 0xA39D7E. `UnitySteamTransportController.<CreateOnlineLobby>d__37` 0xA45120 (`:344`), arg at 0xA4536B | LIT-ARG | Steam refuses the 5th member before any game code runs | Harmony prefix on `Steamworks.SteamMatchmaking.CreateLobby` (0xC8BB00) with `ref int cMaxMembers`, or byte patch, or `SetLobbyMemberLimit` (0xC8CDB0) after creation. The game never reads the member count or limit back | CONFIRMED (argument recovered from disassembly; Ghidra drops it) |
| Relay allocation: `CreateAllocationAsync(4, null)` | `UnitySteamTransportController.<StartHostWithRelay>d__48` 0xA4E1A0, literal at 0xA4E31D; `UnityTransportController.d__29` 0xA4DBE0, literal at 0xA4DD2C | LIT-ARG | Relay refuses the connection | Harmony prefix on `Unity.Services.Relay.WrappedRelayService.CreateAllocationAsync(int maxConnections, string region)` 0x3468350. Only matters if the relay transport is the live one | CONFIRMED (literal); whether the count excludes the host is PLAUSIBLE |
| Approval: deny when `NetworkManager.ConnectedClientsIds.Count >= 4` | `ConnectionApproval`: Steam 0xA36050 (`SteamTransportController.c:2619`) `cmp eax,4; jge` at 0xA362D5; UnitySteam 0xA511D0 (`:3721`) at 0xA5144F; Unity 0xA54280 (`:1929`) at 0xA54562 | LIT-GUARD | Connection denied with the stock "lobby full" reason | Byte patch the immediate (3 sites). A postfix cannot undo it cleanly because the response is already filled | CONFIRMED |
| Other approval checks (not limits): lobby open flag, connection type ONLINE, payload size, `Application.version`, `GladiatorConsts.BuildFlavour`, reconnect whitelist `sessionPlayers` | same functions | OTHER | none | Used for the handshake, see 3.3 | CONFIRMED |
| Local co-op join: refuse when `connectedClients.Count >= 4` | `AddLocalClient`: Steam 0xA35340 `cmp dword [rax+0x18],4; jge` at 0xA3540C; UnitySteam 0xA50540 at 0xA50609; Unity 0xA53950 at 0xA539DE. Called from `GameServerLobby.OnDeviceActivity` 0x6F2450 (`GameServerLobby.c:10916`) | LIT-GUARD | Error popup, device not added | Byte patch (3 sites) | CONFIRMED |
| Slot assignment | `ClientIdentifier.Assign(networkID)` 0xB9DC20: lowest free playerIndex, no cap. `Assign(networkID, playerIndex)` 0xB9D8C0 (reconnect) throws only if the index is taken | none | works | none | CONFIRMED |
| `NetworkManagerEx.expectedPlayerCount` (+0x4C), `SetExpectedPlayerCount` 0xA33B50, `CheckForPlayerCountMismatch` 0xA326E0 | compares the live count with a stored count | none (dynamic) | works | none | CONFIRMED |

### 2.2 NetworkSession and NetworkSceneRoot

| What | Where | Kind | At player 5+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `readyForNextScene = new bool[4]` (+0x120), `restoreStates = new int[4]` (+0x108) | `NetworkSession..ctor` 0x759C60 (`NetworkSession.c:13352`), `mov edx,4` at 0x759DAB and 0x759E08 | LIT-ARR | `ServerClientConnected` 0x754680 (`:3522`) writes `readyForNextScene[playerIndex]` and throws. This is the first server-side exception for a 5th client | Byte patch both sizes | CONFIRMED |
| Loop that clears `restoreStates[0..3]` | `OnNetworkSpawn` 0x750BE0 (`:3054`), `cmp eax,4` at 0x750D33 | LIT-LOOP | entries 4+ not cleared | Byte patch | CONFIRMED |
| `Math.Min(Clients.Count, 4)` in the restore vote | `NotifyRestoreStateRpc` 0x74FC30 (`:12288`), `mov edx,4` at 0x74FEF9 | LIT-ARG | players 5+ are not waited for | Byte patch | CONFIRMED |
| `ClientList.slots = new ClientIdentifier[4]` (+0x18), `clientData = new ClientData[4]` (+0x20), fill loop | `ClientList..ctor` 0x79DD00 (`:1310`): `mov edx,4` at 0x79DDE5 and 0x79DE0F, `cmp ebx,4` at 0x79DEE5 | LIT-ARR | `SetData`/`GetData`/`Remove` index `clientData[playerIndex]` and throw | Byte patch (3 sites) | CONFIRMED |
| Copy of the client list into `slots[0..3]` | `ClientList.Write` 0x79DBE0 (`:2191`), `cmp ebx,4` at 0x79DCBE. `Add`, `Remove`, `Clear`, `FixPlayerIndices` jump into it, so this is the only site | LIT-LOOP | clients 5+ missing from the synced list | Byte patch | CONFIRMED |
| `ClientList.NetworkSerialize`: count, `slots[i]` for `i < count`, then `clientData[0..3]` with no length prefix | three native instances 0x1100510, 0x11006D0, 0x1100890 (`:1414`); `cmp edi,4; jl` at 0x11006A0, 0x1100860, 0x1100A21 | NET | writer throws when the count exceeds the array; data for 5+ never sent | Byte patch all three. Changes the wire format | CONFIRMED |
| `NetworkSceneRoot.clientStates = new int[4]` (+0xB0) and `Math.Min(count, 4)` | `NetworkSceneRoot..ctor` 0xA34DA0, `mov edx,4` at 0xA34E01; `NotifyStateRpc` 0xA34250 (`NetworkSceneRoot.c:432`), `mov edx,4` at 0xA34533. Base of `GameLevel`, `GameLobby`, `GameReconnectLobby`, `GameServerLobby` | LIT-ARR, LIT-ARG | `clientStates[playerIndex]` throws; scene state votes ignore 5+ | Byte patch both | CONFIRMED (ctor); `NotifyStateRpc` read only in part |
| `Clients`, `GetClientByPlayerIndex`, `AssignPlayerIndex`, `TransitionToSceneReadyRpc`, `RequestClientDataRpc`, `OnClientConnectedDataRpc`, `BroadcastClientListRpc`, `CreateCheckpoint`, `RestoreCheckpoint` | `NetworkSession.c` | none | no literal 4 in their machine code; they work once the arrays above are larger | none | CONFIRMED by immediate scan; bodies read only in part |

### 2.3 GameServerLobby and its UIState

`GameServerLobby.UIState` holds 27 per-player arrays (+0x10 .. +0xE8: connected, show, state, navColorIndex, colorIndex,
beastIndex, ..., slotAssigned +0xB0, slotFocused +0xB8, ...) and two tattoo arrays of 12 (= 4 players x 3 slots:
`restoreEquippedTattoos` +0xA8, `equippedTattoos` +0xF0).

| What | Where | Kind | At player 5+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| All UIState arrays allocated with size 4 (and 12) | `UIState..ctor` 0x740E40 (`GameServerLobby.c:10`): 54 x `mov edx,4` (first 0x740E95), 4 x `mov edx,0xC` (first 0x74117E), init loop `cmp eax,4` at 0x741B1B | LIT-ARR | `OnClientConnected` writes `connected[playerIndex]` and throws | Pattern patch inside the function: every `mov edx,4` / `mov edx,0xC` that feeds the array allocator, with a count check (54 and 4); 12 becomes `3*CAP`. Alternative: Harmony postfix on the ctor that swaps in larger arrays (ctor patching under Il2CppInterop is PLAUSIBLE, not verified) | CONFIRMED |
| `UIState.NetworkSerialize`: scalars, then a fixed loop `i < 4` over the 27 arrays with no length prefix, then the two tattoo arrays by their own length | three native instances 0x10F3290, 0x10F3E80, 0x10F4840 (`:433`); `cmp ebx,4; jl` at 0x10F392C, 0x10F451C, 0x10F4EDC | NET | players 5+ never reach clients | Byte patch all three. Changes the wire format. The tattoo arrays follow the array length, so they need no patch here | CONFIRMED |
| UIState accessors that ignore `playerIndex > 3` | `GetRestoreEquippedTattoo` 0x7404A0 (@0x7404A4), `SetRestoreEquippedTattoo` 0x740CB0 (@0x740CEB), `GetEquippedTattoo` 0x740040 (@0x740044), `SetEquippedTattoo` 0x740BD0 (@0x740C0B), `IsTattooEquipped` 0x740530 (@0x740545), `GetCursedTattooCount` 0x73FF50 (@0x73FF98), `ResetTattoos` 0x740A90 (@0x740A9D), `SetState` 0x740D90 (@0x740DC4), `GetState` 0x7404F0 (@0x7404F4), `ResetPlayer` 0x7405A0 (@0x7405C9) | LIT-GUARD | silently ignored: the 5th player's state never changes, so they can never ready up | Byte patch each `cmp x,3` to `CAP-1` (10 sites). The `cmp x,3; jl` hits in the same functions are the three tattoo slots; leave them | CONFIRMED |
| UIState loops over 4 players | `GetFewestConnectedCursedTattoos` 0x740090 (@0x7400DE), `AllConnectedPlayersHaveCursedTattoo` 0x73FE50 (@0x73FE9E), `GetMostConnectedCursedTattoos` 0x740430 (@0x740474), `AnyConnectedPlayerHasCursedTattoo` 0x73FEE0 (@0x73FF1B) | LIT-LOOP | players 5+ not counted for cursed difficulty | Byte patch | CONFIRMED |
| `GetMaximumDifficultyIndex` (`:907`), `GetLowestCommonDifficultyIndex` (`:1076`) | UIState | unknown | not checked | check before patching | not examined |
| Game start blocked: `if (NetworkSession.Clients.Count > 4) return;` at the end of the ready countdown | `GameServerLobby.Update` 0x6F4A40 (`:5492`), `cmp eax,4; jg` at 0x6F4CAA | LIT-GUARD | the run never starts with 5+ clients | Byte patch | CONFIRMED |
| `playerSlots`, `navInviteReturnState`, `difficultyIndexBeforeSwap` allocated with size 4 | `GameServerLobby..ctor` 0x6FB110 (`:17613`), `mov edx,4` at 0x6FB234, 0x6FB287, 0x6FB4EE | LIT-ARR | index 4 throws | Byte patch | CONFIRMED (sites); which site is which array is PLAUSIBLE |
| `PlayerSlot(this, i)` created for `i < 4`; each takes `characterSpawnPoints[i]`, `characterLights[i]`, `characterReadyLights[i]`, `cellDoors[i]`, `cursedFireNPFX[i]` | `OnNetworkSpawn` 0x6F2D00 (`:4635`), `cmp ebx,4` at 0x6F3168. Arrays at +0xC0, +0xC8, +0xD0, +0xD8, +0x148/150/158 | LIT-LOOP + PREFAB | no slot object, so no model, door or lights for player 5+; with the loop patched alone, `characterSpawnPoints[4]` throws | Prefix on `OnNetworkSpawn`: clone the scene objects and grow the five arrays to `CAP` (new cell positions have to be designed), then the patched loop builds the slots | CONFIRMED (loop); array sizes of 4 are PLAUSIBLE |
| Restore names: four separate `NetworkVariable<FixedString64Bytes>` `restorePlayer0Name..3Name` (+0x1C8..+0x1E0) | written in `OnNetworkSpawn` (`:5147`-`:5213`); read by `GetRestorePlayerName` 0x6E3B80 (`:14441`) | FIELDS | read: slot 4+ returns the default "Player N" text. Write: for index 4+ no case matches and the code writes into `restorePlayer0Name`, so slot 0 shows the last extra player's name | Do not add NetworkVariables. Prefix `GetRestorePlayerName` for `slotIndex >= 4` to return `activeCheckpoint.runData.playerDatas[slot].playerName` (the checkpoint is already sent to clients by `BroadcastCheckpointRpc`); postfix `OnNetworkSpawn` to rewrite `restorePlayer0Name` | CONFIRMED (code); that `playerName` travels in the checkpoint RPC is PLAUSIBLE |
| Restore loop bounded by the checkpoint's `playerCount`, writing the `restore*` UIState arrays | `OnNetworkSpawn` (`:5074`-`:5150`) | dynamic bound into size-4 arrays | throws at index 4 when a checkpoint has more than 4 players. This is what breaks the unmodded game, see 2.6 | fixed by the larger UIState arrays | CONFIRMED |
| Loops over 4 players in lobby logic | `get_IsOpenToJoin` 0x6FB6C0 (@0x6FB732); `OnClientConnected` 0x6F19E0 (@0x6F205F); `OnClientDisconnected` 0x6F2180 (@0x6F239D); `GetInviteSlotIndex` 0x6E38F0 (@0x6E3954); `CommitClientPreferences` 0x6E2E90 (@0x6E332C); `BroadcastStateUpdateRpc` 0x6E29C0 (@0x6E2DE0); `SendStateRpc` 0x6F4240 (@0x6F458F); `HandleNavigationRpc` 0x6EBEC0 (@0x6EC69B, 0x6EC81B, 0x6ECA37); `HandleSubmitRpc` 0x6EE200 (@0x6EE9F7, 0x6EEC37, 0x6EED4C, 0x6EED82, 0x6EED8E, 0x6EF2E5); `HandleGameStart` 0x6E5D80 (@0x6E6F50); `HandleRestoreCheckpointActivated` 0x6EDD50 (@0x6EDFEF); `HandleRestoreCheckpointCancelled` 0x6EE020 (@0x6EE1D9); `HandleColorSelected` 0x6E55B0 (@0x6E55F7); `AssignPlayerColor` 0x6E2290 (@0x6E237B) | LIT-LOOP | players 5+ skipped: lobby stays "open" wrongly, ready counting ignores them, colour swaps miss them, no invite slot, `AssignPlayerIndex` not called for them at game start | Byte patch each. Each site must be classified against the decompile first; three sites in `HandleSubmitRpc` were not individually classified | CONFIRMED for the listed functions; per-site meaning in `HandleSubmitRpc`/`HandleNavigationRpc` PLAUSIBLE |
| Guards `index > 3` | `GetDisplayNameClientIndex` 0x6E3780 (@0x6E37AA); `EnsureDisplayNameClientIndex` 0x6E3360 (@0x6E3390); `NavigateDisplayNameClient` 0x6F1670 (@0x6F16EF, and `cmp ebx,4; jae` @0x6F1734); `HandleNavigationDisplayNameHoverRpc` 0x6E9110 (@0x6E93DB); `StoreLocalPlayerPreferences` 0x6F4610 (`cmp r14d,3; ja` @0x6F47EE); `PlayerSlot.FlashNewlyEquippedTattoos` 0x735CB0 (@0x735D4D, 0x735DDC); `PlayerSlot.Refresh` 0x736A40 (`:3315`, `:3549`, `:3562`) | LIT-GUARD | ignored: no name navigation, preferences of local players 5+ not stored, slot visuals not refreshed | Byte patch to `CAP-1` | CONFIRMED |
| Not player limits (leave alone) | `HandleNavigationColourSelectedRpc` 0x6E81C0 @0x6E8452 and the clamp in `HandleNavigationRpc` `:8462` (colour index, MoreColors owns them); `HandleRestoreCheckpointActivated` @0x6EDDF4 (cursed tier clamp 0..3); `HandleGameStart` @0x6E6768 (tattoo slot loop, PLAUSIBLE) | OTHER | none | none | CONFIRMED |

The full machine-code list for this type (44 functions, 127 immediates) was produced with a capstone scan; it has to be
regenerated and classified again after any game update.

### 2.4 Lobby UI

| What | Where | Kind | At player 5+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `UIGameServerLobby.pages` (+0x30), four `UIGameServerLobbyPage` | `Initialise` 0x965450 (`cmp ebx,4` @0x96560C); `Refresh` 0x967340 (@0x967792, 0x967977); `RefreshCursors` 0x966B30 (`cmp ecx,3; ja` @0x966D82, loop @0x96716F) | PREFAB + LIT-LOOP | no page for player 5+; with loops patched alone `pages[4]` throws | Clone a page per extra player before `Initialise`, grow the array, re-lay out the row; then byte patch the loops | CONFIRMED (loops); four pages in the prefab is PLAUSIBLE |
| `UIGameServerLobbyPage` per-player loops and a `new bool[4]` | `Initialise` 0x95F2F0 (@0x95F3E9); `Refresh` 0x962590 (@0x96285E, 0x9629C5); `IsInviteFocusedLocally` 0x95FBC0 (@0x95FC72); `RefreshRestoreState` 0x960060 (@0x9604E8); `.ctor` 0x964830 (`mov edx,4` @0x9648AB) | LIT-LOOP, LIT-ARR | players 5+ ignored in "who holds this colour / slot" checks | Byte patch. `Refresh` @0x963ACE and @0x963C04 are state-enum compares, not players | CONFIRMED |
| `UIGameServerLobbyColour.Refresh` loop over players | 0x95B820, `cmp` @0x95B912 | LIT-LOOP | a colour held by player 5+ is not shown as taken | Byte patch | CONFIRMED |
| `UIGameReconnectLobby.playerStatuses` (+0x48) | `Refresh` 0x94DE90 (`UIGameReconnectLobby.c:425`) loops over the array length | PREFAB | no status row for players beyond the array; no exception seen | Clone rows and grow the array | loop CONFIRMED; array size PLAUSIBLE |
| `GameReconnectLobby.UIState` | sized by `clientCount`; serialiser allocates by count | none | works | none | CONFIRMED |

### 2.5 Local co-op and input

| What | Where | Kind | At player 5+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Device to client mapping | `GameInput.assignedDevices`, `clientInputs`: dictionaries keyed by `ClientIdentifier` | none | works | none | CONFIRMED |
| Glyph outline per player slot | `GameInput.ToPlatformGlyph` 0x9E5BE0 (`cmp ebp,3; ja` @0x9E5CCD: falls back); `OnSpriteAssetRequest` 0x9E4880 (loop `< 4` @0x9E495E, one sprite asset per player) | LIT-GUARD, LIT-LOOP | button glyphs for players 5+ lose the per-player outline. Cosmetic | Leave for a first version | CONFIRMED |
| `PersistentData.SessionData`: `SeatSelected`, `BeastsSelected`, `BeastVariantsSelected`, `GendersSelected`, `CosmeticsSelected`, `ColourSelected`, all `new T[4]` | `.ctor` 0x8B1EA0 (`PersistentData.c:8836`), `mov edx,4` at 0x8B1EFC, 0x8B1F1C, 0x8B1F3C, 0x8B1F5C, 0x8B1F7C, 0x8B1F9C. Read through `HasSelection` 0x8B1E60 (checks the array length) by `NetworkSession.GetClient{Beast,Color,Cosmetic,Gender}Preference` | LIT-ARR | no throw: `HasSelection(4)` is false, so local players 5+ start from defaults every time. Not saved to disk | Byte patch the six sizes (with the `StoreLocalPlayerPreferences` guard in 2.3) | CONFIRMED |
| Online lobbies have one player per machine | `AddLocalClient` requires connection type LOCAL | OTHER | no mixed local+online lobby | none | CONFIRMED |

### 2.6 Save

Save layout: `PersistentData.Data` (Newtonsoft JSON) holds `CheckpointSolo` (+0xD0), `CheckpointLocal` (+0xD8),
`CheckpointOnline` (+0xE0) of type `NetworkSession.Checkpoint` -> `RunDataManager.Checkpoint` (`playerCount` +0x38,
`PlayerData.Checkpoint[] playerDatas` +0x40), and `HistoryCodexEntries` (+0xC8) of `CodexHistory`
(`CodexHistoryBeast[] beastHistoryData` +0x10).

| What | Where | Kind | With more than 4 players | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Checkpoint types | `RunDataManager.Checkpoint.NetworkSerialize` 0x10FDC10 (`RunDataManager.c:194`) allocates and loops by `playerCount`; `NetworkSession.Checkpoint.Validate` 0x79BA70 (`NetworkSession.c:1045`) loops `i < playerCount` and fills null entries; `RunDataManager.RestoreCheckpoint` 0x804250 (`RunDataManager.c:15019`) loops by `playerCount` and client count; `PersistentData.MoveCheckpointsToCurrentLayout` 0x887A70 (`PersistentData.c:9600`) loops by array length | none (dynamic) | works, in the modded and the unmodded game | none | CONFIRMED |
| `Validate` when `playerDatas.Length < playerCount` | same `Validate`, called from `PersistentData.Data.OnDataChanged` 0x8823D0 for all three checkpoints | OTHER | throws during load. A save guard that shortens `playerDatas` must also lower `playerCount` | keep both consistent | CONFIRMED |
| Unmodded game enters the lobby with a checkpoint of more than 4 players | `GameServerLobby.OnNetworkSpawn` restore loop (2.3) | dynamic bound into size-4 arrays | `IndexOutOfRangeException` at index 4 inside `OnNetworkSpawn`; the state and checkpoint broadcasts after the loop are skipped. The lobby of that game mode is broken until the checkpoint is cleared | The mod must never leave such a checkpoint in the stock field (see 3.4) | CONFIRMED (throw); how the game behaves after it is PLAUSIBLE |
| History entry with more than 4 beasts | written by `NetworkSession.SaveHistoryCodexRpc` 0x753780 (`NetworkSession.c:11419`): array sized by the number of player datas. Shown by `UICodexHistoryPage.Initialise` 0x900180 (`UICodexHistoryPage.c:438`): loops over the array length and indexes `listBeastIcons[i]` (+0x70) | PREFAB list | unmodded: `ArgumentOutOfRangeException` at the 5th beast if the prefab list has four icons; the page coroutine stops there. Modded: same until the lists are grown | Save guard truncates `beastHistoryData` to 4 in the stock field; UI patch clones icons and name labels (`playerNames` +0xB0) | loop CONFIRMED; four icons PLAUSIBLE |
| `PersistentData.Data.OnDataChanged` `mov edx,4` at 0x88264C | adds the value 4 to a list | OTHER | not a player limit | none | CONFIRMED |
| `Data.TattooPreferences` (list of arrays), `CosmeticPreferences` (list) | written by `StoreLocalPlayerPreferences` | unknown | may be indexed per local player | check when implementing local co-op | not examined |

### 2.7 Colours beyond what MoreColors handles

| What | Where | Kind | At player 5+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `AssignPlayerColor`: collects the colours of the other players for `i < 4`; if the preference is taken, picks the first free colour among 0..3; throws `System.Exception` when none is free | 0x6E2290 (`GameServerLobby.c:11015`), `cmp ebx,4; jl` @0x6E237B, `cmp edi,4; jge` @0x6E23BA. MoreColors only clamps the preference in a prefix; the body is stock | LIT-LOOP | with four stock colours the 5th player always hits the exception, inside `OnClientConnected` | Replace the body with a prefix: scan all `CAP` players, choose from every colour the colour mod provides. More colours than players is a hard requirement, so the colour mod (or a built-in equivalent) is a prerequisite | CONFIRMED |
| Colour swap and "taken" display | `HandleColorSelected` @0x6E55F7, `HandleSubmitRpc` swap loops, `UIGameServerLobbyColour.Refresh` @0x95B912 | LIT-LOOP | two players can end up with the same colour; taken colours shown as free | Byte patch (listed in 2.3 and 2.4) | CONFIRMED |
| MoreColors' stock fallback `index % 4` for saved and sent colour preferences | `src/MoreColors` (`SaveGuard`, client clamp) | OTHER | harmless, but gives duplicates as a preference; `AssignPlayerColor` then resolves it | none | CONFIRMED |

### 2.8 Other

| What | Where | Kind | At player 5+ | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Analytics per-player loadout | `Analytics.SubmitDayComplete` 0x668850 (`Analytics.c:1978`), `cmp eax,4; jge` @0x669CAB: only players with index 0..3 | LIT-GUARD | players 5+ left out of the event | Leave. Consider not sending analytics from modded sessions at all | CONFIRMED |
| `Analytics.DetectMods` 0x667CC0 and `ClientData.Modded` (+0xA4) | the game already flags modded clients | OTHER | n/a | be aware; not a blocker | CONFIRMED (exists), behaviour not read |
| `DebugDaySnapshots.Pick(day, playerCount, ...)` | 0x7CE8E0 | debug only | n/a | none | CONFIRMED |
| `DifficultyConfig.playerCount1P..4P` and `GetPlayerCountMultiplier` 0x8E5360 | other area (difficulty scaling) | FIELDS | needs a rule for 5+ | covered elsewhere | PLAUSIBLE |
| `SteamTransportController.<OnLobbyInvite>d__67` loop `< 4` @0xA4C5B8 | RGBA bytes of an avatar pixel | OTHER | not a player limit | none | CONFIRMED |
| Reconnect | `CloseLobby` 0xA35C00 fills `sessionPlayers` with the PlayerIDs of connected clients; on reconnect `ClientIdentifier.Assign(clientId, indexInWhitelist)` | none (dynamic) | should work | none | CONFIRMED (code) |
| Kick (`OnLobbyKicked`), Twitch polls, host migration | | | not examined | | not examined |

## 3. Questions

### 3.1 Where the connection limit is enforced, in order

1. Steam lobby member limit, set to 4 in `CreateLobby` (both Steam transports).
2. Unity Relay allocation of 4 connections (relay transport only).
3. `ConnectionApproval`: lobby must be open, client must be ONLINE type, payload size, game version and build flavour must
   match, **connected count must be below 4**, and after `CloseLobby` the PlayerID must be in the whitelist.
4. Transport `ClientConnected` (Steam 0xA35560): `ClientIdentifier.Assign` gives the lowest free player index. No limit.
5. `NetworkSession.ServerClientConnected`: adds to the client list, then `readyForNextScene[playerIndex]` (size 4).
6. `GameServerLobby.OnClientConnected`: UIState arrays (size 4), `SetState` guard, `AssignPlayerColor` (4 colours).
7. `GameServerLobby.Update`: start refused while more than 4 clients are present.

Local co-op skips 1 to 3 and is gated by `AddLocalClient` (count below 4), then follows 4 to 7.
Nothing in Netcode for GameObjects itself limits the count.

### 3.2 Minimum set of changes for a 5th client to connect and get a slot

Host and every client need the same patch set (the serialisers are shared).

1. `CreateLobby` max members (and the Relay allocation if that transport is live).
2. `ConnectionApproval` count check (3 sites); for local play the `AddLocalClient` check (3 sites).
3. `NetworkSession`: two array sizes in the ctor, the `OnNetworkSpawn` clear loop, the `Math.Min` in `NotifyRestoreStateRpc`.
4. `ClientList`: ctor (3 sites), `Write` (1), `NetworkSerialize` (3 instances).
5. `NetworkSceneRoot`: ctor array and `NotifyStateRpc` minimum.
6. `GameServerLobby.UIState`: ctor (58 sites by pattern), `NetworkSerialize` (3 instances), the 10 accessor guards.
7. `AssignPlayerColor` replaced, with at least as many colours as players.

At that point a 5th client is accepted, has player index 4, appears in the client list on every machine and has lobby state.
It is still invisible and cannot start a run. For that: `GameServerLobby` ctor arrays, the `PlayerSlot` loop with cloned
scene objects, the UI pages, the lobby loops in 2.3, and the `Clients.Count > 4` check in `Update`.

### 3.3 Mod handshake

The patched `ClientList` and `UIState` serialisers read and write `CAP` entries. A stock peer reads 4. Mixed lobbies would
desynchronise on the first state RPC, so they must be impossible, in both directions.

- Hook point: `GladiatorConsts.get_BuildFlavour` (0x9F1DD0). It is called in `<OnApplicationStartup>` of each transport
  (0xA49420, 0xA48AE0, 0xA48450; PLAUSIBLE: that is where the client's connection payload is built), by the host in `ConnectionApproval`,
  and by `SteamTransportController.GetBuildSignature` (0xA368B0), which the host writes into the Steam lobby data and the
  client compares on entry (`<OnLobbyEntered>d__55` 0xA4BC40).
- A postfix that appends a short tag carrying the mod protocol version and `CAP` (for example `+mp1.8`) makes all four
  cases work with stock code: modded host refuses stock client, stock host refuses modded client, and two mods with
  different `CAP` or protocol refuse each other, each with the game's own mismatch message.
- The getter is also used by `Analytics.SubmitDayComplete` and `SubmitFunnelStep`. To keep analytics unchanged, apply the
  tag only while one of the network callers is on the stack (flag set in a prefix, cleared in a postfix).
- The tag must fit the payload field (`UGSConnectionPayload.BUILD_FLAVOUR_SIZE`; the whole payload is 0x90 bytes and
  `GetUtf8Bytes` 0xA50230 truncates). Read the size at runtime and fail closed if the tagged string does not fit.
- The lobby-data check on the client only logs and sets a message before it still calls `StartClient`; the hard stop is
  `ConnectionApproval`. PLAUSIBLE: the message is what the player sees.
- If playing with unmodded friends without removing the mod is wanted, the alternative is to apply the whole patch table
  only while a modded session is being hosted or joined and revert it afterwards. It needs the arrays created before the
  switch to be regrown and is more fragile; not recommended for a first version.

### 3.4 Save compatibility

What the unmodded game does with a save written by a session of more than 4 players:

- Loading succeeds: JSON arrays have no fixed size, `Validate` and `MoveCheckpointsToCurrentLayout` follow the data.
- Entering the lobby of the mode whose checkpoint has `playerCount > 4` throws in `GameServerLobby.OnNetworkSpawn`.
- Opening the run history throws at the first entry with more than 4 beasts (if the prefab has four icons).

What the mod has to do (same place MoreColors uses: the `PlatformFileUtility.WriteFileSafely` prefix for writing and the
`MoveCheckpointsToCurrentLayout` postfix for loading):

- On write, for each checkpoint with `playerCount > 4`: write the stock field as empty and keep the full checkpoint in a
  side store. Do not write a shortened checkpoint; resuming a 6-player run with 4 players is not a state the game made.
- On write, for each history entry with more than 4 beasts: keep the first 4 in the stock field and the rest in the side
  store, keyed by `runStartTime` and `runEndTime`.
- On load, put side-store data back only when the stock field is still empty (checkpoint) or the entry still exists
  (history). If the unmodded game has since written its own checkpoint, that one wins.
- A side file next to the save survives unmodded sessions; an extra JSON key inside `SaveData` is dropped the first time
  the unmodded game saves. Whether Steam auto-cloud syncs a side file is an open question.
- Colour indices above 3 inside checkpoints and history are already handled by MoreColors.
- Built as `src/MorePlayers/SaveGuard.cs` (side file `SaveData.moreplayers`; the load side is a prefix, so the data
  is back before the game walks the checkpoints).

## 4. Open questions (need the live game or a second Steam account)

Questions 1, 5, 6 and 8 are answered in `06-online.md`, which also replaces section 3.3.

1. Which transport is live: `NetworkManagerEx.transportType` (Steam sockets or Steam lobby plus Unity Relay)?
2. Does Relay's `maxConnections` include the host, and does the project's Relay plan allow more than 4?
3. Does Il2CppInterop Harmony patch the `UIState` constructor, and can the three native instances of a generic
   `NetworkSerialize` be reached from Harmony at all? (The byte-patch route does not depend on either.)
4. Sizes of the serialized arrays: `characterSpawnPoints`, `characterLights`, `characterReadyLights`, `cellDoors`,
   `cursedFireNPFX`, `UIGameServerLobby.pages`, `UIGameReconnectLobby.playerStatuses`, `UICodexHistoryPage.listBeastIcons`
   and `playerNames`. Is there room in the lobby scene and on screen for 6 or 8?
5. Value of `UGSConnectionPayload.BUILD_FLAVOUR_SIZE` and the exact stock build flavour string.
6. What the player sees when approval is denied for a flavour mismatch, and when the lobby-data signature differs.
7. What the unmodded game does after the exception in `OnNetworkSpawn` (is the lobby usable, can the checkpoint be discarded?).
8. Does the larger `UIState` (27 arrays of 8) and a 6 to 8 player checkpoint RPC stay inside the transport's message limits?
9. Second account: a real 5th join over Steam, a reconnect of a player with index 4+, the restore-checkpoint slot picker
   with more than 4 saved players, invite slots, kick.
10. Does Steam auto-cloud pick up a side file in the save folder?
11. Local co-op with 5+ controllers: does Unity input report them all, and does anything outside this area cap devices?

## 5. Risk ranking

Most likely to go wrong, highest first:

1. Lobby scene and UI growth (cloning cells, doors, lights, pages; layout for 6 to 8). Most work, least mechanical, and
   every number about the prefabs is still unverified.
2. Completeness of the byte-patch table. One missed loop or guard gives a silent partial failure (a player who cannot ready,
   a colour shown as free) instead of an exception. `HandleSubmitRpc` and `HandleNavigationRpc` have the most unclassified sites.
3. Wire format and the handshake. If the tag fails to apply on one side, a mixed lobby desynchronises. It must fail closed.
4. Save guard. A missed path writes a checkpoint the unmodded game cannot open. Test with the sandbox save only.
5. Restore-checkpoint flow with more than 4 saved players (four hard-coded name variables, slot picker loops).
6. Game updates: every RVA moves. The table needs a regeneration script, not hand editing.
7. Colour dependency: fewer colours than players means an exception on join.

Cheapest to try first:

1. Local co-op, host only, no second account: patch `AddLocalClient`, `NetworkSession`, `ClientList`, `NetworkSceneRoot`,
   the `UIState` ctor and guards, replace `AssignPlayerColor`, and watch `Player.log` for the next exception with a 5th pad.
   It exercises gates 4 to 7 without Steam.
2. `CreateLobby` prefix alone, then read the lobby member limit back through Steamworks: confirms gate 1 in minutes.
3. The `BuildFlavour` tag: one postfix, verified by joining a stock lobby and being refused.
4. The save guard in the sandbox: hand-edit a sandbox checkpoint to 6 players and confirm the guard strips and restores it.
