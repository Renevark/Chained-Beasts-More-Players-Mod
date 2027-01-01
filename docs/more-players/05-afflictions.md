# More players: afflictions, skills and buffs between players

Static audit of every `InjuryType` value and of the skills, purchases and tattoos that involve other players.
Sources: `decomp/src`, `decomp/rva_dump.txt`, `tools/imm4.py`, and a disassembly of a few
instructions and float constants read from `gh/GameAssembly.dll`.

Marks used below: **V** = read in the decompile or disassembly. **I** = inferred, not proven statically.
All addresses are RVAs. `file:line` is in `decomp/src`.

How the injuries were found: the virtual `HasInjury` is vtable slot `+0x488` (`Player.HasInjury` 775820, `Player.c:22968`),
plus `PlayerData.HasInjuryInData` (7AF570) and `PlayerManager.DoesLocalPlayerHaveInjury` (7D4760, `PlayerManager.c:1011`).
Every call with a constant argument was mapped to its function. Slot `+0x498` is `HasSkill`, `+0x4b8` and `+0x4c8` are
`HasPurchase` variants (do not read them as injuries: 1002, 1005, 1006 there are purchase ids).

## 1. Verdict

Almost every affliction already works for slots 4 and 5. Injuries are stored per `PlayerData` in a dictionary, and the
code that looks at other players walks `PlayerManager.players` (a list) or arrays sized by the player count. Four things
do not: enemy hallucinations (two arrays of four on `EnemyManager`, the host throws every frame), the contagious
injury (one array of four per player, carriers in slots 4-5 are ignored), organ donation at the surgeon (the recipient
is encoded as one of four enum values, a recipient in slot 4-5 gets nothing and the surgeon page throws), and the
healer card's focus array (already known). The camera affliction is not a second camera or a render texture. It adds
one other player to the local Cinemachine target group and shifts the weights, picks that player from a list of any
length, and needs no change. Sixteen enum values have no reader in the code at all.

## 2. Afflictions that involve other players or per-slot data

