"""Build src/MorePlayers/PatchTable.g.cs from src/MorePlayers/sites.txt, checking every site against GameAssembly.dll.

Usage: py -3.14 tools/patchgen.py
"""
import bisect, os, sys
import pefile, capstone
from capstone import x86_const as X

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
ARRAY_NEW = 0x53DA80
WANT = {"N": 4, "M": 3, "T": 12}
REGNUM = {"eax": 0, "ecx": 1, "edx": 2, "ebx": 3, "esp": 4, "ebp": 5, "esi": 6, "edi": 7}
REGNUM.update({f"r{n}d": n for n in range(8, 16)})

pe = pefile.PE(os.path.join(ROOT, "gh", "GameAssembly.dll"), fast_load=True)
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64); md.detail = True


def code(rva, size):
    sec = next(s for s in pe.sections if s.contains_rva(rva))
    off = rva - sec.VirtualAddress
    return sec.get_data()[off:off + size]


def one(rva):
    return next(md.disasm(code(rva, 16), rva))


METHODS = sorted({int(l[6:].split(" ")[0], 16) for l in open(os.path.join(ROOT, "decomp", "rva_dump.txt"), encoding="utf-8", errors="replace")
                  if l.startswith("  M 0x")})
FAMILY = {}
for names in (("rax", "eax", "ax", "al"), ("rbx", "ebx", "bx", "bl"), ("rcx", "ecx", "cx", "cl"), ("rdx", "edx", "dx", "dl"),
              ("rsi", "esi", "si", "sil"), ("rdi", "edi", "di", "dil"), ("rbp", "ebp", "bp", "bpl")) \
        + tuple((f"r{n}", f"r{n}d", f"r{n}w", f"r{n}b") for n in range(8, 16)):
    for n in names:
        FAMILY[n] = names[0]


def bounds(rva):
    i = bisect.bisect_right(METHODS, rva)
    return METHODS[i - 1], (METHODS[i] if i < len(METHODS) else rva + 0x4000)


def fam(ins, reg):
    return FAMILY.get(ins.reg_name(reg), "")


# A literal loaded into a register may be used for something else before the call that takes it (`lea ecx, [rdx - 5]`).
def reused(ins, end):
    reg = fam(ins, ins.operands[0].reg)
    for n in md.disasm(code(ins.address + ins.size, 64), ins.address + ins.size):
        if n.address >= end or n.id in (X.X86_INS_CALL, X.X86_INS_RET) or X.X86_GRP_JUMP in n.groups:
            return None
        read, written = n.regs_access()
        if any(fam(n, r) == reg for r in read):
            return n
        if any(fam(n, r) == reg for r in written):
            return None
    return None


def site(kind, rva, note):
    force = kind.endswith("!")
    kind = kind.rstrip("!")
    ins = one(rva)
    if kind == "X":
        if X.X86_GRP_JUMP not in ins.groups or ins.id == X.X86_INS_JMP or ins.size != 6:
            sys.exit(f"{rva:X}: `{ins.mnemonic} {ins.op_str}` is not a six-byte conditional jump")
        return (rva, bytes(ins.bytes), 0, kind, note)
    ops = ins.operands
    imms = [o for o in ops if o.type == X.X86_OP_IMM]
    if len(imms) != 1 or imms[0].imm != WANT[kind] or not ins.imm_offset or ins.id not in (X.X86_INS_MOV, X.X86_INS_CMP):
        sys.exit(f"{rva:X}: `{ins.mnemonic} {ins.op_str}` is not a mov or cmp with the literal {WANT[kind]}")
    if ins.id == X.X86_INS_MOV and ops[0].type == X.X86_OP_REG:
        other = reused(ins, bounds(rva)[1])
        if other is not None and not force:
            sys.exit(f"{rva:X}: `{ins.mnemonic} {ins.op_str}` is read by `{other.mnemonic} {other.op_str}` at {other.address:X}; "
                     f"review it and write {kind}! if the literal is still a player count there")
        if other is None and force:
            sys.exit(f"{rva:X}: {kind}! is not needed here")
    elif force:
        sys.exit(f"{rva:X}: {kind}! is not needed here")
    return (rva, bytes(ins.bytes), ins.imm_offset, kind, note)


