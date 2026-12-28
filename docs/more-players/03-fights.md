# More players: the fights (arena levels)

Static analysis only (decomp/src, rva_dump, disassembly of the local `gh/GameAssembly.dll` copy). Nothing was run in the game.
Lines are `decomp/src/<File>.c:<line>`; RVAs are hex. Every array length on a prefab or ScriptableObject is unknown until dumped live (section 4).

## 1. Summary

- Player lists (`PlayerManager.players`, `localPlayers`) are `List<Player>`; most fight code loops over them and works for any N.
- Hard failures at player index 4+ (IndexOutOfRange): `BossLevelDef.chainLayoutsPerPlayerCount[playerCount-1]`, arena `spawnPoints[spawnOrder]`,
  `NetworkSceneRoot.clientStates[playerIndex]` (`new int[4]`), HUD health bar prefab arrays, weapon rack arrays, `EnemyManager` hallucination arrays.
- Difficulty silently falls back to solo values at 5+: the level budget multiplier is 0.99 (4 players: 3.167), big boss health about a third of the
  4-player value, crowd max support uses the 1-player numbers, the downed-player wave speed-up is 0.
- Enemy health and damage per extra player are linear (`1 + (n-1) * 0.05` and `* 0.08`) and extrapolate with no change.
- Chain layouts are data: per arena an `ArenaChainLayout[]`, each with `validPlayerCounts bool[]` and connection lists keyed by spawn index.
  With length-4 `validPlayerCounts` no layout qualifies at 5+, so the game logs an error and uses layout 0. Connections only name spawn indices 0-3.
- Camera, game over, revive, crowd data, AI attack slots, missions, pickups: lists, dictionaries or arrays sized by player count. No four found.
- All literals are in native code, so the fixes are: grow arrays at runtime, postfix the scaling getters, and replace or gate two method bodies.

## 2. Systems

Kinds used in the tables:
A = array on a prefab or ScriptableObject field (can be replaced at runtime); B = array allocated in code with a literal size;
C = literal loop bound, clamp or switch in native code; D = per-player-count data with no entry for 5+; E = other.

### 2.1 Difficulty scaling

How it works. `PlayerManager.get_PlayerCount` (7D5D50) counts connected clients (minimum 1). A level's enemy budget is
`LevelDifficultyMultiplier(day) * const * ArenaLayout.difficultyScale(+0xB0) * PlayerCountLevelDifficultyMultiplier` (`LevelDef.GenerateLevel`, B54B10,
LevelDef.c:1145); boss levels use `chainLayout.difficultyScale(+0x44) * PlayerCountLevelDifficultyMultiplier * BossDifficultyMultiplier(act)`
(`BossLevelDef.GenerateLevel`, 672A20, BossLevelDef.c:181). `WaveDef.GenerateWave` (B62550) spends the budget on enemies.
Enemy health is `Enemy.get_MaxHealth` (697820, Enemy.c:4051):
`baseHealth * ... * PlayerCountEnemyHealthMultiplier(tier) * GetEnemyDayDamageScalingMultiplier(tier, true)`.

Values today (constants read from the binary; the `DifficultyConfig` fields default to 1.0 and can be changed by remote config):

