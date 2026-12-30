# why not TypeScript: needs the capstone disassembler, as stackargs.py does
# Blind accuracy test for function names: picks confirmed native calls and shows their code without their names.
#
#   python tools/ghidra/names/blind.py pick <TS3W.exe> <facts.tsv> > blind-sample.csv   addresses only, fixed seed
#   python tools/ghidra/names/blind.py show <TS3W.exe> <facts.tsv> <address>...     code, strings, imports, RTTI; never a name
#   python tools/ghidra/names/blind.py --selftest
#
# `show` prints exe data: read it, never commit it. A string equal to the registered name is printed as <blanked>.
import csv
import os
import random
import re
import struct
import sys

import capstone
from capstone import x86

HERE = os.path.dirname(os.path.abspath(__file__))
TABLE = os.path.join(HERE, "../../../docs/data/native-call-names.csv")
SEED, PICKS, WEAK_RUNS = 1224, 40, ("11", "19", "21")
SIZES = ((5, 15), (16, 50), (51, 150), (151, 10**6))  # instructions
CAP = 110  # a longer body prints only its calls, strings and constants after this many instructions


def table():
    with open(TABLE, encoding="utf8") as f:
        return {int(r["address"], 16): r for r in csv.DictReader(f)}


def confirmed(r):  # same rule as natives() in anchors.ts
    return r["shared"] == "0" and r["run"] not in WEAK_RUNS and r["args"] not in ("more", "fewer") and "match" in (r["args"], r["body"])


def bodies(facts):
    """entry -> end. A body with far-away parts ends at the next function here."""
    with open(facts, encoding="utf8") as f:
        ends = {int(p[1], 16): int(p[2], 16) for p in (line.split("\t", 3) for line in f if line.startswith("F\t"))}
    order = sorted(ends)
    return {a: min(ends[a], b) for a, b in zip(order, order[1:] + [1 << 32])}


def pick(sizes, runs):
    """sizes/runs: address -> instruction count / run. The same number per size group, each time from the least used run."""
    rnd, used, out = random.Random(SEED), {}, []
    groups = [sorted(a for a, n in sizes.items() if lo <= n <= hi) for lo, hi in SIZES]
    for g in groups:
        rnd.shuffle(g)
    for k in range(PICKS):
        g = groups[k % len(groups)]
        a = min(g, key=lambda x: used.get(runs[x], 0))
        g.remove(a)
        used[runs[a]] = used.get(runs[a], 0) + 1
        out.append(a)
    return sorted(out)


def forms(name):
    """The registered name and its parts, lower case: these strings are blanked."""
    full = name.lower()
    method = full.split("::")[-1]
    short = method.split("_", 1)[-1]
    return {x for n in (full, method, short) for x in (n, re.sub("impl$", "", n))}


class Exe:
    def __init__(self, path):
        with open(path, "rb") as f:
            self.d = d = f.read()
        pe = struct.unpack_from("<I", d, 0x3C)[0]
        n, opt = struct.unpack_from("<H", d, pe + 6)[0], struct.unpack_from("<H", d, pe + 20)[0]
        self.base = struct.unpack_from("<I", d, pe + 52)[0]
        self.sec = [struct.unpack_from("<4I", d, pe + 24 + opt + 40 * i + 8) for i in range(n)]
        self.imports, at = {}, struct.unpack_from("<I", d, pe + 24 + 104)[0] + self.base
        while (e := self.read(at, 20)) and len(e) == 20 and any(e):
            look, _, _, dll, iat = struct.unpack("<5I", e)
            k = 0
            while v := self.u32(self.base + (look or iat) + 4 * k):
                self.imports[self.base + iat + 4 * k] = f"{self.text(self.base + dll)}!" + (f"#{v & 0xFFFF}" if v >> 31 else self.text(self.base + v + 2) or "?")
                k += 1
            at += 20

    def read(self, va, n):
        for vs, rva, rs, raw in self.sec:
            o = va - self.base - rva
            if 0 <= o < rs:
                return self.d[raw + o:raw + min(o + n, rs)]
        return b""

    def u32(self, va):
        b = self.read(va, 4)
        return struct.unpack("<I", b)[0] if len(b) == 4 else 0

    def text(self, va):
        b = self.read(va, 200)
        for pat, enc in ((rb"[\x20-\x7e\n\t]{3,}(?=\0)", "latin1"), (rb"(?:[\x20-\x7e]\0){3,}(?=\0\0)", "utf-16le")):
            if m := re.match(pat, b):
                return m[0].decode(enc)

    def note(self, v, hide):
        """What an address is: import, string, vtable with class name, float constant."""
        if v in self.imports:
            return self.imports[v]
        if s := self.text(v):
            return "<blanked>" if s.lower() in hide else repr(s)
        col = self.u32(v - 4)
        if self.u32(v) and self.u32(col) == 0 and (t := self.text(self.u32(col + 12) + 8)) and t.startswith(".?A"):
            return "vtable " + ("<blanked>" if t.lower() in hide else t)