# `lea r32, [reg + 4]` with reg zeroed just before: the literal is the displacement byte.
def lea(rva, note):
    ins = one(rva)
    ops = ins.operands
    if ins.id != X.X86_INS_LEA or ins.size != 4 or ops[1].mem.index != 0 or ops[1].mem.disp != 4 or ins.bytes[3] != 4:
        sys.exit(f"{rva:X}: `{ins.mnemonic} {ins.op_str}` is not `lea r32, [reg + 4]`")
    base = fam(ins, ops[1].mem.base)
    start = bounds(rva)[0]
    before = [i for i in md.disasm(code(start, rva - start), start)][-4:]
    zero = None
    for i in before:
        if X.X86_GRP_JUMP in i.groups or i.id in (X.X86_INS_CALL, X.X86_INS_RET):
            zero = None
        elif i.id == X.X86_INS_XOR and i.operands[0].type == X.X86_OP_REG and i.operands[1].type == X.X86_OP_REG \
                and i.operands[0].reg == i.operands[1].reg and fam(i, i.operands[0].reg) == base:
            zero = i
        elif any(fam(i, r) == base for r in i.regs_access()[1]):
            zero = None
    if zero is None:
        sys.exit(f"{rva:X}: `{base}` is not zeroed right before the lea")
    end = bounds(rva)[1]
    for i in md.disasm(code(start, end - start), start):
        if (X.X86_GRP_JUMP in i.groups or i.id == X.X86_INS_CALL) and i.operands and i.operands[0].type == X.X86_OP_IMM \
                and zero.address < i.operands[0].imm <= rva:
            sys.exit(f"{rva:X}: {i.address:X} branches in between the xor and the lea")
    other = reused(ins, bounds(rva)[1])
    if other is not None:
        sys.exit(f"{rva:X}: the result is read by `{other.mnemonic} {other.op_str}` at {other.address:X}")
    return (rva, bytes(ins.bytes), 3, "N", note)


# `lea r32, [reg - 3]; cmp r32, 1; ja`: the counts three and four.
def span(rva, note):
    ins = one(rva)
    start = bounds(rva)[0]
    prev = [i for i in md.disasm(code(start, rva - start), start)][-1]
    after = one(rva + ins.size)
    ops = ins.operands
    if ins.id != X.X86_INS_CMP or ops[0].type != X.X86_OP_REG or ops[1].type != X.X86_OP_IMM or ops[1].imm != 1 or not ins.imm_offset \
            or prev.address + prev.size != rva or prev.id != X.X86_INS_LEA or prev.operands[1].mem.index != 0 or prev.operands[1].mem.disp != -3 \
            or fam(prev, prev.operands[0].reg) != fam(ins, ops[0].reg) or after.id != X.X86_INS_JA:
        sys.exit(f"{rva:X}: `{ins.mnemonic} {ins.op_str}` is not the compare of `lea r32, [reg - 3]; cmp r32, 1; ja`")
    reg = fam(ins, ops[0].reg)
    for path in (after.address + after.size, after.operands[0].imm):
        for n in md.disasm(code(path, 48), path):
            read, written = n.regs_access()
            if any(fam(n, r) == reg for r in read):
                sys.exit(f"{rva:X}: `{reg}` is read again by `{n.mnemonic} {n.op_str}` at {n.address:X} (a table index?)")
            if any(fam(n, r) == reg for r in written) or n.id in (X.X86_INS_CALL, X.X86_INS_RET) or X.X86_GRP_JUMP in n.groups:
                break
    return (rva, bytes(ins.bytes), ins.imm_offset, "R", note)


def allnew(fn, n4, n12, note):
    out, pending = [], None
    start, end = bounds(fn)
    if start != fn:
        sys.exit(f"{fn:X}: not the start of a method")
    for ins in md.disasm(code(fn, end - fn), fn):
        ops = ins.operands
        if ins.id == X.X86_INS_MOV and len(ops) == 2 and ops[0].type == X.X86_OP_REG and ops[0].reg == X.X86_REG_EDX \
                and ops[1].type == X.X86_OP_IMM and ops[1].imm in (4, 12):
            pending = ins
        elif ins.id == X.X86_INS_CALL:
            if ops[0].type == X.X86_OP_IMM and ops[0].imm == ARRAY_NEW and pending is not None:
                out.append((pending.address, bytes(pending.bytes), pending.imm_offset, "N" if pending.operands[1].imm == 4 else "T", note))
            pending = None
        elif pending is not None:
            read, written = ins.regs_access()
            if X.X86_GRP_JUMP in ins.groups or any(fam(ins, r) == "rdx" for r in tuple(read) + tuple(written)):
                pending = None
    got4, got12 = sum(1 for o in out if o[3] == "N"), sum(1 for o in out if o[3] == "T")
    if (got4, got12) != (n4, n12):
        sys.exit(f"{fn:X}: expected {n4} and {n12} allocations, found {got4} and {got12}")
    return out


