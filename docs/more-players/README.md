# More players: research

Goal: raise the player limit from 4 to N (6 as the first target, 8 as the ceiling), online and local.
Nothing here is built yet. This file is the overview; the numbered files hold every site with its address.

| File | Covers |
| --- | --- |
| `01-session-lobby-save.md` | Connection gates, pre-game lobby, colours, save compatibility, mod handshake |
| `02-hub-screens.md` | Healer, trainer, surgeon, merchant, owner, weapon racks, bottom info bar |
| `03-fights.md` | Difficulty scaling, chains, spawn points, camera, crowd, downed rules |
| `04-hud-results.md` | Fight HUD, result screens, end-of-run podium, history codex, pause |
| `05-afflictions.md` | Every injury, skill and purchase that involves another player, the camera injury, organ donation |
| `06-online.md` | Online join path, handshake tag design, wire sizes with six players, what the mod needs before online play |
| `literal4-scan.txt` | Count of four-entry array allocations per type, from the machine code |
| `live/` | Measurements from a four-player test session: screen rectangles, array lengths, chain data, screenshots |

Sources: the full decompile (`decomp/src`), a machine-code scan (`tools/imm4.py`), and a four-player local session in the
dev instance. Findings marked "measured" were read from the running game; the rest is from the decompile.

## 1. Verdict

It can be done, and 6 players is a realistic first target. The work is wide rather than deep.

- The limit is not a setting. `MAX_PLAYERS` is a compile-time constant, so the number 4 is copied into the machine code:
  about 125 four-entry array allocations and about 100 loops or compares, 57 of the allocations in the pre-game lobby alone.
- Nothing corrupts memory at player 5. Arrays are bounds-checked, so the failures are exceptions, players that are ignored,
  or players that are not drawn.
- The core is already dynamic: slot assignment, the player lists, input devices, run data and checkpoints grow with the
  player count. Every between-round screen sends state sized by the number of players.
- Most rules scale by themselves: shared XP, training options, money, ready gates, shop passives, revive, game over.
- What does not: the pre-game lobby, two network serialisers, a handful of balance tables that stop at four, chain data
  that names players 0-3, and every screen laid out for four columns.
- Online needs every player to run the mod. The wire format changes, so mixed lobbies must be refused (section 6).

## 2. How the four gets changed

Three mechanisms cover everything found.

| Mechanism | Used for | Notes |
| --- | --- | --- |
| Byte patch table | Literals inside game code: array sizes, loop bounds, `index > 3` guards | Each site is one byte (`mov edx, 4`, `cmp reg, 4`). Verified on samples with `tools/imm4.py`. Table of address, expected bytes, new byte; all or nothing, like More Colors. Capacity fixed at 8 so arrays never need regrowing |
| Grow at runtime | Arrays and lists stored on prefabs and scene objects | Clone the last entry up to N. Covers cursors, indicators, health bar prefabs, spawn points, chain data, potion placements |
| Harmony hooks | Values passed as arguments, balance getters, places where logic must change | Steam lobby size, colour assignment, potion count, difficulty curve, chain layouts, layout scaling |

Colours and players are both the number 4 in the code. Each site has to be classified before it is patched: a colour
site stays under More Colors, a player site goes in the table.

A game update moves every address. The table needs a regeneration script that finds each site again from its function
and instruction pattern, and the mod must switch itself off when verification fails.

## 3. Your questions

| Topic | How it works today | What 5+ players need |
| --- | --- | --- |
| Afflictions and buffs bar | One page per player, created in code under one horizontal layout. Measured: page 600 wide on a 2560 canvas, four fill the row | Layout only. Scale the row by 4/N, or two rows from 7 players (section 5) |
| Potions between rounds | Count comes from a table: 3, 4, 5, 5 afflictions for 1-4 players, plus shared water. Above 4 the function throws and takes the day's shop, weapon and skill rolls with it | Clamp the argument, then add potions so there are N+1. Measured: the bench has 7 potion stands, so 6 players need one more stand or a second row |
| Strength training | XP is one shared pool. Level threshold is 5 x players, options are players + 1. Extra players contribute like anyone else | Rules need nothing. The room has one layout per player count (measured: 1P-4P) and the screen has four columns: add layouts for 5-8 and fit the columns |
| Surgery | One page per player in a horizontal layout, beasts lined up behind at a fixed step with a fixed camera. Measured: page 500 x 770, four pages span 5-95% of the width | Cursors cloned, a set piece for 5+, and the fit (section 5) |
| Choices and beasts shown on each screen | Models and pages are created per player. Cursors and ready indicators are fixed lists of four on each screen (measured on every screen) | Clone cursors and indicators to N. One helper covers all screens |
| Enemy count and health | Health +5% and damage +8% per extra player continue by themselves. The level budget and big boss health come from a table that falls back to the solo value at 5+ (0.99 against 3.17 at four) | Extend the curve with hooks on three getters. Proposed: budget multiplier 3.81 / 4.39 / 4.89 / 5.30 for 5 / 6 / 7 / 8 players, as config values |
| Chains | Data on each arena: 26 layouts per arena (measured), each with a four-entry "valid for 1-4 players" list and connection lists that name players 0-3. At 5+ no layout qualifies and extra players are never chained | Edit the data in memory: grow the valid list and append connections. No new assets (section 4) |
| Weapons in the preparation room | Racks wanted = max(2, players), with four rack objects and four slots (measured). The host throws at the fifth rack | Clamp to four racks, then spawn the extra weapons as loose pickups from the host. Racks are network objects placed in the scene, so cloning them is the hard way |
| Shop passives | Stored once for the party; every check reads that one list. Instant effects loop over all players | Nothing |

