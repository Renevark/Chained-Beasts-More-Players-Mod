# More Colors

Adds beast colours beyond the game's four. Colour indices 0-3 are the game's own; 4 and up are the extras from the config
(`BepInEx\config\chainedbeasts.morecolors.cfg`, `Extra = Name:RRGGBB, ...`, at most 12).

Every player in a lobby needs the mod with the same colour list. An unmodded player who is shown an extra colour gets
`IndexOutOfRangeException` from their own four-entry tables: broken models and lobby UI on their side, not on yours. There is no
handshake yet, so the mod cannot tell who has it. See "Mixed lobbies".

## How the game does colours

The colour index is also the character identity: it picks materials, hair, cursor sprites and UI tints. Everything is a four-entry
array indexed by it.

| Where | Indexed by colour | Notes |
| --- | --- | --- |
| `GameLibrary.playerMaterials`, `...Female`, `...Tutorial` (unmasked), `...FemaleTutorial` | body material | shader `EN2_Characters`; colours differ only in `_BaseMap` and `_ShadowTexture1` |
| `GameLibrary.shieldMaterials` | shield | no reader found yet |
| `GameLibrary.playerColors`, `playerColorsDark` | UI tints | read by `PlayerData.PlayerColor`, `UIPlayerColourise`, health bars, crowd meter |
| `AgentModelMask.materials` | mask material | per mask instance; `SetColor` clamps the index |
| `GameLibrary.playerAvatars` | portrait | two temp portraits repeated; no reader seen in play |
| `AgentModel.cosmeticDefs[i].maleMaterials / femaleMaterials` | cosmetic material | array of structs; index past the end throws |
| `EndRunPlayerModel.crownPlayerMaterials` | crown | index past the end throws |
| `UIPlayerCursor.pointerHands / readyHands` | cursor sprites | index past the end throws |
| hair in `AgentModel.RefreshPlayerHair`, `EndRunPlayerModel.ApplyLook` | `colourIndex == i` | no match means no hair |

Not indexed by colour: health bar prefabs and input glyph outlines (player slot), `deadAgentColor` and `fadedBloodColor` (act).

The lobby is host-authoritative. `GameServerLobby.HandleNavigationColourSelectedRpc` rejects indices above 3 and
`HandleNavigationRpc` clamps the colour cursor to 0-3; `HandleSubmitRpc`, `HandleNavigationColourHoverRpc` and `AssignPlayerColor`
have no range check at all. The lobby page builds one button per entry of `UIGameServerLobbyPage.colourOptions` and derives the
colour index from the button's position in that array.

## What the mod does

- **All or nothing** (`Plugin`, `Lib`): every hook guards one place where an extra index would otherwise throw or reach the save.
  If any hook cannot be installed, all are removed and the game runs stock. If the game's colour tables are not four entries each,
  nothing is grown and every hook passes through. `Lib.Ensure()` is the single gate.
- **Tables** (`Lib`, `Models`, `Hooks`): each four-entry array is grown to `4 + extras` the first time it is touched. Extra material
  entries are copies of entry 0 (the teal character); extra colour entries are the configured colours.
- **Recolour** (`Recolor`, `Bank`): a pixel is read as a mix of the teal player colour, the shared shadow purple (#342050) and white.
  Only the teal share is swapped for the new colour, so shading, leather and outlines are untouched. Anything on the teal side of
  the shadow-to-white axis shifts, so a pure green or blue detail would shift too. Textures are read back from the GPU (the
  originals are not CPU-readable), recoloured on worker threads and uploaded uncompressed. A colour costs about 50-65 ms the first
  time a model shows it; the variants not on screen (other gender, unmasked, shield) follow one material per few frames.
- **Hair**: extra colours wear colour 0's hair.
- **Lobby host** (`Lobby`): prefixes run the body of the two hardcoded handlers for the extra range, only on the executing side of
  the RPC. The colour cursor moves over a two-row grid. Indices outside the host's table are refused.
- **Lobby UI**: the page gets one cloned button per extra colour, with a recoloured swatch, laid out as a grid in the space of the
  stock row.
- **Save** (`SaveGuard`): the save must load without the mod. On write, every `colorIndex` / `ColorPreference` above 3 becomes
  `index % 4` plus an `mc_` field naming the colour (`"mc_ColorPreference": "Green:4FE36A"`); the game's JSON settings ignore
  unknown fields. Right after the game loads a save (postfix on `PersistentData.MoveCheckpointsToCurrentLayout`, called once from
  `Initialise`), the real indices are put back in memory, found by colour first and by name second, so reordering the config keeps
  them. A colour no longer in the config falls back to its stock stand-in and loses its tag at the next save.
- **Colour preference on the wire**: a client clamps its preference to `index % 4` before `OnClientConnectedDataRpc` /
  `SetClientDataRpc` send it, because a stock host puts the preference into its tables unchecked. Only the host's own players keep
  an extra colour across sessions without picking it again.

## Memory

Recoloured textures are 1024x1024 RGBA32 with mips, about 5.6 MB each. One colour in use is roughly 16 textures (body, mask,
cosmetic, the four body variants, shield), so up to 90 MB of video memory per colour, kept for the session. `[Textures] Compress
= true` cuts that to a quarter and doubles the first-use time (about 125 ms).

## Mixed lobbies

Not handled, and the order of harm matters:

- Modded client, stock host: joining is safe (the preference is clamped) and the keyboard/controller cursor is clamped by the host.
  Selecting an extra colour is refused by the host. Hovering an extra swatch with the mouse is not: the stock hover handler has no
  range check and broadcasts the index, which breaks the colour menu for the stock players until the cursor moves off.
- Modded host, stock client: as soon as any player holds an extra colour, including the host's remembered preference, the stock
  client throws when it draws that player.

A handshake (host and clients announcing the mod and the colour list, extras enabled only when all match) would close both. It
needs two Steam accounts to test.

## Limits

- Extra colours use character 0's face and hair when unmasked, and character 0's portrait.
- Input glyph outlines fall back to the player slot's stock colour (the game's own fallback for indices above 3).
- Very dark colours read poorly: the art shades everything toward the same dark purple.
- A client whose list is longer than the host's cannot pick the entries the host lacks.
- Two players whose extra colours share `index % 4` show the same stock colour if that save is loaded without the mod.
- `SROptions.UnlockAllProgress` (a debug option) writes the save with `File.WriteAllText` and bypasses the save guard.

## Tested (dev instance, solo, no input devices)

- Lobby: selection and cursor navigation over all 12 colours; lion and bear; both genders; unmasked; a cosmetic.
- Run: pre-fight hub, arena fight, win and loss result screens, with nothing from the mod in `Player.log`.
- Save, through the game's own `PersistentData.Save` on a sandboxed copy of the save: preference, run history and run checkpoint
  written as stock index plus tag; restart restores all three; "Load previous run" brings the beast back in its extra colour;
  a reordered config still resolves the colour; a config without the colour falls back with a warning; the game without the mod
  loads the tagged file with no exception.
- `Compress = true`.
- A hook that cannot be installed: the mod removes itself and the lobby is stock.

## Not tested

- Online play (needs two Steam accounts): host and client both running the mod, and the client preference clamp.
- Local co-op with several players on extra colours (the four pages get the same grid; only page 1 was driven).
- Real controller and mouse input on the colour menu; it was driven through the same RPCs the input layer calls.
- The end-of-run pose models (`EndRunPlayerModel`: crown material and hair); that hook follows the decompile only.