| Injury (value) | What it does | Code | Slots 4-5 as is | Fix |
| --- | --- | --- | --- | --- |
| HallucinateEnemies (17) | Spawns fake enemies for that player, up to 2 (3 at severity 3), on a timer | `EnemyManager.T_NextHallucinations` (+0x150) and `hallucinationCounts` (+0x158), both `new [4]` in `StartLevelRoutine.MoveNext` 6C7BC0 (`EnemyManager.c:981-986`), indexed by `PlayerIndex` in `EnemyManager.Update` 6A4F50 (`EnemyManager.c:4392-4470`). Owner test: `Enemy.HallucinationBelongsToPlayer` 681F30 compares `PlayerIndex` | **Breaks.** Index out of range in `EnemyManager.Update` every frame once a player in slot 4-5 has the injury (V) | Byte patch, two sites: `6C7C4F: BA 04 00 00 00` and `6C7C72: BA 04 00 00 00` (`mov edx, 4` before the array allocation), immediate bytes at 6C7C50 and 6C7C73, 4 -> 8. Nothing else in the path is sized |
| HallucinatePickups (18) | Fake weapons on the ground for that player | `PickupManager.activeHallucinationPickups` (+0xA8) and `T_lastPickupHallucination` (+0xD0) are `new [PlayerCount]` in `PickupManager.Init` 7A4480 (`PickupManager.c:52`, allocations at `:114-123`); used in `StartLevel` 7A7990 (`:292`) and `Update` 7A7EF0 (`:561`) | Works (V). Needs slots without gaps, like every array indexed by slot | None |
| Contagious (1008) | A carrier within range lends its injuries to nearby players | `Player.contagiousCarrierLastInRange = new float[4]` (+0x988) in `Player..ctor` 797FF0 (`Player.c:37591`); `GetContagiousCarriersInRange` 76F340 (`Player.c:23236`) skips a carrier when `PlayerIndex >= Length`; `ContagiousInjurySkulls` 764FE0 (`:23096`) | **Partly.** No exception. A carrier in slot 4-5 infects nobody; players in slots 4-5 still catch it from carriers in slots 0-3 (V) | Byte patch: `798851: BA 04 00 00 00`, immediate byte at 798852, 4 -> 8 |
| KidneyFailure (1103), Amputation_Kidney (10005), PuncturedLung (1302), Amputation_Lung (10006) | Another player can donate a kidney or lung at the surgeon | See 2.1 | **Breaks** when the recipient is in slot 4-5 (V for the missing effect, I for the exception) | Hook, see 2.1 |
| ColourBlindness (204), WontDrinkCertainPotions (1100), AlwaysDrinkPotion (1101) | Healer screen: greyscale, refused potion colours, forced pick | See 2.2 | Rules work (V). The potion card throws on its own four-entry array (known) | `UILobbyDoctorSelectionPage..ctor` 97EAB0: `97EB5D: BA 04 00 00 00`, immediate byte at 97EB5E, 4 -> 8 (same site as `02-hub-screens.md` 2.5) |
| CameraFocusOnAlly (215) | Online: the camera drifts towards one other player. Damage x1.1 while that player faces you | See section 3 | Works (V) | None |
| AttackTeammate (1000) | You swing at the nearest living ally in range, on a random timer | `Player.UpdateInjuryAttackTeammate` 78E520 (`Player.c:7871`), loop over `PlayerManager.players` | Works (V) | None |
| AlliesAttackYou (1002) | The nearest living ally is forced to attack towards you (`ForceAttackTowardRpc` 76D180) | `Player.UpdateInjuryAlliesAttackYou` 78DD70 (`Player.c:8080`), loop over `players` | Works (V) | None |
| SlowAwayFromAllies (1005) | Slower the further you are from the nearest ally | `Player.get_FinalMovementSpeed` 798E30 (`Player.c:3256-3330`), loop over `players` | Works (V) | None |
| EnfeebledWhenWatched (1006) | Weakened while any living ally faces you | `Player.UpdateInjuryEnfeebledWhenWatched` 78F200 (`Player.c:8712`), `IsFacedBy` 776260 | Works (V). More allies means it triggers more often (I) | None. Balance only |
| AlliesLookLikeEnemies (1007) | Severity 1: allies get the enemy health bar. Severity 2+: remote allies are hidden (model, shield, shadow, aim line, sounds, health bar) and `AttackTeammate` stops | `Player.get_IsHiddenFromLocalViewer` 79A120 (`Player.c:2790`), `RefreshAllyVisibility` 785970 (`:25721`), `PlayerManager.RefreshAllyVisuals` 7D59C0 (`PlayerManager.c:796`), `UIGameHUD.CreateAgentHealthBar` 93FF50 (`UIGameHUD.c:4028-4140`) | Works (V). With severity 1 the bar comes from the single enemy prefab (+0x40), so it even avoids the per-slot prefab array | None for the injury. The per-slot health bar arrays (+0x48, +0x50) are in `03-fights.md` 2.9 |
| DashAwayFromDashes (706) | When an ally ends a dash near you, you may dash away | `Player.OnDashComplete` 77CAF0 (`Player.c:14920-14970`) loops `players` and calls `AllyDashEndedNearbyRpc` 75DA30 (`:14978`) on each one in range that has the injury | Works (V) | None |
| ShorterChains (1004), ChainTripsTripYou (101) | Chain length scaled by the injury of either end; chain trips also trip you | `Chain.RecalculateRope` 7C4930 (`Chain.c:6560-6615`), `Chain.LateUpdate` 7C1600 (`Chain.c:1411-1454`); both read the two attached agents (+0x120, +0x128) | Works once the player is chained at all (V). Chain layouts are the open item in `03-fights.md` | None here |
| MustTrainMoreThanAllies (1106) | Cannot ready up at the trainer until you trained more than (severity 1: at least as much as) every other player | `UIGameLobbyTrainerRpc.UpdateMustTrainMoreThanAllies` 857110 (`UIGameLobbyTrainerRpc.c:8203`), loops `state.clientCount` over arrays sized by it | Works (V). Harder to satisfy with five other players (I) | None. Balance only |
| AutoPickMetaChoices (1107) | The game picks for you at trainer and shop | `UIGameLobbyTrainerRpc.HandleAutoPickMetaChoices` 8506A0 (`UIGameLobbyTrainerRpc.c:8304`, loops `state.clientCount`), `UIGameLobbyShopRpc.HandleAutoPickMetaChoices` 83C220 (`UIGameLobbyShopRpc.c:5139`, no literal 4 by `imm4.py`, body not read) | Works (V) | None |
| CantSeeStamAndHealth (1901) | Hides your own bars | `UIAgentHealthBar.GetCantSeeStamAndHealthLevel` 919380 (`UIAgentHealthBar.c:20`); at severity 1 `CreateAgentHealthBar` takes `playerClientHealthBarPrefabs[PlayerIndex]` (+0x50) | Same per-slot prefab array as every health bar | Covered by the health bar array fix |
| FuzzyHeadVision (211) | Spawned agents get a fuzzy head on your screen | `NetworkAgent.OnNetworkSpawn` 714AA0 (`NetworkAgent.c:7604`): the test sits in the spawn code shared by players and enemies and only asks whether a local player has the injury | Works (V) | None |
| Any injury, reveal screen | Player name label on the injury reveal | `UIReveal.SetPlayerName` A0CC20 (`UIReveal.c:11655`), `A0CD1B: cmp r14d, 3` | Name stays hidden for slots 4-5 | In `04-hud-results.md` |
| Injuries flagged `OnlyOncePerParty` (`OfferModifiers` 0x20) | Only one player in the party may hold it | `InjuryGenerator.GetRandomInjury` AF2CB0 (`InjuryGenerator.c:619-650`), loop over all `playerDatas` | Works (V). With six players the unique injuries run out sooner; an empty pool returns `None`, which `ApplyAddPlayerInjury` 7EF800 ignores (V) | None |