| Players | Base table | Remote factor | PlayerCountLevelDifficultyMultiplier |
| --- | --- | --- | --- |
| 1 | 1.0 | playerCount1P * 0.99 | 0.99 |
| 2 | 1.6 | playerCount2P * 1.08 | 1.728 |
| 3 | 2.15 | playerCount3P * 1.1536 | 2.480 |
| 4 | 2.6 | playerCount4P * 1.218 | 3.167 |
| 5+ | 1.0 (default branch) | playerCount1P * 0.99 (default branch) | 0.99 |

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `GladiatorConsts.get_PlayerCountLevelDifficultyMultiplier`: base 2->1.6, 3->2.15, 4->2.6, else 1.0 | 9F2200, GladiatorConsts.c:3872. Real call sites: 672C94 (BossLevelDef.GenerateLevel), B5669D (LevelDef.GenerateLevel), B6404E (WaveDef.GenerateWave) | C | Solo budget: about 31% of the 4-player enemy budget | Postfix: for n > 4 multiply `__result` by `base(n)` (section 3a); the original used base 1.0 and the remote factor comes from the hook on 8E5360 | CONFIRMED |
| `DifficultyConfig.GetPlayerCountMultiplier(int)`: switch 2/3/4, default = 1P | 8E5360, DifficultyConfig.c:15. Fields +0x14/+0x18/+0x1C/+0x20. Call sites: 9F22D1, 9EFF9B | C + D | Returns the 1-player value | Postfix: for n > 4 return `playerCount4P * f(n)` (section 3a) | CONFIRMED |
| `GladiatorConsts.GetEnemyDayDamageScalingMultiplier(tier, isHealthNotDamage)`: for tier 5 (BigBoss) health it has its own inlined copy of the base table (2->1.6, 3->2.15, 4->2.6, else 1.0), times `GetPlayerCountMultiplier` (a real call), times `BossDifficultyMultiplier(act)` | 9EFDC0, GladiatorConsts.c:2651 (float math only visible in disassembly) | C | Big boss health = solo scaling. With the linear health term: about 33% of the 4-player value | Postfix: when tier == 5, isHealth and n > 4, multiply `__result` by `base(n)` (the inlined base is 1.0 there). The remote factor is fixed by the hook on 8E5360 | CONFIRMED |
| `GladiatorConsts.DownedPlayerWaveSpeedUp(int)`: 2->0.5, 3 or 4->1.0, else 0 | 9EF550, GladiatorConsts.c:3917; caller `EnemyManager.UpdateDownedPlayerWaveSpeedUp` 6A3B30, EnemyManager.c:9560 | C | No wave speed-up while players are down | Postfix: n > 4 -> 1.0 | CONFIRMED |
| `GladiatorConsts.get_MaxEnemies` returns 15 | 9F2160, GladiatorConsts.c:4644; 5 real call sites (EnemyManager.Update, SpawnWave, DeployHeldBackInitialEnemies, SpawnReenforcementWave, BossWaveDef.GenerateWave) | C | Not a crash. A larger budget only makes fights longer, not denser: at most 15 enemies alive | Optional postfix: 15 + 1.5 per player above 4 (18 at 6, 21 at 8). Check frame time first | CONFIRMED |
| Elite chance bonus `(n-1) * EliteUpgradePercPerExtraPlayer` (0.15), clamped 0..1 | WaveDef.GenerateWave B62550, WaveDef.c about 776; static `GladiatorConsts` +0x100 | E | 6 players: +0.75; 8 players: +1.05, every candidate becomes elite | Set the static to `0.45 / (n-1)` for n > 4 at level start (keeps the 4-player bonus), or accept | CONFIRMED |
| `PlayerCountEnemyHealthMultiplier(tier)` = `1 + (n-1) * 0.05` (bosses use `BossHealthPerExtraPlayer`, also 0.05) | 9F1530, GladiatorConsts.c:3561; statics +0xF8, +0xF4 | E | Extrapolates: 1.25 at 6, 1.35 at 8 | None needed | CONFIRMED |
| Enemy damage `1 + (n-1) * 0.08` for tiers below MiniBoss | 9F1470 (inlined; also inside 9EFDC0); static +0xFC | E | Extrapolates: 1.40 at 6, 1.56 at 8. May be harsh | Optional: lower static +0xFC for n > 4 | CONFIRMED |
| `BossWaveEnemyGroup.minPlayerCount` (+0x20): group used when `minPlayerCount <= playerCount` | BossWaveDef.GenerateWave 7B79E0, BossWaveDef.c:1 | D | All groups included; fine | None | CONFIRMED |
| Solo-versus-multiplayer only: `GetPlebMultiplier` (8E53B0), `BossDifficultyMultiplier` (9EF180), `LevelDifficultyMultiplier` (9F10A0), `DayDamageRemoteConfigMultiplier` (9EF300), `EnemyCount.get_AgentsToSpawn`/`get_MinAgentCount` (9DD920/9DD990), `GetTrapDamageScalingMultiplier` (9F0950), `NetworkAgent.get_OffhandThrowCount` (72D8B0), `FormationDef.IsValidChoice` (9DF4E0) | as listed | E | 5+ treated as multiplayer; fine | None | CONFIRMED |
| Mission requirements: kill quotas `TotalEnemyCount / n`, reward `(n+1) * const` | Mission..ctor 734830, Mission.c:124-404 | E | Plain arithmetic; quotas hit their minimum clamps (1 or 2) sooner | None | CONFIRMED |
| `RunDataManager.get_PlayerLevelHealthModifier` and similar: value / n | 80F340, 80F140, 7FA170 | E | Plain division | None | CONFIRMED |

### 2.2 Chains and layouts

How it works.
- `ArenaLayout` (one per arena prefab): `spawnPoints Transform[]` +0xA0, `chainLayouts ArenaChainLayout[]` +0xA8, `difficultyScale` +0xB0.
  The index into `chainLayouts` is the layout index; it appears to follow the `ChainLayout` enum (Unchained=0, BallAndChain=1, ChainedIn2s=2,
  ..., ChainedInSnake=9, ChainedInStar=11, ChainedInLoop=12, ..., BallPlayerPlayer=22).
- `ArenaChainLayout` (MonoBehaviour): `validArenas` +0x20, `occurrenceMultiplier` +0x28, `validPlayerCounts bool[]` +0x30, `chainCategory` +0x38
  (Free, Constrained, SmallGroup, LargeGroup, Immobile), `blockRangedEnemies` +0x3D, `chainSetting` +0x40, `difficultyScale` +0x44,
  `overrideSpawnPoints` +0x48.
- `ArenaChainTogether : ArenaChainLayout` holds the chain data: `chainLength` +0x50,
  `playerChainConnections List<ChainToOtherPlayerConnection{player0SpawnIndex +0x10, player1SpawnIndex +0x14, offsetCenter +0x18}>` +0x58,
  `staticObjectsToSpawn` +0x60, `staticChainConnections List<{playerSpawnIndex, staticObjectIndex, staticObjectConnectionIndex}>` +0x68,
  `dynamicChainConnections List<{List<int> connectedPlayers +0x10, objectPrefab +0x18, spawnAtZero +0x20}>` +0x70.
