# py -3.14 tools\package.py <version>: dist\ChainedBeasts-MorePlayers-<version>.zip (with the loader) and -plugin-only.zip.
# Takes tools\dev\state\release-dll\MorePlayers-<version>.dll and MoreColors.dll; loader files and the More Colors
# config come from the game folder (GameDir in Directory.Build.props).
import os, re, sys, zipfile

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
version = sys.argv[1]
colors = sys.argv[2] if len(sys.argv) > 2 else '0.2.1'
game = re.search(r'<GameDir>(.*?)</GameDir>', open(os.path.join(REPO, 'Directory.Build.props'), encoding='utf-8').read()).group(1)
rel = os.path.join(REPO, 'tools', 'dev', 'state', 'release-dll')
dist = os.path.join(REPO, 'dist')
os.makedirs(dist, exist_ok=True)

PLAYERS_CFG = '[General]\n\n## Turns the mod on. Every player in a lobby needs this exact package.\nEnabled = true\n'

COMMON = f'''EVERY player in the lobby needs this exact package (the same MorePlayers.dll). The game refuses anyone else
with its "version mismatch" message, in both directions, so a modded player cannot join an unmodded lobby either.
To play the normal game again, set Enabled = false in BepInEx\\config\\chainedbeasts.moreplayers.cfg
(or delete BepInEx\\plugins\\MorePlayers.dll) and restart the game.

Saves: a run or a history entry with more than four players is kept in a file "SaveData.moreplayers" next to
the save, so the save itself still loads without the mod. Runs with four or fewer players are saved as usual.

New in {version}: with five players, chain layouts that tie every vanilla player now tie the fifth as well
(a pair and a trio, or three on one ball); the night's per-player result scenes run faster above four players,
so the row takes as long as it does with four; the trainer's level bar is on two rows with larger tiles; six
players get 2 small, 4 medium and 1 large potion at the healer; the trader's hands for players 5 and 6 sit on
the LEAVE button.

This is a test build. Known rough edges: the tutorial with five or six players is only lightly checked,
difficulty for five and six players is untuned, and local co-op with more than four players is unpolished.
'''

def title(extra=''):
    head = f'More Players {version} (test build) for Chained Beasts{extra}'
    return head + '\n' + '=' * 60 + f'\n\nUp to six players in a lobby. Includes More Colors {colors}.\n\n'

FULL = title() + '''Extract everything into the game folder, next to ChainedBeasts.exe, and let it replace files.
It includes the BepInEx 6 loader. The first start after a fresh install (and after each game update) takes
up to a minute or two while the loader prepares its files; later starts are normal.
If you already have an earlier More Players or More Colors package installed, the plugin-only package is enough.

''' + COMMON

PLUGIN = title(' - plugin only') + f'''For players who ALREADY have BepInEx 6 (IL2CPP, bleeding edge build 785 or newer) in the game folder,
for example from an earlier More Players or More Colors package. If you do not, use the full package
(ChainedBeasts-MorePlayers-{version}.zip) instead: it includes the loader.

Extract into the game folder, next to ChainedBeasts.exe, and let it replace files. It adds:
  BepInEx\\plugins\\MorePlayers.dll
  BepInEx\\plugins\\MoreColors.dll
  BepInEx\\config\\chainedbeasts.moreplayers.cfg
  BepInEx\\config\\chainedbeasts.morecolors.cfg

''' + COMMON

def mods(z, readme):
    z.write(os.path.join(rel, f'MorePlayers-{version}.dll'), 'BepInEx/plugins/MorePlayers.dll')
    z.write(os.path.join(rel, 'MoreColors.dll'), 'BepInEx/plugins/MoreColors.dll')
    z.writestr('BepInEx/config/chainedbeasts.moreplayers.cfg', PLAYERS_CFG)
    z.write(os.path.join(game, 'BepInEx', 'config', 'chainedbeasts.morecolors.cfg'), 'BepInEx/config/chainedbeasts.morecolors.cfg')
    z.writestr('README.txt', readme.replace('\n', '\r\n'))

def tree(z, sub):
    root = os.path.join(game, sub)
    for folder, _, files in os.walk(root):
        for f in files:
            at = os.path.join(folder, f)
            z.write(at, os.path.relpath(at, game).replace('\\', '/'))

name = os.path.join(dist, f'ChainedBeasts-MorePlayers-{version}')
with zipfile.ZipFile(name + '-plugin-only.zip', 'w', zipfile.ZIP_DEFLATED) as z:
    mods(z, PLUGIN)
with zipfile.ZipFile(name + '.zip', 'w', zipfile.ZIP_DEFLATED) as z:
    for f in ('winhttp.dll', 'doorstop_config.ini'): z.write(os.path.join(game, f), f)
    z.write(os.path.join(game, 'BepInEx', 'config', 'BepInEx.cfg'), 'BepInEx/config/BepInEx.cfg')
    for sub in ('dotnet', os.path.join('BepInEx', 'core'), os.path.join('BepInEx', 'unity-libs')): tree(z, sub)
    mods(z, FULL)
for suffix in ('.zip', '-plugin-only.zip'):
    with zipfile.ZipFile(name + suffix) as z:
        print(f'{os.path.basename(name + suffix)}: {len(z.infolist())} files, {os.path.getsize(name + suffix) / 1e6:.1f} MB')