## 4. Fights

**Scaling.** Proposed curve, continuing the game's own falling steps. All values would be config entries.

| Players | Budget multiplier | Budget per player | Health multiplier | Big boss health against four players |
| --- | --- | --- | --- | --- |
| 4 (game) | 3.17 | 0.79 | 1.15 | 1.00 |
| 5 | 3.81 | 0.76 | 1.20 | 1.26 |
| 6 | 4.39 | 0.73 | 1.25 | 1.51 |
| 7 | 4.89 | 0.70 | 1.30 | 1.75 |
| 8 | 5.30 | 0.66 | 1.35 | 1.97 |

Also at 5+: crowd support and the wave speed-up while players are down use solo values (hook both), elite chance
saturates at 8 players, and at most 15 enemies are alive at once (measured: `MaxEnemies = 15`), which caps how much a
bigger budget is felt. Raising that cap is a performance question to test, not a rule to assume.

Scaling is computed on every machine from the player count, so all players need the same settings.

**Chains.** Measured on one arena (`live/chain-layouts-A1_Empty.txt`, `live/chain-connections-A1_Empty.txt`); the same 26
layouts repeat on all 78 arenas.

| What you described | Game layout | For 6 players |
| --- | --- | --- |
| No chains | Unchained, CutChains | Works once the valid list is grown |
| All chained | ChainedInSnake, ChainedInLoop, ChainedInStar | Snake: append links 3-4, 4-5. Loop is built in code and already takes any count. Star: add the new players to its one shared anchor |
| 2 and 2 | ChainedIn2s | Append pair 4-5: gives 2 and 2 and 2. With an odd count the last player is loose, as today |
| 3s | ChainedIn3sWithOthersLoose | Append 3-4 and 4-5: gives 3 and 3 |
| Balls, capstan, centre post | BallAndChain, ChainedToCapstan, ChainedToCenter and others | One entry per player today; add entries for the new players. Attach points on the centre objects need checking in play |

New groupings (4 and 2, 4 and 4) need no new prefab: a layout can be given a different connection list per player count.
Boss levels pick a layout from a four-entry table per boss (measured: Rhino, Rome spear and Siege use 0 1 2 3; Goliath
all 0; Senate all 21); entries for 5+ copy the four-player one.

Every arena has exactly four player spawn points (measured on 79 arenas). The level does not start without one per
player, so spawn points are padded first, with chained partners placed next to each other.

**Not affected:** camera targets, game over, revive, missions, pickups and AI attack slots use lists sized by the player
count. The camera zoom range is 50-75 (measured); whether eight players fit at 75 has to be seen.

The per-player crowd meters at the bottom of the fight screen are a local co-op layout only. Online shows one bar, so
that strip matters only with five or more players on one machine. Built: above four the row is widened and the gap
tightened, so five and six stay centred and on screen.

### Afflictions between players

Full audit: `05-afflictions.md`. Injuries live in a dictionary per `PlayerData`, and the code that involves other players
walks `PlayerManager.players`, so most of them already cover slots 4 and 5.

| Affliction | Slots 4-5 as is | Fix |
| --- | --- | --- |
| Camera injury (`CameraFocusOnAlly`, 215) | Works. Online only: it adds one other player to your own camera target group (weights 0.66/0.33/0.10 for you, 0.33/0.66/0.90 for them) and picks that player from a list of any length | None |
| Enemy hallucinations (17) | Two arrays of four on `EnemyManager`; the host throws every frame | Two byte sites |
| Contagious (1008) | One `float[4]` per player; carriers in slots 4-5 infect nobody | One byte site |
| Organ donation at the surgeon | Recipient is one of four enum values. A recipient in slot 4-5 is not cured, the donor still loses the organ, and the donor's surgeon page should throw | Harmony hooks in `Organs.cs` (no room in the enum); kidney to player 6 and lung to player 5 checked live |
| Healer potion allergy and colour blindness | Rules work; the potion card's focus array is the known size-4 site | One byte site |
| Injury reveal name label | Hidden for slots 4-5 | One byte site |
| Attack teammate, allies attack you, slow away from allies, enfeebled when watched, allies look like enemies, dash away, chain injuries, must train more than allies, auto pick | Work | None |

