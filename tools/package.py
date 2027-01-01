# py -3.14 tools\package.py <version>: dist\ChainedBeasts-MorePlayers-<version>.zip (with the loader) and -plugin-only.zip.
# Takes tools\dev\state\release-dll\MorePlayers-<version>.dll and MoreColors-<colors version>.dll (second argument);
# loader files and the More Colors config come from the game folder (GameDir in Directory.Build.props), licence
# texts from tools\licenses. Unity's base libraries stay out: the loader downloads them.
import os, re, sys, zipfile

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
version = sys.argv[1]
colors = sys.argv[2] if len(sys.argv) > 2 else '0.2.2'
game = re.search(r'<GameDir>(.*?)</GameDir>', open(os.path.join(REPO, 'Directory.Build.props'), encoding='utf-8').read()).group(1)
rel = os.path.join(REPO, 'tools', 'dev', 'state', 'release-dll')
dist = os.path.join(REPO, 'dist')
os.makedirs(dist, exist_ok=True)

PLAYERS_CFG = '[General]\n\n## Turns the mod on. Every player in a lobby needs this exact package.\nEnabled = true\n'

COMMON = f"""EVERY PLAYER NEEDS IT
Every player in the lobby needs this exact package (the same MorePlayers.dll) and the same settings. The game
refuses anyone else with its "version mismatch" message, in both directions: a modded player cannot join an
unmodded lobby, and an unmodded player cannot join a modded one. Lobbies of four or fewer work the same way.

WHAT CHANGES
- Five and six players in online and local lobbies. The lobby, the hub, fights, the healer, trainer, surgeon,
  shop and owner screens, the results and the podium all make room for them.
- Chains for five and six are built from the game's own layouts, with a few new ones (such as two groups of
  three). Afflictions and shop passives reach every player.
- Enemy numbers and big boss health keep growing past four players the way the game grows them up to four.
  The values are under [Balance] in BepInEx\\config\\chainedbeasts.moreplayers.cfg; every player needs the
  same values.
- More Colors adds eight beast colours, so six players can each have their own.
- With four or fewer players the game plays as it does without the mod.

SAVES
A run or a history entry with more than four players is kept in a file "SaveData.moreplayers" next to the
save, so the save itself still loads without the mod. Runs with four or fewer players are saved as usual.

TURNING IT OFF
To play with unmodded players again, move BOTH MorePlayers.dll and MoreColors.dll out of BepInEx\\plugins and
restart the game; put them back to play modded.
Enabled = false in BepInEx\\config\\chainedbeasts.moreplayers.cfg turns off More Players only. The extra
colours stay, and More Colors on its own does not check the other players: in a lobby with unmodded players an
extra colour breaks their game. Do not mix More Colors with unmodded players.

AFTER A GAME UPDATE
More Players checks the game's code before it changes anything. If an update has changed that code, it turns
itself off, the game keeps its four-player limit, and BepInEx\\LogOutput.log says so. Wait for a new version
of the mod. If the game does not start properly after an update, delete the two DLLs named above.

GOOD TO KNOW
- This is an unofficial fan-made mod. It is not made or supported by Featherweight Games; please do not send
  them problems from a modded game.
- While the mods are loaded, the game's automatic script error reports to the developer are switched off, so
  errors from a modded game do not land in their reports. A hard crash of the game itself may still be sent by
  the engine; it is marked as modded.
- Steam achievements unlock as they normally do.
- Known limits: online play is what has been tested most. Local co-op with more than four players works but is
  less polished, the tutorial with five or six players is only lightly checked, and difficulty for five and six
  is an extension of the game's own curve, not a tuned one.
"""

def title(extra=''):
    head = f'More Players {version} for Chained Beasts{extra}'
    return head + '\n' + '=' * 60 + f'\n\nUp to six players in a lobby. Includes More Colors {colors}.\n\n'

FULL = title() + """INSTALL
Extract everything into the game folder, next to ChainedBeasts.exe, and let it replace files. To find the
folder: Steam, right-click Chained Beasts, Manage, Browse local files.
The package includes the BepInEx 6 mod loader. The first start after installing (and after each game update)
needs an internet connection and takes a minute or two while the loader fetches Unity's libraries and prepares
its files; the game window stays blank meanwhile. Later starts are normal.
The loader and the parts it is built from belong to their own authors; see the "licenses" folder.

""" + COMMON

PLUGIN = title(' - plugin only') + f"""INSTALL
For players who ALREADY have BepInEx 6 (IL2CPP, bleeding edge build 785 or newer) in the game folder, for
example from an earlier More Players or More Colors package. If you do not, use the full package
(ChainedBeasts-MorePlayers-{version}.zip) instead: it includes the loader.

Extract into the game folder, next to ChainedBeasts.exe, and let it replace files. It adds:
  BepInEx\\plugins\\MorePlayers.dll
  BepInEx\\plugins\\MoreColors.dll
  BepInEx\\config\\chainedbeasts.moreplayers.cfg
  BepInEx\\config\\chainedbeasts.morecolors.cfg

""" + COMMON

def mods(z, readme):
    z.write(os.path.join(rel, f'MorePlayers-{version}.dll'), 'BepInEx/plugins/MorePlayers.dll')
    z.write(os.path.join(rel, f'MoreColors-{colors}.dll'), 'BepInEx/plugins/MoreColors.dll')
    z.writestr('BepInEx/config/chainedbeasts.moreplayers.cfg', PLAYERS_CFG)
    z.write(os.path.join(game, 'BepInEx', 'config', 'chainedbeasts.morecolors.cfg'), 'BepInEx/config/chainedbeasts.morecolors.cfg')
    z.writestr('README.txt', readme.replace('\n', '\r\n'))

def tree(z, sub):
    root = os.path.join(game, sub)
    for folder, _, files in os.walk(root):
        for f in files:
            at = os.path.join(folder, f)
            z.write(at, os.path.relpath(at, game).replace('\\', '/'))

for f in (f'MorePlayers-{version}.dll', f'MoreColors-{colors}.dll'):
    if not os.path.isfile(os.path.join(rel, f)): sys.exit(f'missing {os.path.join(rel, f)}')
name = os.path.join(dist, f'ChainedBeasts-MorePlayers-{version}')
with zipfile.ZipFile(name + '-plugin-only.zip', 'w', zipfile.ZIP_DEFLATED) as z:
    mods(z, PLUGIN)
with zipfile.ZipFile(name + '.zip', 'w', zipfile.ZIP_DEFLATED) as z:
    for f in ('winhttp.dll', 'doorstop_config.ini'): z.write(os.path.join(game, f), f)
    z.write(os.path.join(game, 'BepInEx', 'config', 'BepInEx.cfg'), 'BepInEx/config/BepInEx.cfg')
    for sub in ('dotnet', os.path.join('BepInEx', 'core')): tree(z, sub)
    lic = os.path.join(REPO, 'tools', 'licenses')
    for f in sorted(os.listdir(lic)): z.write(os.path.join(lic, f), 'licenses/' + f)
    mods(z, FULL)
for suffix in ('.zip', '-plugin-only.zip'):
    with zipfile.ZipFile(name + suffix) as z:
        print(f'{os.path.basename(name + suffix)}: {len(z.infolist())} files, {os.path.getsize(name + suffix) / 1e6:.1f} MB')
