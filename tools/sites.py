"""List every instruction in game methods that carries a small literal (default 3, 4, 12), with context.

Usage: py -3.14 tools/sites.py [-v 3,4,12] [-c N] <Type | Type::Method | rva-hex> [...]
  Type          every method of that top-level type in decomp/dumplist.txt
  Type::Method  methods whose label contains the text after the type
  rva-hex       one function by address (generic instances are not in the list)
Output per hit: address, bytes, instruction, then N instructions of context either side (default 1).
"""
import bisect, os, sys
import pefile, capstone
from capstone import x86_const as X

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
ARRAY_NEW = 0x53DA80
SKIP_REGS = {X.X86_REG_RSP, X.X86_REG_RBP, X.X86_REG_ESP}
KEEP = {X.X86_INS_CMP, X.X86_INS_MOV, X.X86_INS_SUB, X.X86_INS_ADD, X.X86_INS_LEA, X.X86_INS_IMUL, X.X86_INS_AND}

pe = pefile.PE(os.path.join(ROOT, "gh", "GameAssembly.dll"), fast_load=True)
text = next(s for s in pe.sections if s.contains_rva(0x6E2290))
base, data = text.VirtualAddress, text.get_data()
rows = [l.rstrip("\n").split("\t") for l in open(os.path.join(ROOT, "decomp", "dumplist.txt"), encoding="utf-8")]
allrva = sorted({int(l[6:].split(" ")[0], 16) for l in open(os.path.join(ROOT, "decomp", "rva_dump.txt"), encoding="utf-8", errors="replace") if l.startswith("  M 0x")})
index = {}
for l in open(os.path.join(ROOT, "decomp", "FUNC_INDEX.txt"), encoding="utf-8"):
    p = l.rstrip("\n").split("\t")
    index[int(p[0], 16)] = p[1]
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64); md.detail = True


def body(rva):
    i = bisect.bisect_right(allrva, rva)
    end = min(allrva[i] if i < len(allrva) else rva + 0x4000, rva + 0xC000)
    return list(md.disasm(data[rva - base:end - base], rva))


def hit(ins, vals):
    if ins.id not in KEEP:
        return False
    ops = ins.operands
    if ops and ops[0].type == X.X86_OP_REG and ops[0].reg in SKIP_REGS:
        return False
    if ins.id == X.X86_INS_LEA or (ins.id == X.X86_INS_ADD and ops and ops[0].size == 8):
        return False
    return any(o.type == X.X86_OP_IMM and o.imm in vals for o in ops[1:])


FAMILY = {}
for names in (("rax","eax","ax","al"),("rbx","ebx","bx","bl"),("rcx","ecx","cx","cl"),("rdx","edx","dx","dl"),("rsi","esi","si","sil"),
              ("rdi","edi","di","dil"),("rbp","ebp","bp","bpl")) + tuple((f"r{n}", f"r{n}d", f"r{n}w", f"r{n}b") for n in range(8, 16)):
    for n in names:
        FAMILY[getattr(X, "X86_REG_" + n.upper())] = names[0]
VOLATILE = ("rax", "rcx", "rdx", "r8", "r9", "r10", "r11")


def wide(reg):
    return FAMILY.get(reg, reg)


def fmt(ins):
    return f"{ins.mnemonic} {ins.op_str}"


def show(rva, label, vals, ctx):
    code = body(rva)
    hits = [i for i, ins in enumerate(code) if hit(ins, vals)]
    held = {}
    for i, ins in enumerate(code):
        ops = ins.operands
        if ins.id == X.X86_INS_CMP and len(ops) == 2 and any(o.type == X.X86_OP_REG and wide(o.reg) in held for o in ops) \
                and not any(o.type == X.X86_OP_IMM for o in ops):
            hits.append(i)
        try:
            _, written = ins.regs_access()
        except capstone.CsError:
            written = []
        for r in written:
            held.pop(wide(r), None)
        if ins.id == X.X86_INS_MOV and len(ops) == 2 and ops[0].type == X.X86_OP_REG and ops[1].type == X.X86_OP_IMM and ops[1].imm in vals:
            held[wide(ops[0].reg)] = ops[1].imm
        if ins.id == X.X86_INS_CALL:
            for r in VOLATILE:
                held.pop(r, None)
    hits = sorted(set(hits))
    if not hits:
        return
    print(f"== {rva:X} {label}  [{index.get(rva, '?')}]")
    for i in hits:
        ins = code[i]
        note = ""
        for j in range(i + 1, min(i + 4, len(code))):
            n = code[j]
            if n.id == X.X86_INS_CALL and n.operands[0].type == X.X86_OP_IMM:
                note = " ->new[]" if n.operands[0].imm == ARRAY_NEW else f" ->call {n.operands[0].imm:X}"
                break
            if n.id != X.X86_INS_MOV and n.id != X.X86_INS_LEA and n.id != X.X86_INS_XOR:
                break
        before = " ; ".join(fmt(c) for c in code[max(0, i - ctx):i])
        after = " ; ".join(fmt(c) for c in code[i + 1:i + 1 + ctx])
        print(f"  {ins.address:X}  {ins.bytes.hex(' '):<21} {fmt(ins):<28}{note}  | {before}  >>  {after}")


def main(argv):
    vals, ctx = {3, 4, 12}, 1
    while argv and argv[0] in ("-v", "-c"):
        if argv[0] == "-v":
            vals = {int(v, 0) for v in argv[1].split(",")}
        else:
            ctx = int(argv[1])
        argv = argv[2:]
    for a in argv:
        if "::" in a or not all(c in "0123456789abcdefABCDEF" for c in a):
            typ, _, meth = a.partition("::")
            for rva, t, label in rows:
                if t == typ and meth in label:
                    show(int(rva, 16), label, vals, ctx)
        else:
            show(int(a, 16), "(by address)", vals, ctx)


main(sys.argv[1:])
