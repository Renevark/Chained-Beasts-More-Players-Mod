"""List hooked game methods whose first six bytes hold a relative branch: the loader's detour moves those bytes and a moved
branch goes to the wrong place. Reads every `nameof(Type.Member)` and `typeof(Type), "name"` in the given source files.

Usage: py -3.14 tools/hookscan.py src/MoreColors/*.cs
"""
import glob, os, re, sys
import pefile, capstone
from capstone import x86_const as X

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
COVERED = 6
pe = pefile.PE(os.path.join(ROOT, "gh", "GameAssembly.dll"), fast_load=True)
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64); md.detail = True


def code(rva, size):
    sec = next(s for s in pe.sections if s.contains_rva(rva))
    off = rva - sec.VirtualAddress
    return sec.get_data()[off:off + size]


methods, cur = {}, None
for l in open(os.path.join(ROOT, "decomp", "rva_dump.txt"), encoding="utf-8", errors="replace"):
    if l.startswith("TYPE "):
        cur = l[5:].split(" :")[0].strip().split(".")[-1]
    elif l.startswith("  M 0x") and cur:
        rva, sig = l[6:].split(" ", 1)
        methods.setdefault((cur, sig.split("(")[0].split(" ")[-1]), set()).add(int(rva, 16))

seen, bad = set(), 0
for pattern in sys.argv[1:]:
    for path in glob.glob(pattern):
        src = open(path, encoding="utf-8").read()
        pairs = re.findall(r"nameof\((\w+)\.(\w+)\)", src) + re.findall(r'typeof\((\w+)\),\s*"(\w+)"', src)
        for t, m in pairs:
            for name in (m, "get_" + m, "set_" + m):
                for rva in methods.get((t, name), ()):
                    if rva in seen or rva == 0:
                        continue
                    seen.add(rva)
                    for i in md.disasm(code(rva, COVERED + 15), rva):
                        if i.address - rva >= COVERED:
                            break
                        if X.X86_GRP_JUMP in i.groups or X.X86_GRP_CALL in i.groups or X.X86_GRP_RET in i.groups:
                            bad += 1
                            print(f"{rva:X} {t}.{name} [{os.path.basename(path)}]: `{i.mnemonic} {i.op_str}` at +{i.address - rva}")
print(f"{len(seen)} methods read, {bad} unsafe")
