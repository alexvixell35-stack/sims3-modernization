# why not TypeScript: the lists are quoted CSV, which the Python standard library reads and node does not
"""Count the functions of TS3W.exe (Steam 1.67) by state of their name, each address once.

python tools/ghidra/names/count.py FACTS.tsv REF [REF ...]     reads the lists with `git show`, one column per REF, then all REFs together
FACTS.tsv: output of NameFacts.java (local, game-copy/ghidra-names-a/work/facts2.tsv); its F lines are the functions.
A function gets the first state that fits, in the order of STATES.
"""
import collections, csv, re, subprocess, sys

STATES = [
    ('native', 'proven: native-call, corlib, Lua or binder table of the exe'),
    ('string', 'proven: own string or game test, body, blind second namer'),
    ('behaviour', 'proven: behaviour in the disassembly, blind second namer'),
    ('chain', 'proven: role in a call chain, body, blind second namer'),
    ('tag', 'proven: constructor, allocation tag and a second proof (script, no second namer)'),
    ('class', 'proven: destructor of a class whose vtable is proven (script)'),
    ('thunk', 'proven: jumps to an import or to a proven function (script)'),
    ('mono', 'proven: matched to the public Mono source'),
    ('library', 'proven: matched to the public Lua, LuaSocket, zlib, libpng or libjpeg source'),
    ('slot', 'slot only: class and vtable slot proven, action not read'),
    ('shape', 'shape only: whole body is a getter, setter, constant or deleting destructor, class not known'),
    ('read', 'comment only: read by a naming lane, no proof'),
    ('tagged', 'comment only: older name with a verified tag, name not checked by the naming rules'),
    ('guess', 'comment only: older or lane name marked inferred or unverified'),
    ('script', 'not looked at: label made by a script'),
    ('none', 'not looked at: nothing'),
]
RANK = {s: i for i, (s, _) in enumerate(STATES)}
PROVEN = 9  # states 0..8 are names; 'slot' and 'shape' are counted apart
KIND = {'registered': 'native', 'string': 'string', 'confirmed': 'string', 'behaviour': 'behaviour', 'chain': 'chain', 'tag': 'tag',
        'class': 'class', 'thunk': 'thunk', 'slot': 'slot', 'shape': 'shape', 'library': 'library'}


def state(path, r):
    """State one row gives its address, or None for rows that say nothing about a function name."""
    f = path.rsplit('/', 1)[-1]
    name, com = r.get('name') or '', r.get('comment') or ''
    if f.startswith('fn-names-lane-A.csv'):
        return 'guess' if name else 'read'  # pilot, older than the lane rules
    if f.startswith('fn-names-'):
        return KIND[r.get('evidence') or r.get('grade')] if name else 'read'
    if f == 'native-call-names.csv':
        return 'native'
    if 'conflicts' in f or 'corrections' in f or r.get('type') in ('data', 'label') or not name:
        return None
    if r.get('type') == 'icall':
        return 'native'
    if 'auto-names' in f or re.search(r'__h\d+$', name) or 'placeholder' in com:
        return 'script'
    ok = com.startswith('[verified') and 'name inferred' not in com
    if 'mono-' in f:
        return 'mono' if ok else 'guess'
    return 'tagged' if ok else 'guess'


def merge(rows):
    """Best state per address. A naming lane's 'read, no proof' beats older names, not a proof."""
    out = {}
    for a, s in rows:
        if a not in out or RANK[s] < RANK[out[a]]:
            out[a] = s
    return out


def git(*a):
    return subprocess.run(('git',) + a, capture_output=True, check=True).stdout.decode('utf8', 'replace')


def rows(ref):
    for f in git('ls-tree', '-r', '--name-only', ref, 'docs/data', 'tools/ghidra/symbols').split('\n'):
        if not re.search(r'(fn-names-[^/]*|native-call-names|ts3w-1\.67\.[^/]*)\.csv$', f):
            continue
        for r in csv.DictReader(l for l in git('show', ref + ':' + f).split('\n') if l and l[0] != '#'):
            s = state(f, r)
            if s:
                yield int(r['address'], 16), s


def main(facts, refs):
    fn = {int(l.split('\t')[1], 16) for l in open(facts, encoding='utf8', errors='replace') if l.startswith('F\t')}
    got = [list(rows(r)) for r in refs]
    cols = [merge(g) for g in got] + [merge(x for g in got for x in g)]
    head = [r[:22] for r in refs] + ['all together']
    print('functions in the exe: %d' % len(fn))
    cnt = [collections.Counter(c.get(a, 'none') for a in fn) for c in cols]
    print('| State | ' + ' | '.join(head) + ' |')
    for s, text in STATES:
        print('| %s | %s |' % (text, ' | '.join(str(c[s]) for c in cnt)))
    for t, part in (('PROVEN', STATES[:PROVEN]), ('SLOT OR SHAPE ONLY', STATES[PROVEN:PROVEN + 2]), ('COMMENT ONLY', STATES[PROVEN + 2:-2]), ('NOT LOOKED AT', STATES[-2:])):
        print('| **%s** | %s |' % (t, ' | '.join(str(sum(c[s] for s, _ in part)) for c in cnt)))
    print('not a function entry in FACTS, left out: ' + ', '.join(str(len(set(c) - fn)) for c in cols))


if __name__ == '__main__':
    assert merge([(1, 'tagged'), (1, 'read'), (2, 'read'), (2, 'chain')]) == {1: 'read', 2: 'chain'}
    assert state('x/fn-names-mechanical.csv', {'name': 'A_ctor', 'evidence': 'tag'}) == 'tag' and STATES[PROVEN + 2][0] == 'read'
    assert state('x/fn-names-vtable.csv', {'name': 'A::vfunc01', 'evidence': 'slot'}) == 'slot' and STATES[PROVEN][0] == 'slot'
    assert state('x/ts3w-1.67.mainthread.csv', {'name': 'A__h3', 'comment': '[unverified: placeholder]'}) == 'script'
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2:])