- Choice: `EnemyLevelMakeup.RandomlySelectChainLayout` (6B0C60, EnemyLevelMakeup.c:578) on `EnemyLevelMakeup.layout` (+0x18). First level of a
  run: index 1 for 1 player, 9 for 3 players, otherwise 2. Later levels: weighted random (each layout added `occurrenceMultiplier` times) over
  layouts with `playerCount <= validPlayerCounts.Length && validPlayerCounts[playerCount-1]`, valid for the act and variant, category different from
  the previous level, not Immobile when ranged enemies are present, not banned by an enemy. A second pass drops the category rule. If the list is
  still empty: `Debug.LogError`, then `chainLayouts[0]`, index 0. Result goes to `chainLayout` +0x20 and `chainLayoutIndex` +0x2C.
- Boss levels do not choose: `BossLevelDef.chainLayoutsPerPlayerCount[playerCount-1]`.
- Spawn: `GameLevel.OnAllPlayersSpawned` (6BD270, GameLevel.c:6602) calls the layout's virtual `OnAllPlayersSpawned(level, PlayersInSpawnOrder)`.
  `ArenaChainTogether.OnAllPlayersSpawned` (66E290, ArenaChainTogether.c:182) and `SpawnPlayerToPlayerChains` (66F5E0, :459) walk the connection
  lists; an entry whose spawn index is >= `players.Count` is skipped. `ChainManager` keeps chains in Lists (no limit).

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `BossLevelDef.chainLayoutsPerPlayerCount int[]`, indexed `[playerCount-1]` with a bounds check | field +0x20; ctor 6731A0 allocates `new int[4]`; use in GenerateLevel 672A20, BossLevelDef.c:75 | A + D | IndexOutOfRangeException: the boss level is not generated | Prefix on `BossLevelDef.GenerateLevel`: if `Length < n`, replace the field with an `int[n]` (copy, fill 4+ with entry [3] or a chosen layout) | CONFIRMED (code); asset length 4 PLAUSIBLE |
| `ArenaChainLayout.validPlayerCounts bool[]`: `n <= Length && [n-1]` | field +0x30; test in 6B0C60, EnemyLevelMakeup.c about 1057-1060 and 1217-1219 | A + D | No candidate; error logged; always layout 0 (first level of a run: index 2) | Prefix on `RandomlySelectChainLayout`: for each entry of `layout.chainLayouts`, replace with a `bool[n]`, entries 5+ from a mod table keyed by layout index (section 3b) | CONFIRMED (code); lengths PLAUSIBLE |
| First level rule: 1 player -> 1, 3 -> 9, else 2 (ChainedIn2s) | 6B0C60, EnemyLevelMakeup.c:578 onward | C | 5+ get ChainedIn2s; with today's data only players 0-3 are chained | Fine once the connections for 4+ exist. Postfix can overwrite `chainLayout`/`chainLayoutIndex` if another first layout is wanted | CONFIRMED |
| Connection lists name spawn indices 0-3 only | `ArenaChainTogether` +0x58, +0x68, +0x70 (prefab data) | A + D | Players at spawn index 4+ are simply unchained in every layout | Append entries at runtime (section 3b) before `OnAllPlayersSpawned` runs, on every client | CONFIRMED (code); contents PLAUSIBLE |
| `ArenaChainAttachFinalPlayerToBall` (66B310, 66B0C0), `ArenaChainAttachFinalPlayerToGround` (66B600): add a connection for player `n-1` | ArenaChain*.c | E | Work for any N (the last player gets the ball or the ground anchor) | None | CONFIRMED |
| `ArenaChainPlayersInLoop` (66B7B0): clears and rebuilds the loop for `players.Count` | ArenaChainPlayersInLoop.c | E | Works for any N | Only needs `validPlayerCounts` | CONFIRMED |
| `ArenaLayout.GetSpawnPoints(idx, playerCount)` ignores `playerCount` | B69310, ArenaLayout.c:251 | E | See 2.3 | See 2.3 | CONFIRMED |
| `Chain.ContactInfo.totalEncircledForce = new float[4]` | ctor 7CB1D0, Chain.c:77; static `EncircledSideSegments` | B | Sides around an encircled enemy, not players (by name; `IsEncircled` 7C1120 not read) | None expected | PLAUSIBLE |

### 2.3 Spawn points

