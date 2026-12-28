"""List every array allocation of a given length in game methods, with the field it is stored to.

Usage: py -3.14 tools/newarr.py [-n 4] [Type ...]     no type: every game method
Output: site address, method, then Type.field (field type) when the store follows the allocation.
"""
import bisect, os, re, sys
import pefile, capstone
from capstone import x86_const as X

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
ARRAY_NEW = 0x53DA80

pe = pefile.PE(os.path.join(ROOT, "gh", "GameAssembly.dll"), fast_load=True)
text = next(s for s in pe.sections if s.contains_rva(0x6E2290))
base, data = text.VirtualAddress, text.get_data()
rows = [l.rstrip("\n").split("\t") for l in open(os.path.join(ROOT, "decomp", "dumplist.txt"), encoding="utf-8")]
fields, parent, allrva = {}, {}, set()
cur = None
for l in open(os.path.join(ROOT, "decomp", "rva_dump.txt"), encoding="utf-8", errors="replace"):
    if l.startswith("TYPE "):
        cur, _, b = l[5:].rstrip("\n").partition(" : ")
        parent[cur] = b.replace("+", "/")
        fields[cur] = {}
    elif l.startswith("  F +0x"):
        off, ftype, name = l[5:].rstrip("\n").split(" ", 2)[0], *l[5:].rstrip("\n").split(" ", 1)[1].rsplit(" ", 1)
        fields[cur][int(off, 16)] = (name, ftype)
    elif l.startswith("  M 0x"):
        allrva.add(int(l[6:].split(" ")[0], 16))
allrva = sorted(allrva)
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64); md.detail = True


def field(t, off):
    while t in fields:
        if off in fields[t]:
            return t, fields[t][off]
        t = parent.get(t, "")
    return None


def main(argv):
    n = 4
    if argv and argv[0] == "-n":
        n, argv = int(argv[1]), argv[2:]
    for rva, top, label in ((int(r[0], 16), r[1], r[2]) for r in rows):
        if argv and top not in argv:
            continue
        i = bisect.bisect_right(allrva, rva)
        end = min(allrva[i] if i < len(allrva) else rva + 0x4000, rva + 0xC000)
        code = list(md.disasm(data[rva - base:end - base], rva))
        owner = label.split("::")[0]
        for k, ins in enumerate(code):
            o = ins.operands
            if not (ins.id == X.X86_INS_MOV and len(o) == 2 and o[0].type == X.X86_OP_REG and o[0].reg == X.X86_REG_EDX
                    and o[1].type == X.X86_OP_IMM and o[1].imm == n):
                continue
            call = next((j for j in range(k + 1, min(k + 9, len(code))) if code[j].id == X.X86_INS_CALL), None)
            if call is None or code[call].operands[0].type != X.X86_OP_IMM or code[call].operands[0].imm != ARRAY_NEW:
                continue
            dest = "(local)"
            for c in code[call + 1:call + 7]:
                m = c.operands
                mem = next((x for x in m if x.type == X.X86_OP_MEM), None)
                if mem is None or mem.mem.base in (X.X86_REG_RSP, X.X86_REG_RBP, X.X86_REG_RIP) or mem.mem.index != 0:
                    continue
                if c.id == X.X86_INS_LEA or (c.id == X.X86_INS_MOV and m[0].type == X.X86_OP_MEM):
                    f = field(owner, mem.mem.disp)
                    dest = f"{f[0]}.{f[1][0]} ({f[1][1]})" if f else f"[{c.reg_name(mem.mem.base)}+0x{mem.mem.disp:X}]"
                    break
            print(f"{ins.address:X}\t{label[:90]}\t{dest}")


main(sys.argv[1:])
