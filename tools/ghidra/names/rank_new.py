# why not TypeScript: needs capstone, and shares the CSV reading of count.py
"""Rank functions of TS3W.exe (Steam 1.67) that have no name and that our own code does not use, best hook candidates first.

python tools/ghidra/names/rank_new.py FACTS.tsv TS3W.exe OUT.csv     run from the root of a worktree; OUT stays local
python tools/ghidra/names/rank_new.py --self-check                   no input files needed
FACTS.tsv: output of NameFacts.java (its F lines are the functions, its c lines the calls). The exe is a copy, never the installed file.
The area comes from docs/data/fn-targets-ranked.csv and is inferred. The score only orders the reading; it proves nothing.
"""
import bisect, collections, csv, glob, math, os, re, struct, sys

AREA = {'routing': 5, 'script boundary': 5, 'save/load': 5, 'resource loading': 5, 'memory': 5, 'world': 4, 'renderer': 4,
        'host': 3, 'objects': 3, 'animation': 2, 'base': 2, 'Mono': 2}
GENERATED = re.compile(r'vcallsites|ts3addr|stallnames|out-|names[\\/]rank_new')
FILES = re.compile(r'CreateFile|ReadFile|WriteFile|SetFilePointer|FlushFile|MapViewOfFile|FindFirstFile|DeleteFile|MoveFile')
WAITS = re.compile(r'CriticalSection|WaitFor|SetEvent|Semaphore|Mutex|Sleep|Interlocked')
MEMORY = re.compile(r'Heap|Virtual(Alloc|Free|Query)|Global(Alloc|Memory)')


def score(area, n, loops, locks, files, memory, callers, known):
    """n: instructions; known: share of callers and callees with a name (0 to 1), the evidence a reader can lean on."""
    if area not in AREA or n < 12:
        return 0
    logic = 3 * min(loops, 2) + 4 * min(locks, 2) + 5 * min(files, 2) + 3 * min(memory, 1) + 1.5 * math.log2(1 + callers)
    return round((AREA[area] + logic + 5 * known) / (1 + max(0, n - 150) / 150), 2) if logic else 0


def addresses(text):
    return {int(x, 16) for x in re.findall(r'(?<![0-9A-Za-z])0x0*([4-9a-fA-F][0-9a-fA-F]{5})(?![0-9A-Za-z])', text)}


def owner(starts, ends, a):
    i = bisect.bisect_right(starts, a) - 1
    return starts[i] if i >= 0 and a < ends[starts[i]] else None


def self_check():
    assert score('routing', 11, 2, 0, 0, 0, 9, 1) == 0 and score('audio', 50, 2, 0, 0, 0, 9, 1) == 0
    assert score('routing', 50, 0, 0, 0, 0, 0, 1) == 0, 'no logic and no caller'
    assert score('routing', 50, 1, 1, 0, 0, 3, 0) > score('routing', 50, 1, 0, 0, 0, 3, 0)
    assert score('routing', 50, 1, 0, 0, 0, 3, 1) > score('routing', 50, 1, 0, 0, 0, 3, 0)
    assert score('routing', 900, 1, 0, 0, 0, 3, 0) < score('routing', 90, 1, 0, 0, 0, 3, 0)
    assert addresses('x(0x00633FA0) 0x12 0xF95000u 0x633FA01 0x94ed90') == {0x633FA0, 0x94ED90}
    s, e = [0x10, 0x20], {0x10: 0x18, 0x20: 0x30}
    assert [owner(s, e, x) for x in (0xF, 0x10, 0x17, 0x18, 0x2F)] == [None, 0x10, 0x10, None, 0x20]
    print('rank_new self-check OK')


def main(facts, exe, out):
    import capstone, pefile
    ends, calls = {}, collections.defaultdict(set)
    for line in open(facts, encoding='utf8'):
        p = line.rstrip('\n').split('\t')
        if p[0] == 'F':
            cur = int(p[1], 16); ends[cur] = int(p[2], 16) + 1
        elif p[0] == 'c' and re.fullmatch('[0-9a-f]+', p[2]):
            calls[cur].add(int(p[2], 16))
    starts = sorted(ends)
    callers = collections.defaultdict(set)
    for a, t in calls.items():
        for z in t: callers[z].add(a)
    used = set()
    for root in ('native', 'mods', 'tools'):
        for d, _, fs in os.walk(root):
            for f in fs:
                q = os.path.join(d, f)
                if f.endswith(('.cpp', '.h', '.c', '.cs', '.ts', '.py', '.java', '.js', '.asm')) and not GENERATED.search(q):
                    used |= {owner(starts, ends, x) for x in addresses(open(q, encoding='utf8', errors='replace').read())}
    rows = lambda f: csv.DictReader(l for l in open(f, encoding='utf8') if l[0] != '#')
    named = {int(r['address'], 16): r['name'] for f in glob.glob('docs/data/fn-names-*.csv') for r in rows(f) if r.get('name') and r.get('address')}
    todo = {int(r['address'], 16): r['area'] for r in rows('docs/data/fn-targets-ranked.csv')}
    pe = pefile.PE(exe); base = pe.OPTIONAL_HEADER.ImageBase; img = pe.get_memory_mapped_image()
    imports = {i.address: (i.name or b'').decode() for d in pe.DIRECTORY_ENTRY_IMPORT for i in d.imports}
    md = capstone.Cs(capstone.CS_ARCH_X86, capstone.CS_MODE_32)
    pointer = {}  # function: one place in a data section that holds its address
    for s in pe.sections[1:]:
        for i in range(s.VirtualAddress, min(s.VirtualAddress + s.Misc_VirtualSize, len(img) - 4), 4):
            v = struct.unpack_from('<I', img, i)[0]
            if v in todo: pointer.setdefault(v, base + i)
    res = []
    for a, area in todo.items():
        if a in used or a in named or a not in ends or area not in AREA: continue
        n = loops = locks = files = memory = 0
        for i in md.disasm(bytes(img[a - base:ends[a] - base]), a):
            n += 1
            if i.mnemonic[0] == 'j' and re.fullmatch('0x[0-9a-f]+', i.op_str) and a <= int(i.op_str, 16) < i.address: loops += 1
            if i.mnemonic == 'cmpxchg' or i.mnemonic.startswith('lock cmpxchg'): locks += 1  # xadd is only a reference count
            for h in re.findall(r'\[0x([0-9a-f]+)\]', i.op_str):
                m = imports.get(int(h, 16), '')
                files += bool(FILES.search(m)); locks += bool(WAITS.search(m)); memory += bool(MEMORY.search(m))
        near = calls[a] | callers[a]
        s = score(area, n, loops, locks, files, memory, len(callers[a]), sum(x in named for x in near) / len(near) if near else 0)
        if s:
            c = sorted(callers[a], key=lambda x: (x not in named, x))
            res.append((s, a, area, n, loops, locks, files, memory, len(callers[a]), named.get(c[0], '%X' % c[0]) if c else '', '%X' % pointer.get(a, 0)))
    res.sort(key=lambda r: (-r[0], r[1]))
    with open(out, 'w', encoding='utf8', newline='') as o:
        w = csv.writer(o, lineterminator='\n')
        w.writerow('score address area instructions loops locks files memory callers caller data_pointer'.split())
        w.writerows((r[0], '0x%X' % r[1]) + r[2:] for r in res)
    print('used by our code', len(used), 'work list', len(todo), 'ranked', len(res))


if __name__ == '__main__':
    self_check() if sys.argv[1:] == ['--self-check'] else main(*sys.argv[1:])
