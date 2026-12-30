# why not TypeScript: it disassembles with capstone, like blind.py and stackargs.py; no such package in Node here
"""Checks that name i of the exe's corlib icall table belongs to function i (Steam 1.67). Read-only.
  python tools/ghidra/names/corlib-table.py <TS3W.exe> [out.csv]
With out.csv (docs/data/fn-names-corlib.csv) also writes the table names our files do not have yet, grade registered,
and lists the addresses where ours differ. Class of slot i: u16 first-slot array 0x10B4C68 over the class names at 0x10B4D28.
Prints counts, the code that reads both arrays, and agreement with our own icall names at shift -1, 0 and +1."""
import collections, csv, glob, io, os, re, struct, subprocess, sys
import capstone

NAMES, FUNCS = 0x10B4EA0, 0x10B5838
d = open(sys.argv[1], 'rb').read()
pe = struct.unpack_from('<I', d, 0x3C)[0]
base = struct.unpack_from('<I', d, pe + 0x34)[0]
nsec, opt = struct.unpack_from('<H', d, pe + 6)[0], struct.unpack_from('<H', d, pe + 20)[0]
secs = [struct.unpack_from('<8sIIII', d, pe + 24 + opt + 40 * i) for i in range(nsec)]

def off(va):
    for _, vs, rva, rs, ro in secs:
        if rva <= va - base < rva + min(vs, rs): return va - base - rva + ro
def u(va): return struct.unpack_from('<I', d, off(va))[0]
def text(va):
    o = off(va) if va else None
    if o is None: return None
    s = d[o:d.index(b'\0', o)]
    return s.decode() if s and all(32 <= c < 127 for c in s) else None
name, vs, rva, rs, ro = next(s for s in secs if s[0].rstrip(b'\0') == b'.text')
code = lambda v: base + rva <= v < base + rva + vs

n = 0
while text(u(NAMES + 4 * n)): n += 1
f = 0
while code(u(FUNCS + 4 * f)): f += 1
print(f'names {n}, then 0x{u(NAMES + 4 * n):X}; functions {f}, then 0x{u(FUNCS + 4 * f):X}; name array end 0x{NAMES + 4 * n:X}')
N = [text(u(NAMES + 4 * i)) for i in range(n)]
F = [u(FUNCS + 4 * i) for i in range(f)]

md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_32)
for what, a in (('names', NAMES), ('functions', FUNCS)):
    for m in re.finditer(re.escape(struct.pack('<I', a)), d[ro:ro + rs]):
        va = base + rva + m.start()
        for back in (3, 2, 1):
            i = next(md.disasm(d[ro + m.start() - back:ro + m.start() + 12], va - back), None)
            if i and i.size >= back + 4 and hex(a)[2:] in i.op_str:
                print(f'{what} read at 0x{i.address:X}: {i.mnemonic} {i.op_str}'); break

here = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..')
known = {}
for p in glob.glob(os.path.join(here, 'tools/ghidra/symbols/*.csv')) + glob.glob(os.path.join(here, 'docs/data/fn-names-lane-*.csv')):
    for r in csv.reader(open(p, encoding='utf-8')):
        if len(r) > 1 and r[1].startswith('ves_icall') and 'conflicts' not in p: known.setdefault(int(r[0], 16), r[1])
norm = lambda s: re.sub('[^a-z0-9]', '', s.lower())
for sh in (-1, 0, 1):
    ok = tot = 0
    for i, fn in enumerate(F):
        if fn in known and F.count(fn) == 1 and 0 <= i + sh < n:
            hit = norm(N[i + sh].split('(')[0]) in norm(known[fn]); tot += 1; ok += hit
            if sh == 0 and not hit: print(f'  differs: 0x{fn:X} table {N[i]} ours {known[fn]}')
    print(f'shift {sh:+}: {ok} of {tot} of our icall names agree')
for a in (0xE7B150, 0xE7B320, 0xE793D0, 0xE7CDC0, 0xE7D520, 0xE8DB40, 0xE99A50, 0xE7A590, 0xE99B10):
    print(f'0x{a:X}', [(i, N[i]) for i, v in enumerate(F) if v == a])
assert n == f

