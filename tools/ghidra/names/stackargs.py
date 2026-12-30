# why not TypeScript: needs the capstone disassembler, as tools/emu does
# Counts how many 4-byte stack arguments each TS3W.exe function reads. Used by anchors.ts to check native-call names
# against the managed declarations. Needs capstone (same as tools/emu). Reads the exe copy only.
#
#   python tools/ghidra/names/stackargs.py <TS3W.exe> <facts.tsv> <entries.txt> > out.tsv     entry<TAB>slots, or ? if unreadable
#   python tools/ghidra/names/stackargs.py --selftest
#
# A body counts only when the tracked stack depth is 0 at every RET reached; otherwise the row is "?".
# shortcut: a call with an unknown callee clean-up is assumed to pop its pending argument pushes; the RET test catches most misses.
import struct
import sys

import capstone
from capstone import x86

ESP, EBP = x86.X86_REG_ESP, x86.X86_REG_EBP
SAVED = {x86.X86_REG_EBX, x86.X86_REG_ESI, x86.X86_REG_EDI, x86.X86_REG_EBP}
BODY = {}  # entry -> first address after the body


def is_reg(o, *regs):
    return o.type == x86.X86_OP_REG and (not regs or o.reg in regs)


def walk(md, code, base, entry, end, purge, hops=2):
    """(slots, None) or (None, reason). code[0] is the byte at base."""
    best = 0
    work = [(entry, (), None, True)]  # address, stack items (s saved register, a argument, l local), depth of EBP, ESP known
    seen = set()
    while work:
        at, st, fp, esp_ok = work.pop()
        while at not in seen:
            if not entry <= at < end:
                return None, "left the body"
            seen.add(at)
            i = next(md.disasm(code[at - base:at - base + 16], at), None)
            if i is None:
                return None, "undecoded"
            nxt, m, ops, depth = at + i.size, i.mnemonic, i.operands, 4 * len(st)
            for o in ops:
                if o.type != x86.X86_OP_MEM:
                    continue
                if o.mem.base == ESP and esp_ok:
                    off = o.mem.disp - depth
                elif o.mem.base == EBP and fp is not None:
                    off = o.mem.disp - fp
                else:
                    continue
                if 4 <= off < 0x100:
                    best = max(best, off // 4 + (1 if m != "lea" and o.size == 8 else 0))
            if m == "push":
                st += ("s" if is_reg(ops[0], *SAVED) and "a" not in st else "a",)
            elif m == "pop":
                if esp_ok and not st:
                    return None, "pop below the frame"
                st = st[:-1]
                if is_reg(ops[0], EBP):
                    fp = None
            elif m in ("sub", "add") and is_reg(ops[0], ESP):
                if ops[1].type != x86.X86_OP_IMM:
                    return None, "variable frame"
                n = ops[1].imm // 4 * (1 if m == "sub" else -1)
                if -n > len(st):
                    return None, "frame underflow"
                st = st + ("l",) * n if n >= 0 else st[:n]
            elif m == "mov" and is_reg(ops[0]) and is_reg(ops[1]):
                if ops[0].reg == EBP and ops[1].reg == ESP:
                    fp = depth
                elif ops[0].reg == ESP and ops[1].reg == EBP and fp is not None:
                    st, esp_ok = ("s",) * (fp // 4), True
                elif ops[0].reg == EBP:
                    fp = None
            elif m == "and" and is_reg(ops[0], ESP):
                esp_ok = False
            elif m == "leave":
                if fp is None:
                    return None, "leave without a frame"
                st, esp_ok, fp = ("s",) * (fp // 4 - 1), True, None
            elif m == "call":
                n = purge.get(ops[0].imm) if ops[0].type == x86.X86_OP_IMM else None
                if n is not None:
                    st = st[:-(n // 4)] if n else st
                else:
                    after = next(md.disasm(code[nxt - base:nxt - base + 16], nxt), None)
                    if not (after and after.mnemonic == "add" and after.op_str.startswith("esp,")):
                        while st and st[-1] == "a":
                            st = st[:-1]
            elif m == "ret":
                if not esp_ok or st:
                    return None, "stack not empty at ret"
                break
            elif m == "int3":
                break
            elif m.startswith("j"):
                if ops[0].type != x86.X86_OP_IMM:
                    return None, "indirect jump"
                to = ops[0].imm
                if entry <= to < end:
                    work.append((to, st, fp, esp_ok))
                elif st or not esp_ok or not hops or to not in BODY:
                    return None, "jump out"
                else:
                    n, why = walk(md, code, base, to, BODY[to], purge, hops - 1)
                    if n is None:
                        return None, why
                    best = max(best, n)
                if m == "jmp":
                    break
            at = nxt
    return best, None


def decoder():
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_32)
    md.detail = True
    return md


def selftest():
    md = decoder()
    for hexa, want in [
        ("8b4424088b4c240403c1c3", 2),            # [esp+8], [esp+4], ret
        ("56578b74240c8b7c24145f5ec3", 3),        # two saves, then arguments 1 and 3
        ("558bec83e4f883ec088b45108be55dc3", 3),  # EBP frame with alignment, [ebp+0x10]
        ("dd442404c3", 2),                        # fld qword [esp+4]: a double takes two slots
        ("6a018b442408ffd083c404c3", 1),          # push, read argument 1, call, add esp
        ("6a01c3", None),                         # unbalanced: must be refused
    ]:
        b = bytes.fromhex(hexa)
        got = walk(md, b + b"\xcc" * 16, 0x1000, 0x1000, 0x1000 + len(b), {})[0]
        assert got == want, (hexa, got, want)
    print("stackargs selftest PASS")


def main():
    if sys.argv[1:] == ["--selftest"]:
        return selftest()
    exe, facts, entries = sys.argv[1:4]
    x = open(exe, "rb").read()
    pe = struct.unpack_from("<I", x, 0x3C)[0]
    sec = pe + 24 + struct.unpack_from("<H", x, pe + 20)[0]
    _, va, rsize, raw = struct.unpack_from("<IIII", x, sec + 8)
    base = struct.unpack_from("<I", x, pe + 52)[0] + va
    code = x[raw:raw + rsize]
    purge = {}
    fn = 0
    for line in open(facts, encoding="latin-1"):
        c = line.rstrip("\n").split("\t")
        if c[0] == "F":
            fn = int(c[1], 16)
            BODY[fn] = int(c[2], 16) + 1  # facts carry the last byte of the body
        elif c[0] == "r":
            purge[fn] = int(c[2], 16)
    md = decoder()
    for line in open(entries):
        a = int(line, 16)
        n, why = walk(md, code, base, a, BODY[a], purge) if a in BODY else (None, "no function here")
        print(f"{a:x}\t{'?' if n is None else n}\t{why or ''}")


main()