## 5. Screens: measurements and layout ideas

All numbers are on the game's 2560 x 1440 canvas, from the four-player session.

| Screen | Per-player element | Size | Four players use |
| --- | --- | --- | --- |
| Pre-game lobby | Gate page, fixed position | 520 wide, 625 apart | 2.5-95.6% of the width |
| Bottom info bar | Page in a horizontal layout | 600 x 100 | 0.8-99.2% |
| Healer | Potion card over a 3D stand | 367 x 406, 407 apart | 6 cards, 7.9-101.6% |
| Trainer | Affliction column / train buttons | 625 / 500 wide | 1.8-99.4% |
| Surgeon | Scroll and choice list | 500 x 770, 600 apart | 5.1-94.9% |
| Merchant | Item card, already two rows of four | 368 x 406 | Does not grow with players |
| Owner offer | Cursor row under the buttons | 72 apart | Room for eight |

One rule works for every screen and is cheap: **scale the per-player row by 4/N**. At 6 players that is 0.67, which
stays readable at 1080p. At 8 it is 0.5, which does not for text-heavy pages. So the proposals split at 6.

| Screen | 5-6 players | 7-8 players |
| --- | --- | --- |
| Bottom info bar | One row at 4/N. It frees height, since the bar shrinks with it | Two rows of four at 0.75. Costs about 50 px of height above the bar |
| Healer | N+1 potions plus water is 8 cards: use the merchant's two-row shelf arrangement, which the game already has with the same stand props. Players along the bottom at tighter spacing | Same, two rows of five |
| Trainer | Columns at 4/N. The XP bar holds 30 segments instead of 20 with no change in width | Compact columns: icon, name and the train buttons; description shown for the focused column only |
| Surgeon | Pages at 4/N, beasts behind at the same ratio | Online: your own page full size in the centre, the others as small tiles showing beast and chosen surgery. Local: 4/N and accept small text |
| Pre-game lobby | Built: six cells in one row, camera widened, pages at 0.77 with the name tag over the head, slots 5 and 6 in doorways cut from the arch mesh | Two tiers of four cells, or a wider room; needs a look at the scene |
| Results, final stats | Built: pages keep their size, gap 150 to 30, row at 0.957 for six | Page through players |
| End-of-run podium | Built: two of the game's statue sets side by side (3 + 3, 3 + 2), camera moved back; chosen over 4 + 2 and the stepped candidates | None |

Answers to the three layout questions:

- **Surgery, pull the screen back?** Partly. The 3D line-up can be pulled back or scaled, but the pages are flat UI and
  the page is limited by its height, not its width, so a second row gains almost nothing. Scaling works to 6. For 8 the
  better idea is "your page large, others small", which fits online play where each player only has to read their own.
- **Training, add to the background or scale?** Both, by player count. To 6: scale the columns and tighten the row of
  dummies. For 7-8: a second, staggered row of dummies behind the first, with compact columns in front.
- **Everything else:** scale to 6, restructure for 8. That is the main reason to ship 6 first.

## 6. Online, saves and the pre-game lobby

**Gates a fifth player meets, in order:** Steam lobby size (4), connection approval (refuses at 4), the session's
four-entry arrays, the lobby's four-entry state arrays and colour assignment, and the start check (refuses above 4).
Local co-op skips the first two and is stopped by the "add local player" check instead.

**Colours:** every player needs their own, so more players than four requires more colours. More Colors already
provides them; colour assignment needs a replacement that hands out any free colour.

**Mixed lobbies:** the two patched serialisers send 8 entries where the stock game reads 4, so a modded and an unmodded
game must never connect. The game already compares a build tag in three places before it lets a client in; adding a mod
tag there makes the stock code refuse on both sides with its own message.

**Saves:** an unmodded game loads a save with a 5+ player checkpoint, then throws when it opens that mode's lobby, and
the history page throws on a run with more than four beasts. The mod has to keep both out of the stock save: the stock
fields hold at most four, the rest goes in a side file and is put back on load. Same hooks More Colors uses.

**Pre-game lobby:** the largest single piece. Four cells, four pages, 57 array sizes, and restore-checkpoint code with
four hard-coded name variables.

## 7. Order of work

1. **Local proof with a fifth player.** Patch the minimum (add-local-player check, session and lobby arrays, start
   check), let colour assignment use More Colors, and add a fifth virtual player in the dev instance. No Steam, no second
   account. This shows whether the patch-table approach holds before anything else is built.