How it works. `GameLevel.OnStateChanged(2)` (6C0470, GameLevel.c:5538) loops over `NetworkSession.Clients`, registers each in
`playerDeathNotified`, and spawns client i at `spawnPoints[RunDataManager.playerSpawnOrderMaps[i]]`, where `spawnPoints` is
`ArenaLayout.GetSpawnPoints(chainLayoutIndex, playerCount)`: the layout's `overrideSpawnPoints` (+0x48) if not empty, else
`ArenaLayout.spawnPoints` (+0xA0). `playerSpawnOrderMaps` (List<int>, RunDataManager +0x178) is a random permutation of 0..n-1 built in
`GenerateOptionsForTrainingRoom` (7F5AA0). Chain connections refer to these spawn indices.

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `spawnPoints[spawnOrder]` with a bounds check; arrays are prefab data | 6C0470, GameLevel.c:5538; `ArenaLayout` +0xA0; `ArenaChainLayout` +0x48 | A + D | IndexOutOfRange for any spawn order >= array length. The exception ends the loop, so the players after it are not spawned either | Postfix on `ArenaLayout.GetSpawnPoints` (one call site, 6C0C63): if `__result.Length < playerCount`, return a padded copy with new Transforms (cached per layout and chain index). Place 4/5 and 6/7 next to each other so chained pairs start together | CONFIRMED (code); lengths PLAUSIBLE |
| `NetworkSceneRoot.clientStates = new int[4]`, written as `clientStates[clientID.playerIndex] = state` | field +0xB0; ctor A34DA0 (NetworkSceneRoot.c:665) and the GameLevel (GameLevel.c:13424), GameLevelTutorial, GameLobby, GameReconnectLobby ctors; `NotifyStateRpc` A34250, NetworkSceneRoot.c:432 | B | IndexOutOfRange on the host when a client with index >= 4 reports a state | Postfix on the ctors (or first `OnNetworkSpawn`): replace with `int[N]` | CONFIRMED |
| `NotifyStateRpc`: all-equal check runs over `min(4, Clients.Count)` | A34250 (literal 4 before the loop) | C | Clients 4+ are never waited for: the scene state advances when the first four agree | Gate prefix in the Execute stage: write the entry, and if any client index >= 4 has another state, set the stage to Send and skip the original; otherwise let the original run. Or replace the body | CONFIRMED |

The last two rows are the scene state machine shared with the lobbies; they may also be in the networking report. A fight cannot start without them.

### 2.4 Camera

How it works. One shared `ArenaCamera` (singleton; `zoomMin` +0x40 = 50, `zoomMax` +0x44 = 75 from the ctor; `targetGroup` +0x30;
`framingTransposer` +0x48). `GameLevel.OnPlayerSpawned` (6C0040, GameLevel.c:6459) adds each local player (flag `Player` +0x39) to the
`CinemachineTargetGroup` with weight 1, radius 1. Remote players are not camera targets. No split screen.

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Target group members | 6C0040; Cinemachine `AddMember` (a List) | E | No limit | None | CONFIRMED |
| Framing limits (`zoomMin`/`zoomMax`, group framing size, min/max distance on the transposer) | `ArenaCamera` fields; prefab values | E | Online: unchanged. Local co-op with 5+ on one screen: the group may not fit at max zoom | Raise `zoomMax` and the transposer's maximum distance by player count after dumping the values | PLAUSIBLE |
| Off-screen markers: `Dictionary<ulong, UIOffscreenPlayerMarker>` | `UIGameHUD` +0x158; `RefreshOffscreenPlayerMarkers` 941D80 (not read) | E | Dictionary keyed by object id; no limit expected. Marker colour comes from the per-player colour arrays (other report) | Check live | PLAUSIBLE |

### 2.5 Downed, revive, game over

How it works. `GameLevel.OnPlayerDeath` (6BF960) -> `NotifyClientDeathRpc` (6BC1F0, GameLevel.c:9560) sets
`playerDeathNotified[client] = true` (Dictionary<ClientIdentifier,bool>, +0x130); the level is lost when no `false` value is left.
Revives are per player (`Player.ReviveRpc` 786B10, `HasRevives` 799850).

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Game over test | 6BC1F0 | E | Dictionary; any N. Depends on every client being registered in the spawn loop of 2.3 (the exception there would leave clients out) | None beyond 2.3 | CONFIRMED |
| `EnemyManager.enemiesAssignedToFinishDownedPlayers = new Enemy[playerCount]`, indexed by `PlayerIndex` | StartLevelRoutine 6C7BC0, EnemyManager.c:987-992; use in `UpdateDownedPlayerTargeting` 6A3130, :9674 | E | Sized by count; fine while player indices are contiguous (0..n-1) | None | CONFIRMED |
| `DownedPlayerWaveSpeedUp` returns 0 for 5+ | 9EF550 | C | See 2.1 | See 2.1 | CONFIRMED |
| `GameLevel.resultStepComplete = new bool[Clients.Count]` | OnNetworkSpawn 6BEC50, GameLevel.c:5363 | E | Sized by client count | None | CONFIRMED |

### 2.6 Weapons and pickups

