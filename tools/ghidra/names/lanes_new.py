# why not TypeScript: reads the same files as rank_new.py
"""Split the top of the rank_new.py list into lanes for agents that work at the same time.

python tools/ghidra/names/lanes_new.py FACTS.tsv RANK.csv OUT.csv [LANE1_ADDR..]     the group of LANE1_ADDR goes to lane 1
python tools/ghidra/names/lanes_new.py --more FACTS.tsv RANK.csv LANES.csv COUNT[xSIZE] ACTIVE NAMED.txt TS3W.exe [ADDR..]
    appends COUNT lanes of at most SIZE functions (60). ACTIVE: lanes still being worked on (5,6), functions next to one of theirs are left
    alone. RANK.csv must still hold the rows of the active lanes. NAMED.txt: one
    address per line that has a name on any branch. ADDR: left open by an earlier lane, moves to a new one. Needs capstone and pefile.
python tools/ghidra/names/lanes_new.py --self-check
Two functions are in one group when one calls the other, when they lie within 0x400 bytes (one class is usually compiled together), when
they share a caller and lie within 0x4000 bytes, or when their data pointers are at most 0x20 bytes apart (same table). A group never
crosses lanes. Callers with over 40 callees are hubs. Far functions with the same caller can be in two lanes: the caller has no lane then.
--more takes container templates last: code of which 40% or more (runs of 12 mnemonics) also stands in 3 other functions of the list. In
lanes 1 to 4 this marked 118 of 235 functions, and 111 of those 118 had got a container name.
"""
import collections, csv, re, sys

LANES, SIZE, HUB, NEAR, SAME_CALLER, TABLE = 4, 50, 40, 0x400, 0x4000, 0x20


def groups(todo, calls, pointer={}):
    up = {a: a for a in todo}
    def root(a):
        while up[a] != a: a = up[a]
        return a
    def join(a, b): up[root(b)] = root(a)
    for a, t in calls.items():
        mine = sorted(z for z in t if z in up)
        if a in up:
            for z in mine: join(a, z)
        elif len(t) <= HUB:
            for x, y in zip(mine, mine[1:]):
                if y - x <= SAME_CALLER: join(x, y)
    s = sorted(todo)
    for a, b in zip(s, s[1:]):
        if b - a <= NEAR: join(a, b)
    s = sorted((p, a) for a, p in pointer.items() if p and a in up)
    for (p, a), (q, b) in zip(s, s[1:]):
        if q - p <= TABLE: join(a, b)
    g = collections.defaultdict(list)
    for a in todo: g[root(a)].append(a)  # keeps the order of the list
    return list(g.values())


def split(gs, first):
    lanes = [[] for _ in range(LANES)]
    for g in sorted(gs, key=lambda g: not set(g) & first):
        if set(g) & first: lanes[0].append(g); continue
        i = min(range(LANES), key=lambda i: sum(map(len, lanes[i])))
        if sum(map(len, lanes[i])) + len(g) <= SIZE + 10: lanes[i].append(g)
    return lanes


def beside(todo, taken, calls, pointer):
    """the functions of todo with a direct link (same rules as groups) to one of taken. Only one step: over more steps nearly all are linked"""
    todo = set(todo)
    out = {b for a in taken for b in todo if abs(a - b) <= NEAR or pointer[a] and pointer[b] and abs(pointer[a] - pointer[b]) <= TABLE}
    for a, t in calls.items():
        if a in taken: out |= t & todo
        elif a in todo and t & taken: out.add(a)
        if len(t) <= HUB: out |= {b for x in t & taken for b in t & todo if abs(x - b) <= SAME_CALLER}
    return out


def more(gs, n=2, size=SIZE + 10):
    """n further lanes; the large groups are placed first, each lane keeps the order of the list"""
    lanes = [[] for _ in range(n)]
    for g in sorted(gs, key=len, reverse=True):
        i = min(range(n), key=lambda i: sum(map(len, lanes[i])))
        if sum(map(len, lanes[i])) + len(g) <= size: lanes[i].append(g)
    return [[g for g in gs if g in lane] for lane in lanes]


def templates(code, run=12, others=3, share=0.4):
    """code: address to list of mnemonics; the addresses whose code is mostly shared with other functions"""
    seen = collections.defaultdict(set)
    runs = {a: [tuple(t[k:k + run]) for k in range(len(t) - run + 1)] for a, t in code.items()}
    for a, t in runs.items():
        for x in t: seen[x].add(a)
    return {a for a, t in runs.items() if t and sum(len(seen[x]) > others for x in t) >= share * len(t)}