2. **Reach a fight.** Lobby cell and page for player 5-6, spawn points, health bar prefabs, marker layouts, scene state
   array. Goal: six players standing in an arena.
3. **Make the run playable.** Potions, weapon racks, trainer layouts, cursors and indicators on every screen, chain
   data, boss tables. Goal: a full run with six local players and no exception.
4. **Balance.** Difficulty curve, crowd values, chain choices, as config entries.
5. **Layouts.** The 4/N scaling per screen, then the two-row healer.
6. **Online.** Steam lobby size, approval, handshake tag, save guard: researched and designed in `06-online.md`, not
   built. Testable here with the loopback pair (`tools/dev/pair.sh`); Steam lobbies need a second account.
7. **Results and podium, then 7-8 players.**

## 8. Test rig

The dev instance can now hold four players with no controllers attached: enter local co-op
(`invoke UIMainMenu NavigateTo True 0 1 True`) and call `invoke SROptions AddTestRunEndLocalPlayers 4`. The game's own
debug option creates virtual gamepads and adds them as players. It has no limit of its own; the limit of four is in the
"add local player" check, which is the first byte to patch. `find`, `dump` and `rects` in the harness read lists, fields
and screen rectangles from the running game.

## 9. Not known yet

- Whether Steam and the relay accept a lobby above four members, and message size limits for the larger state. Needs a
  second account.
- Whether eight players fit in the fight camera, and frame time with more enemies.
- The 3D rooms (lobby cells, trainer, surgeon line-up) were measured as UI rectangles only; camera and prop positions
  for 5+ need a pass in the running game.
- Kick, Twitch polls and host migration were not read. The boss scripts were (project changelog, not in this repository): no per-player limits.
- Dense slots: several arrays are sized by player count but indexed by slot, so a gap after a disconnect would throw.
  True at four players too; the lobby work must keep slots without gaps.

## 10. Live state

Local co-op, dev instance, six virtual players. History is in the project changelog (not in this repository).

Works without exceptions:
- Lobby: six join, pick colours and ready; four players with the mod match stock.
- Run start, first room (six beasts with markers, bars and tooltips), first fight.
- Bottom player bar: pages show five slots per row (`Layout/PlayerBarSlots`, stock seven) and scroll the rest, which
  puts six pages in one row at 0.82; four slots gives 0.92.
- A whole night, driven by script (`tools/dev/night.sh 6`): healer, trainer, level-up, mission offer.
  - Healer: seven potions and water (players + 1), cards at 0.83, every player picks and drinks.
  - Trainer: six cards and six TRAIN pages in one row (0.85 and 0.83), thirty experience segments at 0.76, all train,
    level-up row at 0.93 with one skill each.
  - Mission offer: opens, six cursors.
- Shop (`screen.sh 6 SHOP`): eight items as in stock, six cursors, buy, ready, leave.
- Surgeon (`screen.sh 6 SURGEON`): six pages at 0.79 with a small gap, six models, every player picks, the operation plays.

- Chain layouts (`Chains.cs`): five and six players may get whatever three or four may. Six: snake of six, 3 + 3,
  2 + 2 + 2, loop, star, capstan, centre post and the ball layouts. Five: snake of five, 3 + 2, 2 + 2 + 1, and the ball
  layouts. Each forced with `tools/dev/fight.sh <players> <ChainLayout>` and checked by counting every player's chains.
  On the capstan and the ring (four tie points) the two extra chains go to opposite arms.
- Four players with the mod on: chained fights and the night screens are the stock ones. Five-player night fits.
- Six layouts for exactly six players (`Chains.Extras`): snake of four and a pair, two triangles, an H, 3 + 2 + 1, two
  rings of three, and a ring of three players each dragging a partner. They are copies of stock layouts appended to
  each arena's list, picked by the game's own weights (1 each, about 10% of six-player levels together).
- The chain hooks were audited twice by an independent agent; findings and fixes are in the project changelog (not in this repository).
- Crowd result pages after a fight: six pages at 4/6.

Wrong or missing:
- Shop stock is eight items whatever the player count; whether six players need more is a balance question.
- Lobby polish: name tags over the heads, slots 5 and 6 out of the walls.
- The screens were driven through their RPCs by script. Real controller input for players 5 and 6 is untested.
- Player 5's button glyphs show the global device (slot 4 is `eInputSource.GLOBAL`).

Afflictions across six: fight, healer, trainer and surgeon checked in local co-op with injuries on players 5 and 6
(project changelog, not in this repository). Boss fights, the surgeon after a boss, win and loss endings, podium and final stats checked with six
(project changelog, not in this repository); enemy budget and big boss health are extended to five and six (`Balance.cs`, `[Balance]` config).
Not run yet: restore of a saved run, anything online.
Do not copy a `ChainAttachmentPoint`: a second one under the ring made memory run away in the hub (project changelog, not in this repository).