How it works. Before a fight the lobby spawns weapon racks and shields from `RunDataManager`: `weaponSpawnCount` +0x184,
`weaponSpawnTypes PickupType[]` +0x188, `shieldSpawnCount` +0x190, set in `GenerateOptionsForTrainingRoom` (7F5AA0, RunDataManager.c about
7090-7180): `shieldSpawnCount = n/2` (+1 half the time when n is odd), `weaponSpawnCount = max(2, n)`, and a fill loop `for i in 0..3`.
In the arena, `PickupManager.Init` (7A4480, PickupManager.c:114-125) allocates its per-player arrays (+0xA8, +0xD0) with `playerCount`.

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `weaponSpawnTypes = new PickupType[4]`; fill loop bound 4 | ctor 80E270, RunDataManager.c:19458; fill in 7F5AA0 | B + C | Only 4 types exist | Postfix on `GenerateOptionsForTrainingRoom`: either clamp `weaponSpawnCount` to 4, or grow the array to n and fill entries 4+ (copy from 0..3 or roll again) | CONFIRMED |
| `GameLevelLobbyExtras.SpawnWeaponRacks`: `i < weaponSpawnCount`, indexes `weaponRackNetworkObjects[i]` (+0x90, prefab array) and `weaponSpawnTypes[i]` | 6CADF0, GameLevelLobbyExtras.c:1864 | A + C | IndexOutOfRange at i = 4, after 4 racks | Simplest: clamp `weaponSpawnCount` to `min(weaponSpawnTypes.Length, weaponRackNetworkObjects.Length)`. More racks need new rack objects in the lobby scene | CONFIRMED (code); rack array length PLAUSIBLE |
| `SpawnShields`: bounded by `shieldSpawnPositions.Length` (+0xA0) | 6CAAB0 | E | Safe; shield count stops at the number of positions | None | CONFIRMED |
| `weaponSpawnCount`/`weaponSpawnTypes` getters are inlined | 0 call sites | E | Cannot be hooked; write the fields instead | - | CONFIRMED |
| `PickupManager` per-player arrays | 7A4480; indexed by `PlayerIndex` in Update (PickupManager.c:717-759) | E | Sized by count | None | CONFIRMED |
| Crowd money: per player `Round(20 * crowdScore / const * multipliers)`, summed | `RunDataManager.GetTotalCrowdIncome` 7FB7D0, `GetIndividualCrowdIncome` 7FA480; `MaxCrowdMoneyPerPlayerPerDay` = 20 | E | Scales with N | None | CONFIRMED |

### 2.7 Crowd

How it works. `CrowdManager.StartLevel` (BA1FF0, CrowdManager.c:968) allocates `playerCrowdDatas = new PlayerCrowdData[playerCount]` (+0xB0),
indexed by `PlayerIndex`, and sets `maxExcitement` (+0x100) to the sum of `GetMaxSupportFromEnemy` over the level's enemies.
`GetMaxSupportFromEnemy` (BA1410) = `CrowdMaxSupportMultiplier * (enemyHealth * partialHealth + ExpectedPlayerStrength * 10) * supportPerHealth`.

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `GladiatorConsts.get_CrowdMaxSupportMultiplier` / `DifficultyConfig.GetCrowdMaxSupportMultiplier(int)`: 2/3/4 -> +0xD4/+0xD8/+0xDC, default -> `crowdMaxSupport1P` (+0xD0) | 9F1E00 (GladiatorConsts.c:3752, one call site BA1610); 8E52E0 (DifficultyConfig.c:68) | C + D | 1-player value | Postfix on 9F1E00: for n > 4 return the 4-player field | CONFIRMED |
| Support per enemy health: 2 -> 4.173, 3 -> 4.29, 4 -> 4.173, default 3.861 | inlined in `GetMaxSupportFromEnemy` BA1410; the getter BA3FD0 has 0 call sites | C | 1-player value (3.861) | Postfix on `GetMaxSupportFromEnemy`: for n > 4 multiply by 4.173 / 3.861 | CONFIRMED |
| `playerCrowdDatas` sized by `playerCount` | BA1FF0; also read in `CrowdAnimator.ResolveCrowdState` 7CDDB0, CrowdAnimator.c:1034 | E | Fine while indices are contiguous | None | CONFIRMED |
| Boredom decay `maxExcitement * rate / playerCount` | `PlayerCrowdData.UpdateExcitementDecay` BA9FF0 | E | Plain division | None | CONFIRMED |
| HUD crowd meters: local player count < 2 -> single meter; 2 -> `crowdMeter2P` (+0xD8); 3 -> `crowdMeter3P` (+0xE0); 4 and more -> `crowdMeter4P` (+0xE8), instantiated once per local player | `UIGameHUD.InitCrowdMeters` 941220, UIGameHUD.c:1649 | C | Online: one meter, no change. Local co-op 5+: five or more copies of the 4-player meter, layout may overflow | Cosmetic: adjust the layout group after `InitCrowdMeters` | CONFIRMED (code); look PLAUSIBLE |
| `CrowdManager.excitements NetworkVariable<float>[]` (+0xB8) | no reader or writer found | - | Unused | None | CONFIRMED |

### 2.8 AI targeting

How it works. Each target has an `AIAttackerPie`: `pieSlices` and `hallucinationSlices` are Lists (+0x10, +0x18); `BookSlice` (648230,
AIAttackerPie.c:121) appends, `RearrangeSlices` (649EA0, :1120) spreads the booked attackers over angles (mod 360). One pie per player.

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| Attack slots | AIAttackerPie.c | E | Lists; no per-player-count limit | None | CONFIRMED |
| `EnemyManager.T_NextHallucinations = new float[4]` (+0x150) and `hallucinationCounts = new int[4]` (+0x158), indexed by `PlayerIndex` for players with the HallucinateEnemies injury (InjuryType 17) | allocation in StartLevelRoutine 6C7BC0, EnemyManager.c:981-986; use in `EnemyManager.Update` 6A4F50, about :4391-4470 | B | IndexOutOfRange every frame of `EnemyManager.Update` once a player with index >= 4 has that injury; everything after that point in Update is skipped | Prefix on `EnemyManager.Update`: if either array is shorter than the player count, replace it with a longer copy | CONFIRMED |
| Enemy count per target, finisher assignment | `UpdateDownedPlayerTargeting` 6A3130 | E | Array sized by count | None | CONFIRMED |

