"""List instructions in game methods that carry the literal 4: array allocations and compares.

Usage: py -3.14 tools/imm4.py <rva-hex> [...]   one method, every hit
       py -3.14 tools/imm4.py --all             per-type totals for every method in decomp/dumplist.txt
"""
import bisect, os, sys, collections
import pefile, capstone
from capstone import x86_const as X

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
ARRAY_NEW = 0x53DA80  # il2cpp array allocation helper (class, length)

pe = pefile.PE(os.path.join(ROOT, "gh", "GameAssembly.dll"), fast_load=True)
text = next(s for s in pe.sections if s.Name.startswith(b"il2cpp") or s.Characteristics & 0x20000000 and s.contains_rva(0x6E2290))
base, data = text.VirtualAddress, text.get_data()
rows = [l.rstrip("\n").split("\t") for l in open(os.path.join(ROOT, "decomp", "dumplist.txt"), encoding="utf-8")]
allrva = sorted({int(l[6:].split(" ")[0], 16) for l in open(os.path.join(ROOT, "decomp", "rva_dump.txt"), encoding="utf-8", errors="replace") if l.startswith("  M 0x")})
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64); md.detail = True


def scan(rva):
    i = bisect.bisect_right(allrva, rva)
    end = allrva[i] if i < len(allrva) else rva + 0x4000
    end = min(end, rva + 0x8000)
    hits, last_edx4 = [], None
    for ins in md.disasm(data[rva - base:end - base], rva):
        ops = ins.operands
        if ins.id == X.X86_INS_MOV and len(ops) == 2 and ops[0].type == X.X86_OP_REG and ops[0].reg == X.X86_REG_EDX \
                and ops[1].type == X.X86_OP_IMM and ops[1].imm == 4:
            last_edx4 = ins
        elif ins.id == X.X86_INS_CALL and ops and ops[0].type == X.X86_OP_IMM:
            if ops[0].imm == ARRAY_NEW and last_edx4 is not None:
                hits.append(("new[4]", last_edx4))
            last_edx4 = None
        elif ins.id == X.X86_INS_CMP and len(ops) == 2 and ops[1].type == X.X86_OP_IMM and ops[1].imm in (3, 4):
            hits.append(("cmp %d" % ops[1].imm, ins))
    return hits


if sys.argv[1:] == ["--all"]:
    tot = collections.defaultdict(collections.Counter)
    for rva, typ, label in rows:
        for kind, _ in scan(int(rva, 16)):
            tot[typ][kind.split(" ")[0]] += 1
    for typ, c in sorted(tot.items(), key=lambda kv: -kv[1]["new[4]"]):
        if c["new[4]"]:
            print(f"{c['new[4]']:4d} new[4] {c['cmp']:4d} cmp  {typ}")
else:
    for a in sys.argv[1:]:
        for kind, ins in scan(int(a, 16)):
            print(f"{ins.address:X}  {ins.bytes.hex(' '):<24} {kind:7} {ins.mnemonic} {ins.op_str}")