Availability by mode is also count-safe: `InjuryDef.get_IsAvailableInMode` 9F2A70 (`InjuryDef.c:18`) counts the players
and only tests for solo, exactly one and exactly two (`NotInSinglePlayer`, `NotInTwoPlayer`, `NotInLocalMultiplayer`).

### 2.1 Organ donation (new finding)

`SurgeryGenerator` was not read in the earlier reports.

- `SurgeryGenerator.GetSurgeries` 8C3C50 (`SurgeryGenerator.c:1`) runs on every machine inside
  `RunDataManager.GenerateOptionsForTrainingRoom` (call at `RunDataManager.c:6901`); the surgery list is not sent over the
  network, only option indices are. (V)
- For "Donate a kidney" (`SurgeryType` 141, `SurgeryGenerator.c:960-1100`) it looks at every other `PlayerData` and keeps
  the one with the worst kidney state (`Amputation_Kidney`, then `KidneyFailure`). The recipient is then written as a
  `SurgerySpecialEffect`: slot 0-3 becomes `DonateKidneyToP0..P3` (8..11). The test is a four-way switch,
  `8C6566-8C6575` (`cmp eax, 3` / `jne` at 8C6572). For slot 4 or 5 it jumps past the add, so the surgery is still
  offered, the donor still loses the kidney, and `specialEffects` stays empty. (V)
- "Donate a lung" (143) is the same code with `DonateLungToP0..P3` (12..15), switch at 8C6B46-8C6B55. (V)
- `RunDataManager.PerformSurgeryRpc` 801100 (`RunDataManager.c:15956`, effects at `:16236-16300`) maps 8..11 and 12..15
  back to `playerDatas[0..3]` and cures that player. No effect, no cure. (V)
- `StringManager.GetSurgeryDesc` 8BF750 (`StringManager.c:613`, donation text at `:1225-1330`) reads `specialEffects[0]`
  and then `playerDatas[index]` for the recipient's name and colour. With an empty list that is `List.get_Item(0)`,
  which throws. Callers: `UILobbySurgeonPlayerPage.Refresh` 996DC0 and `UIReveal.RevealSurgery` A02290. So the donor's
  surgeon page fails while it is being built. (I: the throw itself was not observed.)

The enum has no room for more recipients (16 is `GainManyRandomInjuries`), so this cannot be a byte patch.

Built: the "Full" row below, in `src/MorePlayers/Organs.cs`. The description is not rebuilt by the mod; for the length
of `GetSurgeryDesc` the game reads a copy of the player list in which the recipient stands in a stock slot, so the game
writes its own line.

| Step | Fix | Effect |
| --- | --- | --- |
| Minimum | Postfix on `SurgeryGenerator.GetSurgeries`: remove surgeries of type 141 or 143 whose `specialEffects` is empty. Runs the same on every peer, so the option indices stay in step | No exception. Players in slots 4-5 cannot receive an organ |
| Full | Same postfix writes a mod value instead (for example 100 + slot for a kidney, 200 + slot for a lung). Postfix on `PerformSurgeryRpc` (Execute stage only) applies the game's own three-way cure to `playerDatas[slot]`: remove 10005, else remove 1103, else add skill 2001 (lung: 10006, 1302, 2004). Prefix on `GetSurgeryDesc` builds the donation line for the mod values | Donation to any slot |

