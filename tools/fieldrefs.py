"""List methods that reference a global (RIP-relative) and also use given field displacements.

Usage: python fieldrefs.py <global-rva-hex> <disp-hex> [<disp-hex> ...]
Example: every method that touches Singleton<GameLibrary>.Instance (metadata slot 4DBABF8) and reads +0x388:
    python fieldrefs.py 4DBABF8 388
A hit means the 4-byte displacement occurs in the method body, so short displacements give false positives.
"""
import bisect, os, struct, sys
import numpy as np, pefile

HERE = os.path.dirname(os.path.abspath(__file__))
GA = os.path.join(HERE, "..", "gh", "GameAssembly.dll")
SYMS = os.path.join(HERE, "..", "decomp", "syms.txt")


def main():
    target = int(sys.argv[1], 16)
    disps = [int(a, 16) for a in sys.argv[2:]]
    syms = []
    for ln in open(SYMS, encoding="utf-8"):
        r, n = ln.rstrip("\n").split(" ", 1)
        syms.append((int(r, 16), n))
    syms.sort()
    starts = [s[0] for s in syms]
    pe = pefile.PE(GA, fast_load=True)
    for s in pe.sections:
        if not (s.Characteristics & 0x20000000):
            continue
        raw = s.get_data()
        data = np.frombuffer(raw, dtype=np.uint8)
        va = s.VirtualAddress
        n = len(data) - 4
        d32 = (data[:n].astype(np.int64) | (data[1:n + 1].astype(np.int64) << 8) |
               (data[2:n + 2].astype(np.int64) << 16) | (data[3:n + 3].astype(np.int64) << 24))
        d32 = np.where(d32 >= 1 << 31, d32 - (1 << 32), d32)
        pos = np.arange(n, dtype=np.int64) + va
        hits = pos[(pos + 4 + d32) == target]
        funcs = sorted({bisect.bisect_right(starts, int(h)) - 1 for h in hits})
        for fi in funcs:
            lo = syms[fi][0]
            hi = syms[fi + 1][0] if fi + 1 < len(syms) else lo + 0x1000
            body = raw[lo - va:hi - va]
            found = [f"{d:X}" for d in disps if struct.pack("<i", d) in body]
            if found or not disps:
                print(f"{lo:X} {syms[fi][1]}  +{' +'.join(found)}")


if __name__ == "__main__":
    main()
