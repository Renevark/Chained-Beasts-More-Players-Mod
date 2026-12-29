# More players: online groundwork

Static analysis, apart from the loopback pair in section 5.3. Nothing was run over Steam. It closes open questions 1, 5, 6 and 8 of
`01-session-lobby-save.md` section 4 and replaces its section 3.3. C = read in the decompile, P = inferred.
STC = `SteamTransportController`, USTC = `UnitySteamTransportController`, UTC = `UnityTransportController`.

## 1. Summary

- The game's own version check is a ready-made handshake. The client sends a 16-byte build flavour in its connection
  payload; the host refuses any payload whose flavour differs from its own with the stock "version mismatch" message.
  The stock flavour is the constant `Full`, so 12 bytes are free for a mod tag.
- Three gates stop a fifth online client: the Steam lobby size, the approval count check, and (cross-play only) the
  Relay allocation. The approval and Relay literals are in the patch table; the Steam lobby size is a hook (5.2).
- Nothing else on the wire is fixed at four. The largest six-player message is about 18 KB against a 64 KiB limit.
- Each machine generates the day's level for itself from the shared seed. Every mod value that enters generation must
  be identical on all machines, so the mod version and the four `[Balance]` values belong in the handshake.
- The mod has no save guard. A six-player checkpoint or history entry in the real save breaks the unmodded game. This
  must exist before any session outside the dev instance, online or local.
- A plain direct-IP transport exists in the binary (UTC, port 7777). The dev rig uses it for a real host and client
  pair on this machine without a second Steam account (section 5.3). The tag and the limits are built and were run
  there with up to six instances, as far as the first room of a run.

## 2. Join path

### 2.1 Which transport is live