### 2.2 Healer: colour blindness and potion allergy

- The allergy is to the **potion's** colour, not a player's. `Potion.GetPotionColour` B58490 returns the colour of the
  potion model (`eColour`: Green 0, Blue 1, Red 2, Orange 3, Pink 4, Yellow 5). `WontDrinkCertainPotions` severity 1
  refuses Green, severity 2+ refuses Green and Red. (V)
- A colour-blind player is never allergic: `IsAllergicToPotion` 829E90 (`UIGameLobbyDoctorRpc.c:4237`) returns false as
  soon as `ColourBlindness` is present. (V)
- That function has no callers; the same test is inlined in `HandleSubmitRpc` 8288B0 (`:4038-4041`, refuses the pick) and
  `HandleAutoPick` 826380 (`:7784`, colour test at `:8073`). A hook on `IsAllergicToPotion` alone changes nothing. (V)
- `HandleAutoPick` (`AlwaysDrinkPotion`) walks `state.clientCount` players in random order and writes into state arrays
  sized by `clientCount`. Severity 1 is a 50% chance; severity also changes which potion is chosen (not read in full). No four. (V)
- `InjuryGenerator.GeneratePotions` AEFD90 counts the players with 1100 or 1101 over **all** `playerDatas` (not over its
  `playerCount` argument) and recolours unsafe potions until there is one safe potion per such player
  (`InjuryGenerator.c:1528-1596`). So the planned clamp of the argument to 4 does not break this guarantee; the extra
  potions the mod adds for players 5-6 are not recoloured, but water is always safe. (V)
- Colour blindness itself is the full-screen greyscale pass, 0.66 at severity 1 and 1.0 above
  (`ColourBlindness.Apply` AEA5F0). Vision effects are applied only for players this machine owns
  (`RenderEffectManager.EnablePlayerEffects` AF6AA0, `EnableInjuryEffects` AF6600). In local co-op every player owns
  the screen, so one colour-blind player greys it for all; that is today's behaviour and does not depend on the count. (V)
- Per-slot data on the card: `focusedPlayerIndices = new bool[4]` (+0x258, patch site in the table) and the prefab list
  `playerIndicatorsFocus` (+0x80, `List<UIPlayerColourise>`), whose length has to be read live.

## 3. The camera affliction: CameraFocusOnAlly (215)

The game's internal name is infatuation (`GameLevel.infatuationTargetAdded` +0x1E5, `infatuationTargetIndex` +0x1E8,
surgery `CureInfatuation` 125).

**What it is.** There is no second camera, no render texture and no blend between two views. Each machine has one
`ArenaCamera` with a `CinemachineTargetGroup` that normally holds only the local players (`03-fights.md` 2.4). The
injury adds one remote player to that group and moves weight from you to them, so your own camera frames a point
between the two of you, or almost on them. (V)

**Where.** `GameLevel.OnAllPlayersSpawned` 6BD270 (`GameLevel.c:6602`, injury part `:6690-6820`).

| Step | Detail |
| --- | --- |
| Who is checked | `PlayerManager.localPlayers[0]` only. `HasInjury(215)` must be 1 or more |
| Candidates | `PlayerManager.players.Where(p => !p.IsOwner).ToList()` (lambda 6DFB20, `GameLevel.c:105`; +0x39 is `NetworkBehaviour.IsOwner`). Empty list: nothing happens |
| Pick | `RandomUtils.SetSeed(MixSeed({ runSeed, PlayerIndex }))`, then `Range(0, candidates.Count)`. The level is not in the seed, so it is the same ally for the whole run while the player list is unchanged |
| Your weight | `targetGroup.m_Targets[FindMember(you)].weight` = 0.66 / 0.33 / 0.10 for severity 1 / 2 / 3 |
| Ally weight | `targetGroup.AddMember(ally, weight, radius 1)` with weight 0.33 / 0.66 / 0.90 |
| Zoom | On the `CinemachineFramingTransposer`: `m_MaximumDistance = m_MinimumDistance` (+0x98 = +0x94). The camera no longer pulls back to fit both of you |
| Bookkeeping | `infatuationTargetIndex = FindMember(ally)`, `infatuationTargetAdded = true` |

