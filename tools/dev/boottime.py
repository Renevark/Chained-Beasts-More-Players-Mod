# py -3.14 tools\dev\boottime.py [interop]: time launches per plugin set (first and three repeats), or with `interop`
# one launch that regenerates BepInEx\interop. Needs the release DLLs in state\release-dll; puts plugins, config and interop back.
import os, re, shutil, subprocess, sys, time
REPO = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
G = r'C:\Program Files (x86)\Steam\steamapps\common\Chained Beasts\BepInEx'
PLUG, CFG = G + r'\plugins', G + r'\config\chainedbeasts.moreplayers.cfg'
REL = REPO + r'\tools\dev\state\release-dll'
LOG = REPO + r'\tools\dev\state\bep.log'
OUT = REPO + r'\tools\dev\state\boottime.txt'

def ps(args, timeout=420):
    r = subprocess.run(['powershell.exe', '-NoProfile', '-Command', "& './tools/dev/cb.ps1' " + args], cwd=REPO, capture_output=True, text=True, timeout=timeout)
    return (r.stdout + r.stderr).strip().splitlines()[-1:] or ['']

def plugins(colors, players):
    for name, want in (('MoreColors.dll', colors), ('MorePlayers.dll', players)):
        at = os.path.join(PLUG, name)
        if want: shutil.copy2(os.path.join(REL, name), at)
        elif os.path.exists(at): os.unlink(at)

def enabled(on):
    s = open(CFG, encoding='utf-8').read()
    s2 = re.sub(r'(?m)^Enabled = \w+', 'Enabled = ' + ('true' if on else 'false'), s, count=1)
    open(CFG, 'w', encoding='utf-8').write(s2)

def stamp(lines, pat):
    for l in lines:
        if pat in l:
            m = re.match(r'\s*(\d+) ', l)
            if m: return int(m.group(1))
    return None

def launch(label, wait=90):
    t0 = time.time()
    first = ps('start -Stamp -Fps 0')[0]
    ok = 'Steam stats blocked' in first
    lines = []
    while time.time() - t0 < wait + 60:
        try: lines = open(LOG, encoding='utf-8', errors='replace').read().splitlines()
        except OSError: lines = []
        if stamp(lines, 'scenes: MainScene ') is not None: break
        time.sleep(0.5)
    row = dict(label=label, ok=ok,
               loader=stamp(lines, 'CB Dev Harness]'),
               colors=stamp(lines, 'Loading [More Colors'), players=stamp(lines, 'Loading [More Players'),
               chain=stamp(lines, 'Chainloader startup complete'), frame=stamp(lines, 'scenes: Splash frame'),
               menu=stamp(lines, 'scenes: MainScene '))
    stop = ps('stop')[0]
    row['stop'] = 'untouched' in stop
    line = ' '.join(f'{k}={v}' for k, v in row.items())
    print(line, flush=True)
    open(OUT, 'a', encoding='utf-8').write(line + '\n')
    if not ok: raise SystemExit('start did not report Steam stats blocked: ' + first)
    return row

cfg0 = open(CFG, encoding='utf-8').read()
try:
    if 'interop' not in sys.argv:
        open(OUT, 'w').close()
        plugins(True, True); enabled(True); launch('warmup')
        for name, colors, players, on in (('A harness only', False, False, True), ('B +colors', True, False, True),
                                          ('C +players off', True, True, False), ('D +players on', True, True, True)):
            plugins(colors, players); enabled(on)
            launch(name + ' first')
            for i in range(3): launch(name + ' rep')
    else:
        plugins(True, True); enabled(True)
        src, bak = G + r'\interop', G + r'\interop.timing-bak'
        os.rename(src, bak)
        try:
            launch('E regenerate interop', wait=420)
            launch('E after regenerate')
        finally:
            if os.path.exists(bak):
                if os.path.exists(src): shutil.rmtree(src)
                os.rename(bak, src)
        launch('E original interop back')
finally:
    plugins(True, True)
    open(CFG, 'w', encoding='utf-8').write(cfg0)
    print('restored plugins and config', flush=True)