### 2.9 Skills, passives, injuries

| What | Where | Kind | At 5+ today | Remedy | Conf. |
| --- | --- | --- | --- | --- | --- |
| `Player.contagiousCarrierLastInRange = new float[4]` (+0x988) | ctor 797FF0, Player.c:37591; `GetContagiousCarriersInRange` 76F340, Player.c:23236 guards `playerIndex < Length` | B | No crash. A contagious carrier (injury 0x3F0) with index >= 4 is ignored by every other player | Postfix on the Player ctor or spawn: replace with `float[N]`, same initial value as the original entries | CONFIRMED |
| `PlayerManager.GetRandomAlly` | 7D4AF0, PlayerManager.c | E | Builds a List from `players`; any N | None | CONFIRMED |
| `UIGameHUD.playerHealthBarPrefabs[PlayerIndex]` (+0x48, local players) and `playerClientHealthBarPrefabs[PlayerIndex]` (+0x50, remote players) | `CreateAgentHealthBar` 93FF50, UIGameHUD.c:3834 (player part about 4040-4070) | A | IndexOutOfRange when the bar of player index >= 4 is created: no health bar, and whatever the caller does after it is skipped | At HUD Awake (93F0A0) grow both arrays to N, entries 4+ = copies of entries 0-3 (colour then fixed up by the colours work) | CONFIRMED (code); lengths PLAUSIBLE |
| `UIAgentHealthBar.Initialise`: loop bound `min(array(+0x120).Length, PlayerCount)` | 9194A0, UIAgentHealthBar.c:640 | C | Safe clamp; whatever it shows per player stops at the array length | Check live what the array is | CONFIRMED (bound) |
| `MusicManager.playerPitches = new int[4]` (+0xD8) | ctor 6755B0, MusicManager.c:2490 | B | No reader found; unused | None | PLAUSIBLE |
| `Enemy.get_IsReadyForExecution` (696E40) and `Player.UpdateStuckInObstacleRescue` allocate a 4-element array of the same non-player type | arr of class `_DAT_184d75958` | B | Looks like a 4-corner or 4-direction probe, not players (not read in full) | None expected | PLAUSIBLE |
| Switch-only switches `PlatformVolumeProfile.Switch2SSAOMaxPlayers`, `SwitchShadowsMaxPlayers` | setters are the shared empty stub 60B5A0 on PC | E | No effect on PC | None | CONFIRMED |

Not examined: individual boss scripts (Rhino, Goliath, Siege, RomeSpearBossPhases, Senate), `SkillGenerator`/`SurgeryGenerator`
(lobby side), `RunEndPoses.modelsPlayerCount1..4` (end of run screen), `UIGameHUD.RefreshOffscreenPlayerMarkers`.
A scan of the functions that allocate a literal 4-element array turned up, outside fights, the lobby and session classes
(`GameServerLobby`, `NetworkSession.ClientList`, `PersistentData.SessionData`, lobby UI pages), which belong to the other reports, and
`GameLevelLobbyExtras.playerBounds = new BoxCollider[4]` (ctor 6CC1F0, used by `UpdatePlayerBounds` 6CB020; not read, likely the four sides of the
camera bounds). Boss scripts were not in that list, but prefab-sized arrays would not show up in such a scan.

## 3. Answers

### a. Scaling enemy spawns and health for more players

Inputs that depend on player count, and what to do with each:

1. Level enemy budget: `PlayerCountLevelDifficultyMultiplier` = base table * remote factor. Broken at 5+ (0.99). Extend.
2. Big boss health: same table, inlined in `GetEnemyDayDamageScalingMultiplier`. Broken at 5+. Extend with the same curve.
3. Health per extra player (+5% each, all tiers) and damage per extra player (+8% each, below MiniBoss): linear, already extend.
4. Elite chance: +15% per extra player, saturates at 8. Cap or rescale.
5. Wave speed-up while players are down: 0 at 5+. Return the 3-4 player value.
6. Max enemies alive: 15, constant. Optional raise.
7. Crowd max support (two switches): 1-player values at 5+. Use the 4-player values.
8. Boss wave groups (`minPlayerCount`): fine.

Proposed curve. The base table rises by +0.6, +0.55, +0.45; continuing the falling steps gives
`base(n) = 2.6 + 0.4*(n-4) - 0.025*(n-4)*(n-5)`. The remote factor rises by smaller steps each time (1.08, 1.1536, 1.218).

| Players | base(n) | factor f(n) | Budget multiplier | Budget per player | Health mult. | Big boss health vs 4 players |
| --- | --- | --- | --- | --- | --- | --- |
| 4 (game) | 2.60 | 1.218 | 3.17 | 0.79 | 1.15 | 1.00 |
| 5 | 3.00 | 1.27 | 3.81 | 0.76 | 1.20 | 1.26 |
| 6 | 3.35 | 1.31 | 4.39 | 0.73 | 1.25 | 1.51 |
| 7 | 3.65 | 1.34 | 4.89 | 0.70 | 1.30 | 1.75 |
| 8 | 3.90 | 1.36 | 5.30 | 0.66 | 1.35 | 1.97 |