All values V: weights are the constants 183CDFE60, 183CDFEA0, 183CDFCC4 and the immediates in the function; the
`cmp eax, 3` at 6BD77F is the severity test, not a player count.

**Related code.**

- Suppression (the "ignore injuries" effects): `GameLevel.OnPlayerStartInjurySuppression` 6C02A0 (`GameLevel.c:6831`)
  sets the ally's weight to 0; `OnPlayerEndInjurySuppression` 6BFA30 (`:6915`) puts 0.33 / 0.66 / 0.90 back. Both only
  act when `GameManager.currentGameMode == Online` (2) and the player is owned locally. (V)
- Marker for yourself: `UIGameHUD.RefreshOffscreenPlayerMarkers` 941D80 (`UIGameHUD.c:2618`, also inlined in
  `UIGameHUD.Update`) creates one `UIOffscreenPlayerMarker` per locally owned player with the injury, in Online mode
  only, in a dictionary keyed by network object id. `UIOffscreenPlayerMarker.LateUpdate` 9D21F0 shows it while your own
  beast is outside the viewport. Colour comes from `PlayerData.PlayerColor`. (V)
- Damage: `Player.ModifyAttackDamage` 776D50 (`Player.c:26251`, call at 77822D) multiplies damage by 1.1 while the ally
  is alive and `IsFacedBy(ally, 8.0, 20.0)`. The ally here comes from `Player.GetCameraFocusAlly` 76D8B0
  (`Player.c:8883`), cached in `cameraFocusAlly` (+0x738): same seed, but the candidates are all players other than
  yourself (lambda 78C970). (V)
- `GameLevel.OnExecution` 6BDF30 (`GameLevel.c:7645`) skips the execution zoom for a player with 215 or
  `CameraZoomedIn` (220). (V)

**Local co-op versus online.**

| Mode | Behaviour |
| --- | --- |
| Online, one player per machine | As described. Only your camera changes; nobody else sees it |
| Local co-op | Every player is owned by the one machine, so the candidate list is empty and the camera part does nothing. The marker and the suppression handlers are Online only. The 1.1 damage bonus still works. Whether the injury is offered at all in local co-op is data (`InjuryDef.offerModifiers`), not code |
| Solo | No other player: no camera change, no bonus |

**With 5 or 6 players.** Nothing breaks. The candidate list and `Range` take any length, the target group is a list,
and no slot number is compared or used as an array index. The pick spreads over four or five allies instead of three.
Two things to know, both true at four players as well:

- The camera ally (remote players) and the damage ally (everyone but you) are two separate picks from two lists. They
  are the same player only while the lists are equal and in the same order, which holds with one player per machine.
  Two local players on one online machine would make them differ. (I)
- The pick depends on the order of `PlayerManager.players` on the owner's machine. Both picks are made there, so they
  agree with each other; no other machine needs the result. (V)

## 4. Owner-only afflictions: nothing needed

Each of these reads the owning player's own data, input, weapon, stamina or screen. No other player, no slot index.
(V for every value with a reader; the list of functions per value is reproducible with the method at the top.)

