"""Write decomp/dumplist.txt: every game method to bulk-decompile, as "rva<TAB>file<TAB>Type::signature".

Usage: python tools/dumplist.py     then gh\\dumpall.cmd
"""
import collections, os, re

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
SKIP = ('DG.', 'I2.', 'SRDebugger', 'SRF', 'UnityTwitch', 'TMPro', 'Coffee.', 'UnityEngine.', 'Unity.', 'System.', 'Microsoft.',
        '<PrivateImplementationDetails>', 'Febucci', 'Sirenix', 'MoreMountains', 'Rewired', 'Steamworks', 'Newtonsoft', 'Mono.',
        'Internal.', 'Il2Cpp')
LAST = 'TYPE UnityEngine.EventSystems.GamePadInputModule'  # first type after Assembly-CSharp

lines = open(os.path.join(ROOT, 'decomp', 'rva_dump.txt'), encoding='utf-8', errors='replace').read().split('\n')
end = next(i for i, l in enumerate(lines) if l.startswith(LAST))
cur, rows, cnt = None, [], collections.Counter()
for l in lines[:end]:
    if l.startswith('TYPE '):
        cur = l[5:].split(' : ')[0]
    elif l.startswith('  M 0x') and cur:
        rva, sig = l[6:].split(' ', 1)
        if rva != '0':
            rows.append((rva, cur, sig)); cnt[rva] += 1
seen, out = set(), []
for rva, t, sig in rows:
    top = t.split('/')[0]
    if cnt[rva] > 3 or rva in seen or top.startswith(SKIP) or top in ('<Module>', '?'):  # >3 owners: a shared stub
        continue
    seen.add(rva)
    out.append(f"{rva}\t{re.sub(r'[^A-Za-z0-9_.]', '_', top.split('`')[0])}\t{t}::{sig}")
open(os.path.join(ROOT, 'decomp', 'dumplist.txt'), 'w', encoding='utf-8', newline='\n').write('\n'.join(out) + '\n')
print(len(out), 'methods')
