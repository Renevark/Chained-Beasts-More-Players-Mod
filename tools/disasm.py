"""Disassemble a range of GameAssembly.dll: py -3.14 tools/disasm.py <start-hex> <end-hex> [regex filter]"""
import os, re, sys
import pefile, capstone
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
pe = pefile.PE(os.path.join(ROOT, "gh", "GameAssembly.dll"), fast_load=True)
a, b = int(sys.argv[1], 16), int(sys.argv[2], 16)
sec = next(s for s in pe.sections if s.contains_rva(a))
data = sec.get_data()
md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_64)
pat = re.compile(sys.argv[3]) if len(sys.argv) > 3 else None
for ins in md.disasm(data[a - sec.VirtualAddress:b - sec.VirtualAddress], a):
    line = f"{ins.address:X}  {ins.bytes.hex(' '):<24} {ins.mnemonic} {ins.op_str}"
    if not pat or pat.search(line):
        print(line)