def code(exe, md, lo, hi):
    return [i for i in md.disasm(exe.read(lo, hi - lo), lo) if i.mnemonic not in ("int3", "nop")]


def values(i):
    return [o.imm if o.type == x86.X86_OP_IMM else o.mem.disp for o in i.operands if o.type != x86.X86_OP_REG]


def show(exe, md, ends, a, hide):
    ins = code(exe, md, a, ends[a])
    print(f"\n== {a:X} n={len(ins)}")
    line, callees = [], []
    for k, i in enumerate(ins):
        notes = [n for v in values(i) if v > 0x401000 and (n := exe.note(v, hide))]
        if i.mnemonic in ("movss", "mulss", "addss", "divss", "comiss", "subss", "fld", "fmul", "fcomp", "fadd"):
            notes += [f"{struct.unpack('<f', exe.read(v, 4))[0]:g}" for v in values(i) if v > 0xF95000 and len(exe.read(v, 4)) == 4]
        if i.mnemonic == "call" and i.operands[0].type == x86.X86_OP_IMM:
            callees.append(i.operands[0].imm)
        if k < CAP or notes or i.mnemonic == "call" or (i.mnemonic in ("push", "cmp") and i.operands[-1].type == x86.X86_OP_IMM):
            ops = i.op_str.replace("dword ptr ", "").replace(" ptr ", " ").replace("0x", "").replace(" + ", "+").replace(" - ", "-").replace(", ", ",")
            line.append(f"{i.address & 0xFFFF:x}:" * (i.mnemonic[0] == "j" or k % 8 == 0) + f"{i.mnemonic} {ops}" + "".join(f" {{{n[:90]}}}" for n in notes))
    print("; ".join(line))
    for c in dict.fromkeys(callees):
        if c in ends:
            found = [n for i in code(exe, md, c, min(ends[c], c + 3000)) for v in values(i) if v > 0x401000 and (n := exe.note(v, hide))]
            if found:
                print(f"  in {c:X}: " + " | ".join(x[:60] for x in list(dict.fromkeys(found))[:7]))


def selftest():
    assert forms("N.A::A_GetZoomImpl") == {"n.a::a_getzoomimpl", "n.a::a_getzoom", "a_getzoomimpl", "a_getzoom", "getzoomimpl", "getzoom"}
    sizes = {a: 5 + a % 300 for a in range(1000)}
    out = pick(sizes, {a: a % 7 for a in sizes})
    assert out == pick(sizes, {a: a % 7 for a in sizes}) and len(set(out)) == PICKS
    assert [sum(lo <= sizes[a] <= hi for a in out) for lo, hi in SIZES] == [PICKS // 4] * 4
    ok = {"shared": "0", "run": "1", "args": "match", "body": ""}
    assert confirmed(ok) and not confirmed({**ok, "shared": "1"}) and not confirmed({**ok, "args": ""}) and not confirmed({**ok, "run": "11"})
    print("selftest ok")


def main():
    if sys.argv[1] == "--selftest":
        return selftest()
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_32)
    md.detail = True
    names, exe = table(), Exe(sys.argv[2])
    ends = bodies(sys.argv[3])
    if sys.argv[1] == "pick":
        good = {a: r["run"] for a, r in names.items() if confirmed(r)}
        sizes = {a: n for a in good if a in ends and (n := len(code(exe, md, a, ends[a]))) >= 5}
        print("address")
        for a in pick(sizes, good):
            print(f"0x{a:08X}")
        print(f"confirmed {len(good)}, with a body of 5+ instructions {len(sizes)}, runs {len({good[a] for a in sizes})}", file=sys.stderr)
    else:
        for a in sys.argv[4:]:
            a = int(a, 16)
            show(exe, md, ends, a, forms(names[a]["name"]) if a in names else set())


main()