if len(sys.argv) > 2:
    CLASSES = [text(u(0x10B4D28 + 4 * i)) for i in range(93)]
    first = [struct.unpack_from('<H', d, off(0x10B4C68 + 2 * i))[0] for i in range(94)]
    assert u(0x10B4D28 + 4 * 93) == 0 and first[0] == 0 and first[-1] == n and first == sorted(set(first))
    cls = [c for c, a, b in zip(CLASSES, first, first[1:]) for _ in range(a, b)]
    assert cls[603] == 'System.ValueType' and N[603] == 'InternalEquals'

    files = {os.path.basename(p): open(p, encoding='utf-8').read() for p in glob.glob(os.path.join(here, 'tools/ghidra/symbols/*.csv'))
             + glob.glob(os.path.join(here, 'docs/data/fn-names-lane-*.csv')) + [os.path.join(here, 'docs/data/native-call-names.csv')]}
    if 'fn-names-lane-B.csv' not in files:  # still on its own branch
        files['fn-names-lane-B.csv'] = subprocess.check_output(['git', '-C', here, 'show', 'feature/fn-names-map-1224:docs/data/fn-names-lane-B.csv']).decode()
    have, used = collections.defaultdict(list), set()
    for p, t in files.items():
        for r in csv.reader(io.StringIO(t)):
            if len(r) > 1 and r[0].startswith('0x'):
                have[int(r[0], 16)].append((p, r[1])); used.add(r[1])

    ident = lambda s: re.sub(r'\W+', '_', s.replace('[]', 'a').replace('*', 'p').replace('&', 'ref')).strip('_')
    slots = collections.defaultdict(list)
    for i, fn in enumerate(F): slots[fn].append(i)
    short = {fn: ident(f'ves_icall_{cls[s[0]]}_{N[s[0]].split("(")[0]}') for fn, s in slots.items()}
    dup = {v for v, c in collections.Counter(short.values()).items() if c > 1}
    # one table name, but code outside Mono uses the same body [verified: callers and pointers in the exe]
    FOLDED = {0xB742C0: '29 pointers to it in the exe', 0xA23C40: 'game code jumps to it at 0x76FE40', 0xF4F560: 'library code calls it at 0xF4B9A6'}
    rows, lists = [], collections.defaultdict(list)
    for fn, s in sorted(slots.items()):
        table = ' | '.join(f'{cls[i]}::{N[i]}' for i in s)
        ours = sorted({x for _, x in have.get(fn, []) if x})
        if fn in have:
            meth = {norm(N[i].split('(')[0]) for i in s}
            # a __hN name is a placeholder for a callee, not a name
            if any('__h' not in x and m in norm(x) for x in ours for m in meth): kind = 'same'
            elif any('__h' not in x and m.replace('internal', '') in norm(x) for x in ours for m in meth): kind = 'spelling'
            else: kind = 'different' if ours else 'unnamed row elsewhere'
            lists[kind].append(f'0x{fn:08X} table {table}; ours {" | ".join(ours)}')
            if len(s) > 1: lists['shared, already in our files'].append(f'0x{fn:08X}')
            continue
        folded = FOLDED.get(fn)
        shared = len(s) > 1 or folded
        name = '' if shared else short[fn] if short[fn] not in dup else ident(f'ves_icall_{cls[s[0]]}_{N[s[0]]}')
        note = f'[verified: registered native call] exe corlib icall table, 0x10B4EA0 / 0x10B5838, tools/ghidra/names/corlib-table.py, slot {" ".join(map(str, s))} {table}; body not read'
        rows.append([f'0x{fn:08X}', name, 'function', 'registered' if name else '', note,
                     'not needed (native-call table)' if name else '', '', f'shared: folded code, {folded}' if folded else f'shared: {len(s)} table names on one address, none picked' if shared else
                     ' '.join(f'same name on 0x{a:08X} in {p}' for a, v in have.items() for p, x in v if x == name)])
    named = [r[1] for r in rows if r[1]]
    assert len({r[0] for r in rows}) == len(rows) and len(set(named)) == len(named)
    assert not {int(r[0], 16) for r in rows} & set(have)
    with open(sys.argv[2], 'w', encoding='utf-8', newline='') as o:
        w = csv.writer(o, lineterminator='\n')
        w.writerow('address,name,type,grade,comment,evidence_2,disproved_by,conflict'.split(','))
        w.writerows(rows)
    print(f'addresses {len(slots)}: added {len(named)}, shared new {len(rows) - len(named)}, ' + ', '.join(f'{k} {len(v)}' for k, v in lists.items()))
    for k in ('spelling', 'different', 'unnamed row elsewhere', 'shared, already in our files'):
        for x in lists[k]: print(f'  {k}: {x}')
    # the other direction: an icall name of ours on an address the table does not list
    meths = {norm(f'ves_icall_{c}_{m.split("(")[0]}'): (i, F[i]) for i, (c, m) in enumerate(zip(cls, N))}
    meths.update({norm(f'ves_icall_{c.split(".")[-1]}_{m.split("(")[0]}'): (i, F[i]) for i, (c, m) in enumerate(zip(cls, N))})
    for a, v in sorted(have.items()):
        for p, x in v:
            if a not in slots and norm(x) in meths: print(f'  off table: 0x{a:08X} {x} ({p}), table has 0x{meths[norm(x)][1]:08X}')