| Group | Values |
| --- | --- |
| Movement | WalkWithALimp 0, CantWalkStraight 1, RunOutOfBreath 2, TripWhenMoving 3, TakeDamageWhenMoving 5, TinyDash 13, InvoluntaryDash 16, CantStopMoving 100, MovementInputDelay 103, WeaponsSlowOverTime 104, SlowerWhileBlocking 803 |
| Damage over time | TakeDamageOverTime 7, TakeDamageAfterNotAttacking 507 |
| Controls | MessWithControls 8: swaps your own attack, dash and throw actions (`Player.BindInputs` 75F790, `get_AttackDown`, `get_ThrowDown`). No other player's input is involved |
| Throwing | TinyThrows 9, SlightlyOffThrows 10, InconsistentThrows 11, NoAimUI 600, TakeDamageOnThrow 601, ThrowMissesBreakWeapon 603 |
| Picking up | CantPickUpHeavy 15, SlowPickup 900, DropOnPickup 901, StaminaLostOnPickup 902, PickupWeaponsWalkedOver 903, CantSeeFarAwayPickups 221 |
| Vision (full-screen pass or local camera) | LeftEyeDamage 200, BloodyVision 202, BlurredVision 203, ColourBlindness 204 (fight side), TrippyVision 205, ArenaWarpVision 206, DoubleVision 207, BlackSpotsVision 208, WarpedVision 209, BlackOutVision 210, FarsightedVision 212, NearsightedVision 213, Glare 214, BlackRightSideVision 216, CantSeeChains 217, ConeOfVision 218, CameraZoomedIn 220, RageVisionEffect 1400 |
| Health | LessHealth 400, CantHealAboveX 401, TakeMoreDamagePerSkull 1702 |
| Attacking | DropWeaponOnShieldHit 500, TakeDamageOnAttack 502, TripChanceOnDamageAction 503, DropWeaponChanceOnDamageAction 504, DropWeaponOnMiss 506, WeakerAttack 508, SpecialAttacksDrainStamina 509, AttacksTakeMoreStamina 510, BackstabsWeaken 511, AttackEnemy 1001 (targets an enemy), WeaponsGetDurability 1003, CritsDrainStam 1600 |
| Dash and block | DropShieldOnRoll 700, TakeDamageOnDash 701, TripChanceOnDefensiveAction 702, DropWeaponChanceOnDefensiveAction 703, InaccurateDashes 704, DashUsesMoreStamina 705, OnShieldBreakStunned 800, TakeDamageOnBlock 801 |
| Stamina, rage, haste | PuncturedLung 1302 (fight side), MaxStamina 1303, DropWeaponAndPunchOnRage 1401, TripOnHasteEnd 1500 |
| Crowd | CatchFireWhenWild 1200, CrowdAlwaysThrowsRocks 1201: read from that player's own `PlayerCrowdData` |
| Hub | StartTrainingWithPips 1102, KidneyFailure 1103 (potion heal amount), CantSeeTrainingStrain 1104, TrainingGreaterRandomness 1105, EnfeebledForDay 1108, GamblingProblem 1109 |
| HUD | CantSeeEnemyHealth 1903 |
| Amputations | Leg 10000, Arm 10001, Eye 10002, Brain 10003, Behavioural 10004: model and stats of the owner (kidney and lung are in 2.1) |

Vision effects in local co-op are shared by everyone on the screen; the count does not change that.

**No reader found in the code.** These values exist in the enum but nothing tests them, so they are cut or not yet
built: SlowRecovery 105, AlliesDisappear 201, FoggyVision 219, DamageDownIfCrowdNotWild 1202, DamageDownIfCrowdWild 1203,
ForcedDodgeOnFullStamina 1300, TripOnNoStamina 1301, AttackNearestDuringRage 1402, RunAtNearestEnemyDuringRage 1403,
TakeDamageOnMaxStamDuringHaste 1501, LessDamagePerSkull 1700, StamReducedPerInjury 1701, MoreAggroTakeMoreDamage 1800,
LessAggroDealLessDamage 1801, CantRememberSkills 1900, CantSeeMissions 1902, and every `EmptySlot*`. The negative
values (-30, -20, -10, -1) are placeholders for "random injury" and "none".

## 5. Skills, purchases and tattoos that reference other players

All of these walk `PlayerManager.players`, use `PlayerManager.GetRandomAlly` 7D4AF0 (builds a list), or read the two
ends of a chain. None compares a slot number or indexes a four-entry array. (V unless marked)

| Item | Code | Slots 4-5 |
| --- | --- | --- |
| RageTeammate (skill 101), HasteTeammate (10019), purchase OnRageRageRandomAlly (2400) | `Player.ApplyRage` 75EB90, `ApplyHaste` 75E580, both through `GetRandomAlly` | Works |
| StayCloseBuff (1004), NearbyAlliesDealMoreDamage (4023, also the reward for donating an organ) | `Player.ModifyAttackDamage` 776D50 (`Player.c:26148-26215`), `UpdateDamageBoostPopups` 78D8A0 | Works. More allies in range more often (I) |
| DamageUpWhenLeastSkulls (4033) | `Player.HasStrictlyLowestSkullCount` 775BE0 | Works. Harder to be strictly lowest of six (I) |
| OnAllyKillForceCrit (45), OnAllyCrowdWildHaste (123) | `Player.OnBattleEventActor` 7793C0, `Player.Update` 7922D0 | Works |
| FriendlyFireGivesHasteAndRage (124), LessFriendlyFire (1003), purchases ReducedFriendlyFire / NoFriendlyFire, tattoo FriendlyFireReduction | `Player.DamageEventDamageMultipliers` 765320 | Works |
| AttackingEnemyTargettingAllyStuns (4031) | `Enemy.OnDirectionalHitTaken` 686620 | Works |
| ReviveAllies (4040) | `Player.OnGrappleThrowLanded` 77E3F0 | Works |
| DamageUpIfCrowdFavourite (341), purchase CrowdThrowsClubsToFavourite (1003) | `PlayerData.isCrowdFavourite` (+0x18), `PlayerCrowdData.UpdateCrowd` BA9A80 | Works. One favourite among more players (I) |
| Beast_Stag_Lv3 (17) | `Chain.RecalculateRope` 7C4930, per chain end | Works once chained |
| Party purchases (GroupMaxStamina, GroupMoreDamage, GroupCrit, cures for all players) and injury suppression skills | One shared list on `RunDataManager`; see `02-hub-screens.md` 3.g | Works |