def cave(rva, note):
    cmp_ = one(rva)
    jcc = one(rva + cmp_.size)
    ops = cmp_.operands
    if cmp_.id != X.X86_INS_CMP or cmp_.size != 3 or any(o.type != X.X86_OP_REG for o in ops) or jcc.size != 2 or jcc.bytes[0] != 0x77:
        sys.exit(f"{rva:X}: not `cmp reg, reg; ja rel8`")
    start, end = bounds(rva)
    limit = fam(cmp_, ops[1].reg)
    body = list(md.disasm(code(start, end - start), start))
    if not any(i.address < rva and i.id == X.X86_INS_MOV and len(i.operands) == 2 and i.operands[0].type == X.X86_OP_REG
               and fam(i, i.operands[0].reg) == limit and i.operands[1].type == X.X86_OP_IMM and i.operands[1].imm == 3 for i in body):
        sys.exit(f"{rva:X}: no `mov {limit}, 3` before the compare")
    inside = range(rva + 1, rva + 5)
    for i in body:
        if (X.X86_GRP_JUMP in i.groups or i.id == X.X86_INS_CALL) and i.operands and i.operands[0].type == X.X86_OP_IMM and i.operands[0].imm in inside:
            sys.exit(f"{rva:X}: {i.address:X} branches into the replaced bytes")
    n = REGNUM[cmp_.reg_name(ops[0].reg)]
    head = bytes([0x41, 0x83, 0xF8 + n - 8]) if n >= 8 else bytes([0x83, 0xF8 + n])
    return (rva, bytes(cmp_.bytes) + bytes(jcc.bytes), head, jcc.operands[0].imm, note)


sites, caves, group = [], [], ""
for line in open(os.path.join(ROOT, "src", "MorePlayers", "sites.txt"), encoding="utf-8"):
    line = line.split("#")[0].strip()
    if not line:
        continue
    if line.startswith("["):
        group = line.strip("[]")
        continue
    p = line.split(None, 2)
    if p[0] == "ALLNEW":
        fn, n4, n12 = line.split()[1:4]
        sites += allnew(int(fn, 16), int(n4), int(n12), group + " .ctor arrays")
    elif p[0] == "L":
        sites.append(lea(int(p[1], 16), group + " " + (p[2] if len(p) > 2 else "")))
    elif p[0] == "R":
        sites.append(span(int(p[1], 16), group + " " + (p[2] if len(p) > 2 else "")))
    elif p[0] == "CJ":
        caves.append(cave(int(p[1], 16), group + " " + (p[2] if len(p) > 2 else "")))
    else:
        sites.append(site(p[0], int(p[1], 16), group + " " + (p[2] if len(p) > 2 else "")))

seen = set()
for s in sites + caves:
    if s[0] in seen:
        sys.exit(f"{s[0]:X} listed twice")
    seen.add(s[0])


def hexs(b):
    return ", ".join(f"0x{x:02X}" for x in b)


out = ["// Generated by tools/patchgen.py from sites.txt. Do not edit.", "namespace MorePlayers", "{", "    internal static partial class Patcher", "    {",
       "        static readonly Site[] Sites =", "        {"]
for rva, raw, off, kind, note in sorted(sites):
    out.append(f"            new Site(0x{rva:X}, new byte[] {{ {hexs(raw)} }}, {off}, '{kind}'), // {note.strip()}")
out += ["        };", "", "        static readonly Cave[] Caves =", "        {"]
for rva, raw, head, taken, note in sorted(caves):
    out.append(f"            new Cave(0x{rva:X}, new byte[] {{ {hexs(raw)} }}, new byte[] {{ {hexs(head)} }}, 0x{taken:X}), // {note.strip()}")
out += ["        };", "    }", "}", ""]
open(os.path.join(ROOT, "src", "MorePlayers", "PatchTable.g.cs"), "w", encoding="utf-8", newline="\n").write("\n".join(out))
print(f"{len(sites)} sites, {len(caves)} caves")