Big boss health per player stays close to the 4-player value (0.91 units per player at 4, 0.92 at 6, 0.90 at 8).
Make `base` and `f` config entries so they can be tuned after play tests.

Hooks (all are real call targets, so prefix/postfix works):
- Postfix `DifficultyConfig.GetPlayerCountMultiplier` (8E5360): n > 4 -> `playerCount4P * f(n)`. Both users (9F2200 and 9EFDC0) call it,
  so this one hook supplies the remote factor everywhere.
- Postfix `GladiatorConsts.get_PlayerCountLevelDifficultyMultiplier` (9F2200): n > 4 -> `__result *= base(n)` (the original took base 1.0).
- Postfix `GladiatorConsts.GetEnemyDayDamageScalingMultiplier` (9EFDC0): tier == BigBoss, isHealthNotDamage, n > 4 -> `__result *= base(n)`.
- Postfix `GladiatorConsts.DownedPlayerWaveSpeedUp` (9EF550): n > 4 -> 1.0.
- Postfix `GladiatorConsts.get_CrowdMaxSupportMultiplier` (9F1E00) and `CrowdManager.GetMaxSupportFromEnemy` (BA1410) as in 2.7.
- Optional: postfix `get_MaxEnemies` (9F2160); write the statics `EliteUpgradePercPerExtraPlayer` (+0x100) and `EnemyDamagePerExtraPlayer` (+0xFC)
  when a level starts with n > 4, and restore them when n <= 4.

Level generation runs on the host; enemy max health is computed on each machine from the player count, so every player needs the same mod and settings.

### b. The random chains

Where the data lives: on each arena prefab, `ArenaLayout.chainLayouts[]` holds one `ArenaChainLayout` component per layout index
(most are `ArenaChainTogether`). "All chained" is ChainedInSnake (9), ChainedInLoop (12) or ChainedInStar (11); "2 and 2" is ChainedIn2s (2);
"no chains" is Unchained (0). Which layouts a player count may get is `validPlayerCounts`; how often is `occurrenceMultiplier`; boss levels use
`BossLevelDef.chainLayoutsPerPlayerCount`.

To support N players, edit the data in memory (never the asset files):

1. `validPlayerCounts`: replace with `bool[N]`. Entry for n > 4 from a mod table keyed by layout index. Start with: copy the 4-player entry
   for layouts that make sense at any size (Unchained, ChainedIn2s and its ball variants, ChainedInSnake and variants, ChainedInLoop,
   ChainedInStar, ChainedToCenter variants), false for the fixed-size ones (BallAndChain, ChainedIn3s_Ball, ChainedIn4s_Ball, TwoBallsAndChains,
   BallSnakeBall, BallPlayerPlayer) until their data has been looked at.
2. Connections, appended to the existing lists (new entries reuse `offsetCenter`, `objectPrefab`, `spawnAtZero` from an existing entry):
   - ChainedIn2s: `playerChainConnections` += (4,5), (6,7). With an odd count the last player is loose, which is what the code does for a
     missing index today. This is "2 and 2 and 2" at six players.
   - ChainedInSnake: += (3,4), (4,5), (5,6), (6,7).
   - ChainedIn3sWithOthersLoose: += (3,4), (4,5) gives 3 and 3 at six players.
   - ChainedIn2sWithOthersLoose: leave as is (one pair, the rest loose) or add a second pair from six players up.
   - ChainedInStar and the shared-ball layouts: add 4..N-1 to the `connectedPlayers` list of the existing dynamic connection.
   - ChainedIn2s_Ball: add one dynamic connection per new pair, `connectedPlayers` = [4,5], [6,7], prefab from entry 0.
   - ChainedToCenter variants: `staticChainConnections` += {playerSpawnIndex 4.., staticObjectIndex of the existing entries,
     staticObjectConnectionIndex reused or cycled}. Needs the attach points of the static object checked live.
   - ChainedInLoop, final-player-to-ball, final-player-to-ground: procedural, nothing to add.
   New groupings for six or eight (3 and 3, 4 and 2, 4 and 4) can be made without new prefabs by giving an existing `ArenaChainTogether`
   a different connection list per player count: keep a mod-side table `layout index -> player count -> connections`, save the shipped
   list once, and in a prefix on `ArenaChainTogether.OnAllPlayersSpawned` (66E290) write the table's list for the current count, or the
   shipped list when the table has no entry. Appending needs no restore (entries past `players.Count` are skipped); replacing does.
3. `chainLength` (+0x50) is per layout; a snake of eight may need no change, a star may. Check in play.
4. Boss levels: grow `chainLayoutsPerPlayerCount` to N, entries 4+ = entry [3] (or Unchained while testing).
5. Spawn points: pad as in 2.3, with 4/5 and 6/7 adjacent so pairs start within chain length.