Not read: missions that name a player (`MissionType.PlayerXIsCrowdFavourite`), Twitch poll injury options
(`InjuryGenerator.GenerateTwitchPollOptionsForPlayer` AF2470), boss scripts.

### Literals that must not be patched

Found by `tools/imm4.py` in the functions above; none is a player count.

| Site | What it is |
| --- | --- |
| `EnemyManager.Update` 6A68B4, 6A69E9 (`cmp eax, 3`) | Hallucination severity 3 |
| `EnemyManager.SpawnHallucination` 69F8FD, 69FAEA (`cmp [rax+0x2c], 4`) | A field of the enemy definition |
| `GameLevel` 6BD77F, 6BFAC0 (`cmp eax, 3`) | Camera injury severity 3 |
| `RunDataManager.ApplyAddPlayerInjury` 7EF892 (`new [4]`) | Four arguments for a log line |
| `SurgeryGenerator.GetSurgeries` call argument 4 (`RunDataManager.c:6901`) | Surgery options per player |
| `SurgeryGenerator` 8C6572, 8C6B52 (`cmp eax, 3`) | The donation switch; a larger bound would write a wrong effect |
| `InjuryGenerator.GeneratePotions` AF1B9E (`cmp [rax+0x24], 4`), `GetRandomInjury` AF398B / AF3990 | Offer type and body part |

## 6. Live checks

Run with six virtual players in local co-op; results are in the project changelog (not in this repository) ("Afflictions across six players").
Done: 1 (offer flags), 3, 5 (with the hooks in place), 6, 7, 9. Item 4 cannot be run: `Contagious` is `ReadyToTest`
and not available in this build. Items 2 and 8 need an online session. Item 2's `GivePlayerForceInjuryType` goes
through `PlayerData.AddInjury` (7AD010), which refuses an injury not offered in the current mode;
`MorePlayers.AfflictAid.Give` clears the offer flags for the call.

1. Dump `GameLibrary.AllInjuries` (each `InjuryDef`: `releaseStatus` +0x1C, `offerModifiers` +0x20, `maxLevel` +0x28).
   Confirms which of the "no reader" values are unreleased, which injuries are `OnlyOncePerParty`, and whether 215 is
   excluded from local co-op.
2. Camera injury online with 5-6 players (needs a second machine or account): the camera moves towards one remote
   player, the marker appears when your beast leaves the screen, and the damage bonus uses the same player.
   `SROptions` has `ForceInjuryPlayerIndex`, `ForceInjuryType` and `GivePlayerForceInjuryType` (8A4F90) with no clamp on
   the index, which should give any slot any injury in the dev instance (not tried).
3. HallucinateEnemies on the player in slot 4: before the patch, the exception in `Player.log`; after it, fake enemies
   appear only for that player and `EnemyManager.Update` keeps running.
4. Contagious on a carrier in slot 4 or 5 after the patch: players in range show the carrier's injuries.
5. Donation: give slot 4 `Amputation_Kidney`, open the surgeon as another player. Expect the exception from
   `GetSurgeryDesc` on the donor's page without the hook; record what the screen does (missing page or stuck).
6. Healer with 5-6 players: length of `UILobbyDoctorSelectionPage.playerIndicatorsFocus`; a refused potion and an
   auto-picked potion for a player in slot 4-5.
7. `PickupManager.Init`: confirm it runs after all players exist, so the two hallucination arrays have one entry per
   player (they are sized by the player count at that moment).
8. Order of `PlayerManager.players` on host and client, to know whether the camera ally and the damage ally can differ.
9. Trainer with `MustTrainMoreThanAllies` and six players: that the ready gate can still be met.
