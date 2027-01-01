# Chained Beasts: More Players and More Colors

Two mods for [Chained Beasts](https://store.steampowered.com/app/3569420/) (Featherweight Games):

- **More Players** raises the lobby from four players to six, online and in local co-op.
- **More Colors** adds eight beast colours, so six players can each have their own.

![Six players in the lobby](docs/img/lobby-six.jpg)

This is an unofficial fan-made mod. It is not made or supported by Featherweight Games. Please do not send them
problems from a modded game; open an issue here instead.

## Download and install

Get the latest package from [Releases](../../releases).

- `ChainedBeasts-MorePlayers-<version>.zip` is the full package. It includes the BepInEx 6 mod loader.
- `ChainedBeasts-MorePlayers-<version>-plugin-only.zip` is for players who already have BepInEx 6 (IL2CPP, bleeding
  edge build 785 or newer) in the game folder.

Extract the zip into the game folder, next to `ChainedBeasts.exe`, and let it replace files. To find the folder: in
Steam, right-click Chained Beasts, Manage, Browse local files.

The first start after installing the full package needs an internet connection and takes a minute or two while the
loader fetches Unity's libraries and prepares its files. The game window stays blank meanwhile. Later starts are
normal. The same happens once after each game update.

## Every player needs it

Every player in the lobby needs the same package (the same `MorePlayers.dll`) and the same settings. The game
refuses anyone else with its "version mismatch" message, in both directions: a modded player cannot join an unmodded
lobby, and an unmodded player cannot join a modded one. Lobbies of four or fewer work the same way.

## What changes

![Six players in a fight](docs/img/fight-six.jpg)

- Five and six players in online and local lobbies. The lobby, the hub, fights, the healer, trainer, surgeon, shop
  and owner screens, the results and the podium all make room for them.
- Chains for five and six are built from the game's own layouts, with a few new ones such as two groups of three.
  Afflictions and shop passives reach every player.
- Enemy numbers and big boss health keep growing past four players the way the game grows them up to four. The
  values are under `[Balance]` in `BepInEx\config\chainedbeasts.moreplayers.cfg`; every player needs the same values.
- With four or fewer players the game plays as it does without the mod.

## Saves

A run or a history entry with more than four players is kept in a file `SaveData.moreplayers` next to the save, so
the save itself still loads without the mod. Runs with four or fewer players are saved as usual.

## Turning it off

To play with unmodded players again, move both `MorePlayers.dll` and `MoreColors.dll` out of `BepInEx\plugins` and
restart the game. Put them back to play modded.

`Enabled = false` in `BepInEx\config\chainedbeasts.moreplayers.cfg` turns off More Players only. The extra colours
stay, and More Colors on its own does not check the other players: in a lobby with unmodded players an extra colour
breaks their game. Do not mix More Colors with unmodded players.

## After a game update

More Players checks the game's code before it changes anything. If an update has changed that code, it turns itself
off, the game keeps its four-player limit, and `BepInEx\LogOutput.log` says so. Wait for a new version of the mod.
If the game does not start properly after an update, delete the two DLLs named above.

## Good to know

- While the mods are loaded, the game's automatic script error reports to the developer are switched off, so errors
  from a modded game do not land in their reports. A hard crash of the game itself may still be sent by the engine;
  it is marked as modded.
- Steam achievements unlock as they normally do.
- Online play is what has been tested most. Local co-op with more than four players works but is less polished, the
  tutorial with five or six players is only lightly checked, and difficulty for five and six is an extension of the
  game's own curve, not a tuned one.

## Building from source

You need the game, BepInEx 6 (IL2CPP, build 785) installed in the game folder and started once so that
`BepInEx\interop` exists, and the .NET SDK (the plugins target `net6.0`). Set `GameDir` in `Directory.Build.props`
if the game is not in the default Steam folder.

```powershell
dotnet build src\MoreColors -c Release
dotnet build src\MorePlayers -c Release
```

Add `-p:Deploy=true` to copy the DLL into `BepInEx\plugins`.

| Path | What |
| --- | --- |
| `src/MoreColors` | The colour mod. Design and limits: `src/MoreColors/NOTES.md`. |
| `src/MorePlayers` | The player count mod: byte patches listed in `sites.txt` plus hooks. |
| `src/DevHarness` | A development-only plugin that drives a muted, windowed test instance. It is not part of the packages. |
| `tools`, `gh` | Reverse engineering and test scripts. |
| `docs/more-players` | Research notes on raising the player count. |
| `CHANGELOG.md` | What changed and why, in full. |
| `CLAUDE.md` | Working notes for the AI assistant used on this project; they double as the developer guide. |

## Credits

The full package includes [BepInEx](https://github.com/BepInEx/BepInEx) and the libraries it is built from. They
belong to their own authors; the notices are in `tools/licenses` and in the package's `licenses` folder.