When to apply: a prefix on `EnemyLevelMakeup.RandomlySelectChainLayout` (6B0C60) covers the host's choice, but chains are spawned on every machine
from that machine's copy of the layout, so apply the same edits wherever a layout becomes live: a prefix on
`ArenaChainTogether.OnAllPlayersSpawned` and on `BossLevelDef.GenerateLevel`, plus the `GetSpawnPoints` postfix. Editing the prefab component
(reached through `EnemyLevelMakeup.layout` or `LevelDef.layoutOptions` +0x18 / `BossLevelDef.arenaLayout` +0x18) before the arena is instantiated
carries over to the instance. Make every edit idempotent (check the length or a marker before appending).

### c. Other silent assumptions of four in a fight

Crashes or hangs (must fix):
- `NetworkSceneRoot.clientStates` int[4] and the `min(4, clients)` wait in `NotifyStateRpc` (2.3).
- Arena spawn point arrays (2.3) and `BossLevelDef.chainLayoutsPerPlayerCount` (2.2).
- `UIGameHUD` player health bar prefab arrays (2.9).
- `EnemyManager` hallucination arrays (2.8).
- Weapon racks: `weaponSpawnCount = playerCount` against 4-entry arrays (2.6).

Silent wrong behaviour:
- Solo difficulty and solo crowd values at 5+ (2.1, 2.7); no wave speed-up when players are down.
- Chain layout always 0, extra players never chained (2.2).
- Contagious carriers with index >= 4 ignored (2.9).
- Elite chance saturating; 15-enemy cap (2.1).
- Local co-op only: crowd meter layout and camera framing (2.4, 2.7).

Assumption shared by several arrays sized with `PlayerCount` and indexed with `PlayerIndex` (`playerCrowdDatas`, `PickupManager` arrays,
`enemiesAssignedToFinishDownedPlayers`): indices must be 0..n-1 with no gaps. That is already true at four players; the lobby work must keep it true.

## 4. Live checks needed

Dump with the dev instance (`tools\dev\cb.ps1`), none of it was verified here:

1. Every `ArenaLayout` (from each `LevelDef.layoutOptions` and each `BossLevelDef.arenaLayout`): `spawnPoints.Length`, positions, `chainLayouts.Length`.
2. Every `ArenaChainLayout` in those arrays: index, concrete type, `validPlayerCounts` (length and values), `occurrenceMultiplier`, `chainCategory`,
   `chainSetting`, `difficultyScale`, `overrideSpawnPoints.Length`; confirm the array index equals the `ChainLayout` enum value.
3. Every `ArenaChainTogether`: `chainLength`, the three connection lists in full, `staticObjectsToSpawn` and the attach point count of each object.
4. Every `BossLevelDef`: `chainLayoutsPerPlayerCount` (length, values); `BossWaveEnemyGroup.minPlayerCount` values.
5. Whether arena prefabs are loaded before the level is chosen (so prefab edits reach the instance) or loaded on demand.
6. `UIGameHUD`: lengths of `playerHealthBarPrefabs`, `playerClientHealthBarPrefabs`; the `crowdMeter4P` layout; what `UIAgentHealthBar` +0x120 is.
7. `GameLevelLobbyExtras`: `weaponRackNetworkObjects.Length`, `shieldSpawnPositions.Length`.
8. `DifficultyConfig` live values: `playerCount1P..4P`, `crowdMaxSupport1P..4P` (remote config may have changed them from 1.0).
9. `GladiatorConsts` statics: +0xF4, +0xF8, +0xFC, +0x100 (expected 0.05, 0.05, 0.08, 0.15), `MaxEnemies`.
10. `ArenaCamera`: `zoomMin`, `zoomMax`, the framing transposer's distance and group framing settings.
11. Whether chains are created on every client or only on the host (decides where the connection edits must run).
12. With the scaling hooks in place: `PlayerCountLevelDifficultyMultiplier`, a normal enemy's and a big boss's `MaxHealth` at 4, 5, 6 players
    against the table in 3a; enemy count per level; frame time with a raised enemy cap.
13. A boss level and a level with each chain layout at 5 and 6 players: no exception in `Player.log`, all players spawned and chained as intended.

## 5. Risk ranking

1. Level never starts or players missing: spawn point arrays shorter than the player count, and `clientStates[4+]` in `NotifyStateRpc`.
   Certain to hit on the first fight. The spawn loop exception also leaves later clients out of the game-over dictionary.
2. Boss levels: `chainLayoutsPerPlayerCount[n-1]` throws during level generation. Certain on the first boss.
3. Difficulty: 5+ players get a solo-sized fight and a big boss with a third of the 4-player health. No error, but the mode is pointless without the hooks.
4. Chains: without the data edits every level is unchained (layout 0) and an error is logged each level. With the edits, the risk moves to
   layout quality: spawn positions further apart than the chain length, static anchors with too few attach points, Obi rope cost with more chains.
5. HUD health bars and weapon racks: exceptions in spawn handling for player 5+ and in the pre-fight lobby.
6. `EnemyManager.Update` throwing every frame when a player with index >= 4 has the hallucination injury: rare, but part of the enemy manager stops working for that level.
7. Balance drift: elite chance saturation, +8% enemy damage per extra player, the 15-enemy cap making fights long, crowd support totals.
8. Cosmetic or rare: contagious carrier ignored, crowd meter layout and camera framing in local co-op.
9. Desync: scaling and layout edits are computed per machine. A player without the mod, or with other settings, sees different enemy health
   and chains. All players need the same version and config.
