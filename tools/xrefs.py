"""Find direct call/jmp xrefs (E8/E9 rel32) in GameAssembly.dll and map call sites to the containing method.

Usage: python xrefs.py <rva-hex> [<rva-hex> ...]     (or a method-name substring prefixed with '@')
Caches the call table next to this script (xref_cache.npz) on first run.
"""
import bisect, os, sys
import numpy as np, pefile

GA = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "gh", "GameAssembly.dll")
SYMS = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "decomp", "syms.txt")
CACHE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "xref_cache.npz")


def build():
    pe = pefile.PE(GA, fast_load=True)
    srcs, dsts = [], []
    for s in pe.sections:
        if not (s.Characteristics & 0x20000000):  # executable
            continue
        data = np.frombuffer(s.get_data(), dtype=np.uint8)
        va = s.VirtualAddress
        n = len(data) - 5
        for op in (0xE8, 0xE9):
            idx = np.nonzero(data[:n] == op)[0]
            rel = (data[idx + 1].astype(np.int64) | (data[idx + 2].astype(np.int64) << 8) |
                   (data[idx + 3].astype(np.int64) << 16) | (data[idx + 4].astype(np.int64) << 24))
            rel = np.where(rel >= 1 << 31, rel - (1 << 32), rel)
            src = idx.astype(np.int64) + va
            dst = src + 5 + rel
            srcs.append(src); dsts.append(dst)
    src = np.concatenate(srcs); dst = np.concatenate(dsts)
    order = np.argsort(dst, kind="stable")
    np.savez(CACHE, src=src[order], dst=dst[order])


def main():
    if not os.path.exists(CACHE):
        build()
    c = np.load(CACHE); src, dst = c["src"], c["dst"]
    syms = []
    for ln in open(SYMS, encoding="utf-8"):
        r, n = ln.rstrip("\n").split(" ", 1)
        syms.append((int(r, 16), n))
    syms.sort()
    starts = [s[0] for s in syms]
    byname = {}
    for r, n in syms:
        byname.setdefault(n, r)
    for arg in sys.argv[1:]:
        targets = []
        if arg.startswith("@"):
            targets = [(r, n) for r, n in syms if arg[1:] in n]
        else:
            r = int(arg, 16); i = bisect.bisect_right(starts, r) - 1
            targets = [(r, syms[i][1] if i >= 0 and syms[i][0] == r else "?")]
        for r, n in targets:
            lo, hi = np.searchsorted(dst, r), np.searchsorted(dst, r, side="right")
            print(f"== {r:X} {n}: {hi - lo} sites")
            seen = set()
            for s in src[lo:hi]:
                i = bisect.bisect_right(starts, int(s)) - 1
                fn = syms[i] if i >= 0 else (0, "?")
                key = fn[0]
                if key in seen:
                    continue
                seen.add(key)
                print(f"   {int(s):X} in {fn[0]:X} {fn[1]}")


if __name__ == "__main__":
    main()
