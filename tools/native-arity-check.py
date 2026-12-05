#!/usr/bin/env python3
# docs/980 §5 sibling rule for the S3SS writeLine bug (a call through a function-pointer type with fewer stack arguments than
# the callee pops). For every ts3native cast `(FnType)(uintptr_t)TS3A(0x...)` / `(FnType)TS3A(0x...)` whose FnType is a
# `typedef R (__thiscall|__fastcall|__stdcall|__cdecl *FnType)(args)` in native/ts3native, compare the stack bytes the type
# pushes with the callee's `ret N` in TS3W.exe (Steam 1.67; first ret of the function, by linear disassembly with capstone
# up to 4 KB). Mismatch = the caller's esp drifts after every call.
#   python3 -I tools/native-arity-check.py <TS3W.exe>            report
#   python3 -I tools/native-arity-check.py --self-check          parser cases
# Needs the capstone module (the ts3 venv). Reads the exe only; nothing is written.
import re, sys, os, glob

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'native', 'ts3native')
TD = re.compile(r'typedef\s+[^;()]*?\(\s*(__thiscall|__fastcall|__stdcall|__cdecl)\s*\*\s*(\w+)\s*\)\s*\(([^)]*)\)\s*;')
CAST = re.compile(r'\(\s*(\w+)\s*\)\s*(?:\(\s*uintptr_t\s*\)\s*)?TS3A\(\s*0x([0-9A-Fa-f]+)\s*\)')


def stack_bytes(conv, args):
    a = [x.strip() for x in args.split(',') if x.strip() and x.strip() != 'void']
    if any('...' in x for x in a): return None
    n = len(a) - (1 if conv == '__thiscall' else 2 if conv == '__fastcall' else 0)
    if conv == '__cdecl': return 0  # caller cleans: the callee must be a plain ret
    # 64-bit args take 8 bytes
    size = 0
    for x in a[(1 if conv == '__thiscall' else 2 if conv == '__fastcall' else 0):]:
        size += 8 if re.search(r'\b(__int64|int64_t|uint64_t|ULONGLONG|LONGLONG|double|u64|i64)\b', x) and '*' not in x else 4
    return max(size, 0)


def parse(src):
    tds = {m.group(2): (m.group(1), m.group(3)) for m in TD.finditer(src)}
    casts = [(m.group(1), int(m.group(2), 16)) for m in CAST.finditer(src)]
    return tds, casts


def callee_ret(img, va):
    import capstone
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_32)
    off = va - img['base'] - img['delta']
    code = img['data'][off:off + 4096]
    for ins in md.disasm(code, va):
        if ins.mnemonic == 'ret':
            return int(ins.op_str, 16) if ins.op_str else 0
        if ins.mnemonic == 'int3': return None
    return None


def load(exe):
    import struct
    d = open(exe, 'rb').read()
    pe = struct.unpack_from('<I', d, 0x3C)[0]
    base = struct.unpack_from('<I', d, pe + 0x34)[0]
    nsec = struct.unpack_from('<H', d, pe + 6)[0]
    opt = struct.unpack_from('<H', d, pe + 20)[0]
    s = pe + 24 + opt
    va, raw = struct.unpack_from('<I', d, s + 12)[0], struct.unpack_from('<I', d, s + 20)[0]  # first section (.text)
    return {'data': d, 'base': base, 'delta': va - raw}


def main():
    if sys.argv[1:] == ['--self-check']:
        t, c = parse('typedef int (__thiscall* AFn)(void* self, const char* s);\ntypedef void(__cdecl *BFn)(int);\nx = (AFn)(uintptr_t)TS3A(0x004D7550); y=(BFn)TS3A(0x1234);')
        assert t['AFn'] == ('__thiscall', 'void* self, const char* s') and c == [('AFn', 0x4D7550), ('BFn', 0x1234)]
        assert stack_bytes('__thiscall', 'void* self, const char* s') == 4 and stack_bytes('__fastcall', 'void* a, void* b, int c') == 4
        assert stack_bytes('__stdcall', 'int a, double b') == 12 and stack_bytes('__cdecl', 'int') == 0
        print('native-arity-check self-check ok'); return
    img = load(sys.argv[1])
    tds, casts = {}, []
    for f in sorted(glob.glob(os.path.join(ROOT, '*.cpp')) + glob.glob(os.path.join(ROOT, '*.h'))):
        t, c = parse(open(f, errors='replace').read())
        tds.update(t); casts += [(n, a, os.path.basename(f)) for n, a in c]
    seen, bad, checked = set(), 0, 0
    for name, va, f in casts:
        if (name, va) in seen or name not in tds: continue
        seen.add((name, va))
        conv, args = tds[name]
        want = stack_bytes(conv, args)
        if want is None: continue
        got = callee_ret(img, va)
        if got is None: continue
        checked += 1
        if got != want:
            bad += 1
            print(f'MISMATCH {f}: {name} {conv}({args}) pushes {want} bytes, 0x{va:08X} returns with ret {got}')
    print(f'native-arity-check: {checked} typed EA calls checked, {bad} mismatches')


main()