def self_check():
    g = groups([0x1000, 0x9000, 0x20000, 0x23000, 0x30000, 0x30100, 0x50000], {0x1000: {0x9000}, 0x5: {0x20000, 0x23000}, 0x6: set(range(41)) | {0x20000, 0x30000}}, {0x1000: 0x900000, 0x50000: 0x900010, 0x30000: 0x900100})
    assert sorted(map(sorted, g)) == [[0x1000, 0x9000, 0x50000], [0x20000, 0x23000], [0x30000, 0x30100]]
    l = split(g, {0x30100}); f = [x for lane in l for q in lane for x in q]
    assert 0x30000 in l[0][0] and len(f) == len(set(f)) == 7
    assert more([[3], [4, 5], [6], [7]], size=2) == [[[4, 5]], [[3], [6]]]
    assert beside([0x1000, 0x1500, 0x9000, 0x20000, 0x30000, 0x40000], {0x1400}, {0x1400: {0x9000}, 0x20000: {0x1400}, 0x9000: {0x30000}}, collections.defaultdict(int, {0x1400: 0x900000, 0x40000: 0x900020})) == {0x1000, 0x1500, 0x9000, 0x20000, 0x40000}
    same = [str(i) for i in range(20)]
    assert templates({1: same, 2: same, 3: same, 4: same, 5: same[::-1], 6: ['ret']}) == {1, 2, 3, 4}
    assert not templates({1: same, 2: same, 3: same})
    print('lanes_new self-check OK')


def load(facts, rank):
    rows = {int(r['address'], 16): r for r in csv.DictReader(open(rank, encoding='utf8'))}
    calls = collections.defaultdict(set)
    for line in open(facts, encoding='utf8'):
        p = line.rstrip('\n').split('\t')
        if p[0] == 'F': cur = int(p[1], 16)
        elif p[0] == 'c' and re.fullmatch('[0-9a-f]+', p[2]): calls[cur].add(int(p[2], 16))
    return rows, calls


def write(w, rows, lanes, start):
    for i, lane in enumerate(lanes, start):
        for k, g in enumerate(lane, 1):
            w.writerows((i, k, '0x%X' % a, rows[a]['area'], rows[a]['instructions'], rows[a]['score']) for a in g)
    print('groups', [len(l) for l in lanes], 'functions', [sum(map(len, l)) for l in lanes], 'largest', max(len(g) for l in lanes for g in l))


def mnemonics(facts, exe, todo):
    import capstone, pefile
    pe = pefile.PE(exe, fast_load=True); base = pe.OPTIONAL_HEADER.ImageBase; img = pe.get_memory_mapped_image()
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_32)
    ends = {int(p[1], 16): int(p[2], 16) + 1 for p in (l.rstrip('\n').split('\t') for l in open(facts, encoding='utf8')) if p[0] == 'F'}
    return {a: [i[2] for i in md.disasm_lite(bytes(img[a - base:ends[a] - base]), a)] for a in todo}


def add_lanes(facts, rank, path, count, active, named, exe, *first):
    rows, calls = load(facts, rank)
    count, size = map(int, (count + 'x%d' % (SIZE + 10)).split('x')[:2])
    active, first = {int(x) for x in active.split(',')}, [int(x, 16) for x in first]
    old = {int(r['address'], 16): int(r['lane']) for r in csv.DictReader(open(path, encoding='utf8'))}
    named = {int(x, 16) for x in open(named, encoding='utf8')}
    assert not named & set(first), 'an open function has a name'
    generic = templates(mnemonics(facts, exe, rows))
    free = [a for a in rows if a not in named and a not in old]
    top = first + sorted(free, key=lambda a: a in generic)[:count * size * 5 // 3]
    taken = {a for a, l in old.items() if l in active}
    data = {a: int(rows[a]['data_pointer'], 16) for a in [*top, *taken]}
    skip = beside(top, taken, calls, data)
    top = [a for a in top if a not in skip]
    lanes = more(groups(top, calls, data), count, size)
    left = set(free) - {a for lane in lanes for g in lane for a in g}
    kept = [l for l in open(path, encoding='utf8') if l.split(',')[2] not in {'0x%X' % a for a in first}]
    with open(path, 'w', encoding='utf8', newline='') as o:
        o.writelines(kept); write(csv.writer(o, lineterminator='\n'), rows, lanes, max(old.values()) + 1)
    print('templates in the new lanes', sum(a in generic for lane in lanes for g in lane for a in g), 'free functions left', len(left), 'of these templates', len(left & generic))


def main(facts, rank, out, *first):
    first = {int(x, 16) for x in first}
    rows, calls = load(facts, rank)
    top = list(rows)[:LANES * SIZE * 2]
    top += [a for a in rows if a in first and a not in top]
    lanes = split(groups(top, calls, {a: int(rows[a]['data_pointer'], 16) for a in top}), first)
    with open(out, 'w', encoding='utf8', newline='') as o:
        w = csv.writer(o, lineterminator='\n'); w.writerow('lane group address area instructions score'.split())
        write(w, rows, lanes, 1)


if __name__ == '__main__':
    self_check() if sys.argv[1:] == ['--self-check'] else add_lanes(*sys.argv[2:]) if sys.argv[1:2] == ['--more'] else main(*sys.argv[1:])