- `NetworkManagerEx.transportType` (+0x28) is a serialized field. Writers: `GameManager.<JoinRemoteServer>d__30` 0x9F57A0
  (from the join code prefix), `<RestartOnlineHostAsync>d__33` 0x9F6E90 (from `UIGameServerLobby.ToggleCrossPlay`
  0x968D80), `RetryJoinWithTransport` (from the host's lobby data). No command line or remote config writer. C
- `Player.log` on this install: "Active transport: SteamTransportController (transportType=Steam)".
- A normal player is on Steam sockets. Relay (USTC) is used when the host turns Cross-Play on, or a client joins such a
  lobby. Both controllers have to be covered.

### 2.2 Client payload

Built in `<OnApplicationStartup>d__41.MoveNext` 0xA49420 (STC) into `localPayload` (+0xD0), stored with `ToBytes()` as
`NetworkConfig.ConnectionData`. Built once at startup and again on every `RebuildTransportAsync` 0xA339F0, not per
join. C

`UGSConnectionPayload.ToBytes` 0xA50380, size 0x90:

| Offset | Size | Field | Source |
| --- | --- | --- | --- |
| 0x00 | 16 | version | `Application.version` |
| 0x10 | 16 | buildFlavour | `GladiatorConsts.get_BuildFlavour` 0x9F1DD0, returns the constant `Full` |
| 0x20 | 64 | displayName | platform call |
| 0x60 | 32 | playerID | SteamID as decimal |
| 0x80 | 4 | platform | `Application.platform` |
| 0x84 | 4 | networkPlatform | 2 (Steam) |
| 0x88 | 8 | xuid | 0 |

`GetUtf8Bytes` 0xA50230 writes UTF-8, zero padded, and silently drops trailing characters until the string fits.
`FromBytes` 0xA4FFB0 trims trailing zero bytes. The host compares the truncated string with its own full one, so a
flavour over 16 bytes fails even between two identical mods. C

### 2.3 Host approval

`STC.ConnectionApproval` 0xA36050, in order (USTC 0xA511D0 and UTC 0xA54280 have the same sequence): C

1. Lobby not open: `UI/ErrorLobbyClosed`.
2. Client id is the local client: approved.
3. Connection type is not ONLINE: denied, no reason.
4. Payload missing or not 0x90 bytes: `UI/ErrorVersionMismatch`.
5. Version differs: `UI/ErrorVersionMismatch`.
6. Flavour differs: `UI/ErrorVersionMismatch`; logs "Connection payload build flavour mismatch: expected X, got Y".
7. `ConnectedClientsIds.Count >= 4`: `UI/ErrorLobbyFull`.
8. Whitelist (`sessionPlayers`) set and the player is not in it: `UI/ErrorLobbyClosed`.
9. Payload stored; approved.

A denial only sets `Approved = false` and the reason. `get_BuildFlavour` is called by the host in step 6, by the client
when it builds the payload, by `GetBuildSignature`, and by two analytics calls (12 sites in all). C

### 2.4 What the refused client sees

- `STC.ClientStopped` 0xA359F0 shows `lobbyCompatibilityError` (+0xC8) if set, else `NetworkManager.DisconnectReason`,
  through `UIErrorMessage.LostConnection` 0x9378B0, then leaves the lobby. A reason starting with `UI/` is used as the
  localisation term; anything else shows `UI/ErrorConnectionLost`. C
- Steam path, second line of defence: the host writes `build` = version + `|` + flavour into the Steam lobby data
  (`GetBuildSignature` 0xA368B0, `<OnLobbyCreated>d__54` 0xA4ABD0). The client compares it on entry
  (`<OnLobbyEntered>d__55` 0xA4BC40); on a difference it sets `lobbyCompatibilityError = UI/ErrorVersionMismatch`, still
  calls `StartClient`, and the popup appears when the host's denial stops it. C
- Relay path: no lobby data check. The message depends on the denial reason reaching the client before the disconnect. P
- There is no lobby browser. Entry is by Steam invite or Join Game, a lobby id on the command line, or a 6-character
  code (`JoinLobbyByCode` 0xA37290 searches worldwide for `joincode`, no build filter). So a stock player can reach a
  modded lobby only by invite or code, and is then refused by step 6. C

### 2.5 Lobby size

- `SteamMatchmaking.CreateLobby(type, 4)`: STC at 0xA39D7E (Public), USTC at 0xA4536B (FriendsOnly). Both are
  `lea edx,[r8+4]` (`41 8D 50 04`). C
- No game code calls `SetLobbyMemberLimit`, `GetLobbyMemberLimit` or `GetNumLobbyMembers`. Nothing reads Steam's limit
  back. The rich presence group size is the player count loop already in the patch table (0x967977). C
- `get_IsOpenToJoin` checks states, not counts. C
- Relay: `CreateAllocationAsync(4, null)` at 0xA4E31D (USTC) and 0xA4DD2C (UTC), both `lea r9d,[rcx+4]`. Whether the
  count includes the host, and whether the game's Relay plan allows more, is not settled. P

### 2.6 Mod detection in the stock game

- `Analytics.DetectMods` 0x667CC0 looks for `BepInEx`, `MelonLoader`, `winhttp.dll`, `version.dll`,
  `doorstop_config.ini` and similar in the game folder. It fires on this install (`Player.log`). C
- The flag travels in `ClientData.Modded`. `BroadcastClientListRpc` 0x74A630 sets `groupModded` on every peer. Effects:
  analytics off (`get_AnalyticsAllowed` 0x66AA80), crash report metadata `modded`. Nothing in matchmaking, joining, UI or
  achievements reads it. C
- So a modded session already sends no analytics, and the flavour tag does not need to be hidden from the analytics
  callers.

### 2.7 Kick, host loss, reconnect

No host kick and no host migration exist. `OnLobbyKicked` handles Steam's callback only. `CloseLobby` refills the
reconnect whitelist from the connected clients with no literal 4. A literal scan of STC, USTC, `NetworkManagerEx`,
`GameReconnectLobby` and `ClientIdentifier` found no player limit beyond those already listed. C

## 3. What crosses the network with six players

- 26 game types have `NetworkSerialize`. A literal scan finds a player-count 4 only in `ClientList` and
  `GameServerLobby.UIState`; all six native instances are in `sites.txt`. C
- The night screens (doctor, shop, surgeon, trainer, missions, evil owner, group dialogue), the tutorial state and the
  reconnect lobby write `clientCount` and size their arrays from it. `RunDataManager.Checkpoint` loops by
  `playerCount`. C
- About 460 RPC signatures were checked. Array parameters are length-prefixed and none is per player. Results and
  awards travel as single-player RPCs. C
- Per-player NetworkVariables: only `GameServerLobby.restorePlayer0Name..3Name`. Slots 5 and 6 fall back to
  "Player N" on read; the write for slot 4+ lands in `restorePlayer0Name` (01, section 2.3). The mod has no hook for
  either side yet. C
- No four-entry table keyed by client or Steam id (no voice, emotes, pings; avatars are a single invite texture). C

Limits: every RPC writer is `FastBufferWriter(0x400, Temp, 0x10000)` (`__beginSendRpc` 0x3039400), so 64 KiB per RPC.
The Steam transport sends one Steam message per batch and allocates the receive buffer per message. C

| Message | 4 players | 6 players |
| --- | --- | --- |
| Lobby `UIState` (32 B + 114 B per player) | 488 B | 716 B |
| `ClientList` | 2.5–4.5 KB | 4–7 KB (worst case about 19 KB) |
| `NetworkSession.Checkpoint` | about 12 KB | about 18 KB |

## 4. The mod's own code online

Level generation runs on every machine: `GameLevel.OnNetworkSpawn` 0x6BEC50 calls
`RunDataManager.GenerateOptionsForTrainingRoom` 0x7F5AA0 when it has no makeup yet, and `EnemyLevelMakeup` has no
serialiser. Chain layout, waves and the difficulty multiplier come from that local result. C

Safe as they are:
- Host only: `AssignColourPre` (caller is behind an `IsServer` return), `ArenaSpawnsPost` (positions go out by RPC).
- Every machine, deterministic from synced run data: the potion, surgery, day option, chain choice, boss level and wave
  hooks; the scaling hooks apart from the config values below. `Balance.Players` counts `runDataManager.playerDatas`.
- Chains are built per machine from constants, prefab data and the synced spawn order.
- `SurgeryPre` checks the Execute stage and does not replace the body.
- Scene and UI growth (lobby, hub, bars, night screens, podium) is local to each machine.
- No mod code indexes by local player.

Needs a change:

| What | Why | Change |
| --- | --- | --- |
| `[Balance]` `EnemyBudgetFive/Six`, `DifficultyFactorFive/Six` | Enter per-machine generation, enemy max health and crowd support; different values give different fights per machine | Part of the handshake hash |
| `Chains._force` (test aid) | Changes only the pick of the machine it is set on | Ignore unless the session is local |
| Restore names for slots 5 and 6 | Four hard-coded NetworkVariables | Hooks from 01, section 2.3 |
| Online gates | Only `AddLocalClient` is patched | Section 5.2 |
| Save | No guard exists | Section 6 |

Never exercised, because every player so far was local: health bar prefabs for remote slots 5 and 6, off-screen markers,
the camera injury that follows another player, invite and name slots on the cloned lobby pages, disconnect and
reconnect with index 4 or 5, `SyncCheckpointRpc` with six players.

## 5. Design

### 5.1 Handshake tag

Built: `src/MorePlayers/Handshake.cs`.

- Postfix on `GladiatorConsts.get_BuildFlavour` (0x9F1DD0) returns the stock flavour plus a tag, 15 bytes of the
  16-byte payload field: `Full` `+` capacity digit, one protocol character, `-`, 7 hex digits of a hash, e.g.
  `Full+6a-ff647fa`.
- Hash inputs: mod version, protocol character (raised on any change to the wire format or to anything in the
  generation path), `Capacity`, a digest of the patch table (`Patcher.Digest`), the four `[Balance]` values after
  clamping, the length of the colour table (4, or More Colors' count: the host hands players five and six an index
  of 4 or more, and a client with a shorter table reads past its end), and the module version id of the DLL, so two
  builds with different code never share a tag.
- The getter feeds all three controllers' `ConnectionApproval`, the payload built at start-up and on every transport
  rebuild, and the Steam lobby `build` value, so one postfix covers host and client.
- A prefix on `NetworkManager.StartClient` compares the flavour bytes of `NetworkConfig.ConnectionData` with the tag and
  rewrites them (with a warning) if a payload built before the hook is still there.

| Host | Client | Outcome |
| --- | --- | --- |
| modded | stock, or mod turned off | refused at approval step 6, "version mismatch" |
| stock | modded | refused by the stock host at step 6 |
| modded | modded, other version or balance values | refused at step 6 |
| modded | modded, same | accepted |

- The mod logs its tag and the hash inputs at start (`Online build flavour ... (from ...)`).
- Fail closed. Order at plugin load: the hooks, then `Handshake.Install` (patches, reads the getter back and checks
  it returns the tag), only then the patch table. If any of the three fails the mod unpatches itself and the machine
  stays stock and looks stock.
- With the mod installed but `Enabled = false`, no tag and no patches: the player can join stock lobbies normally.

### 5.2 Gates

| Site | Instruction | How |
| --- | --- | --- |
| A362D5, A5144F, A54562 | `cmp eax,4` (`83 F8 04`), approval count of the three controllers | `sites.txt`, kind `N` |
| A4E31D, A4DD2C | `lea r9d,[rcx+4]`, Relay allocation, `rcx` zeroed two instructions before | `sites.txt`, kind `L` |
| A39D7E, A4536B | `lea edx,[r8+4]`, Steam lobby member limit | prefix on `SteamMatchmaking.CreateLobby` |

The Steam lobby literal cannot be patched in place: the next instruction derives the lobby type from the same
register (`lea ecx,[rdx-2]` Public, `lea ecx,[rdx-3]` FriendsOnly). The prefix raises a member limit of four to
`Capacity` while the tag is on. The gates go in only after the tag is verified.

### 5.3 Testing without a second Steam account

Built and run: `sh tools/dev/pair.sh` (`src/DevHarness/Loopback.cs`, `cb.ps1 -Id 2`).

- UTC's own online path is Relay: `<CreateOnlineLobby>d__23` 0xA448B0 awaits `UGSAuth.EnsureAuthorized` and a Relay
  allocation, `<JoinLobbyAsync>d__31` 0xA46950 a Relay join. `StartHost` 0xA55E90 (direct, 127.0.0.1:7777) has no
  caller. C
- The harness swaps the live controller for a UTC (its `OnApplicationStartup` adds the `UnityTransport` component and
  builds the payload) and replaces the two Relay steps with a direct connection, keeping the game's bookkeeping:
  ONLINE connection type, `ConnectionApproval`, `ClientConnected`, the client list.
- Run with the stock game and More Colors: two processes on one Steam account start side by side; the client is
  approved, both lobbies show both players, each readies from its own instance, the run starts on both. No exceptions.
- Run with More Players on both sides (`MP="on on"`): same result with a six-cell lobby. Mixed pairs (`on off`,
  `off on`, `on alt`) are each refused with "Failed to connect: version mismatch"; the host's log names both flavours.
- Six instances (`sh tools/dev/pair.sh 5`): all five clients approved, six names in every lobby, the run starts on
  all six, six beasts and six bars in the first room, no exceptions.
- Six instances through a run (`tools/dev/online.sh`, the host skipping states, every per-player RPC sent from the
  instance that owns the player): hub, day one and two fights, trainer (four rounds, level-up, upgrade pick), mission
  offer, shop state, healer (six different potions drunk, each player's injury present on host and clients), day-three
  boss, surgeon with six columns, act two up to night four. Scenes and night states agree on host and clients at
  every step; multipliers read the same on both sides (budget 4.389). One fault found and fixed: the hub UI's
  equipment tooltip count check (`X 94964D`).
- Six instances, run started on day ten: final fight (boss health 6.59), all six down, then GAME_LOSE, UNLOCKS and
  GAME_OVER_STATS with every player's step completing from its own machine and six banners on host and clients.
- Six instances, day ten with god mode and `CameraFocusOnAlly` given to players 5 and 6 on every instance
  (`AfflictAid.Give` changes one machine): enemy health agrees on host and client during the fight, clients 5 and 6
  look through an ally's camera while client 2 keeps its own, then the game's run-end win: CROWD_RESULT, UNLOCKS and
  GAME_OVER_STATS on all six, six banners, and the two statue sets with six active statues on host and client.
  `AssignEndRunAwards` logs "no available awards" for players without stats, as in local co-op.
- Limits: one player per instance, so six players need six instances (about 3.4 GB each). The Steam lobby, the lobby
  data check, invites and Relay are not exercised; approval and everything after it are.

## 6. Save

- `NetworkSession.CreateCheckpoint` is host only and writes `CheckpointOnline` (or `CheckpointLocal`) with
  `playerCount` 6. The unmodded lobby of that mode then throws on entry (01, section 2.6). C
- `SaveHistoryCodexRpc` adds a history entry on the machine that executes it; with six beasts the unmodded history
  page throws. Whether every client executes it is P.
- The guard described in 01, section 3.4 is built (`SaveGuard.cs`, side file `SaveData.moreplayers`) and checked in
  the sandbox with local co-op runs and with six online instances: history on every machine, the host's checkpoint,
  restart, restore from the lobby, and the same saves with the mod off. C
- Achievements and Steam stats are written per machine during a real session, as in any real run.
- A run outside the harness uploads exceptions to the game's crash report service, tagged `modded`.

## 7. Still open

- Displayed text of the `UI/Error*` terms; what a client sees when Steam itself refuses entry.
- Whether the denial reason reaches a Relay client before the disconnect.
- Relay `maxConnections` semantics and plan limit.
- Serialized `NetworkConfig` values (tick rate, timeouts); a live `dump` of the NetworkManager settles it.
- Needs two machines or the loopback pair: the join burst for a late fifth or sixth client, host bandwidth with five
  remote clients, reconnect of index 4+. (Checkpoint sync and restore with six ran on the loopback rig; the restore names are packed
  two to a variable by `Lobby.PackRestoreNames`.)
