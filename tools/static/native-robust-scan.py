#!/usr/bin/env python3
"""native-robust-scan: robustness classes in our native code (docs/990 §2), text-level (ts3native builds only with MSVC,
so no compile database for CodeQL / clang tooling here).

  python3 -I tools/static/native-robust-scan.py native/ts3native [--out <tsv>]

GROWONLY   a file- or namespace-scope container (std::vector/deque/map/unordered_map/set/unordered_set/list/string) that the
           file adds to (push_back/emplace*/insert/[]=/+=) and never shrinks (clear/erase/pop_*/resize/swap/assign/= {} / = T())
UNLOCKED   a write to such a container (or a `static` counter array element) inside a function of a file that starts threads
           (CreateThread/_beginthreadex/std::thread/QueueUserWorkItem/CreateThreadpoolWork), where the function holds no lock
           (lock_guard/unique_lock/scoped_lock/EnterCriticalSection/AcquireSRWLock*/Interlocked*/atomic)
Heuristic: every hit needs a hand check (docs/990 §3).
"""
import os, re, sys

root = sys.argv[1]
out = sys.argv[sys.argv.index('--out') + 1] if '--out' in sys.argv else None
CONT = re.compile(r'^\s*(?:static\s+|inline\s+)*(?:const\s+)?std::(vector|deque|map|unordered_map|set|unordered_set|list|multimap)\s*<.*?>\s+(\w+)\s*(?:[;={(])', re.M)
THREAD = re.compile(r'\b(CreateThread|_beginthreadex|std::thread|QueueUserWorkItem|CreateThreadpoolWork|SubmitThreadpoolWork)\b')
LOCK = re.compile(r'\b(lock_guard|unique_lock|scoped_lock|shared_lock|EnterCriticalSection|AcquireSRWLock\w*|TryAcquireSRWLock\w*|Interlocked\w*|std::atomic|\.load\(|\.store\(|SpinLock|Lock\w*\()')
FUNC = re.compile(r'^[A-Za-z_][\w:<>,\s\*&~]*\b(\w+)\s*\([^;{}]*\)\s*(?:const\s*)?(?:noexcept\s*)?\{', re.M)

hits = []
for dp, _, fs in os.walk(root):
    for fn in fs:
        if not fn.endswith(('.cpp', '.h', '.hpp', '.inl')) or fn.endswith('-test.h') or fn.startswith('selftest'): continue   # unit tests run single-threaded
        p = os.path.join(dp, fn); rel = os.path.relpath(p, root)
        try: src = open(p, encoding='utf-8', errors='replace').read()
        except OSError: continue
        # top-level containers: declared at brace depth 0 (namespace bodies count as 0 here: namespaces are skipped)
        depth = 0; tops = {}
        for m in CONT.finditer(src):
            pre = src[:m.start()]
            d = pre.count('{') - pre.count('}') - len(re.findall(r'\bnamespace\b[^{;]*\{', pre))
            if d <= 0: tops[m.group(2)] = src.count('\n', 0, m.start()) + 1
        threads = bool(THREAD.search(src))
        # file-scope fixed arrays (the native code keeps its state in these): only the thread check applies, they cannot grow
        arrays = {}
        for m in re.finditer(r'^(?:static\s+)?(?:volatile\s+)?(?:unsigned\s+|signed\s+)?(?:[A-Za-z_]\w*)\s+(\w+)\s*\[\s*[\w+*\s]+\]\s*(?:=|;)', src, re.M):
            arrays[m.group(1)] = src.count('\n', 0, m.start()) + 1
        for name, line in tops.items():
            n = re.escape(name)
            grow = re.search(rf'\b{n}\s*(\.|->)\s*(push_back|push_front|emplace\w*|insert|append)\s*\(|\b{n}\s*\[[^\]]+\]\s*=(?!=)|\b{n}\s*\+=', src)
            shrink = re.search(rf'\b{n}\s*(\.|->)\s*(clear|erase|pop_back|pop_front|resize|swap|assign|shrink_to_fit)\s*\(|\b{n}\s*=\s*(\{{|std::|decltype)|\bstd::swap\s*\(\s*{n}\b|\b{n}\.reserve\(0\)', src)
            if grow and not shrink:
                hits.append(('GROWONLY', rel, line, name, 'file-scope container added to, never shrunk in this file'))
            if threads and grow:
                for fm in FUNC.finditer(src):
                    start = fm.end(); d = 1; i = start
                    while i < len(src) and d: d += {'{': 1, '}': -1}.get(src[i], 0); i += 1
                    body = src[start:i]
                    if re.search(rf'\b{n}\s*(\.|->)\s*(push_back|emplace\w*|insert|erase|clear)\s*\(|\b{n}\s*\[[^\]]+\]\s*=(?!=)', body) and not LOCK.search(body):
                        hits.append(('UNLOCKED', rel, src.count('\n', 0, fm.start()) + 1, f'{fm.group(1)}:{name}', 'written in a file that starts threads, no lock in the function'))
        if threads and arrays:
            for fm in FUNC.finditer(src):
                start = fm.end(); d = 1; i = start
                while i < len(src) and d: d += {'{': 1, '}': -1}.get(src[i], 0); i += 1
                body = src[start:i]
                if LOCK.search(body): continue
                for name in arrays:
                    # a non-constant index written (x[i] = / x[i]++ / x[i] +=): constant slots are single counters
                    if re.search(rf'\b{re.escape(name)}\s*\[\s*[a-z_]\w*\s*\]\s*(=(?!=)|\+\+|\+=|-=)', body):
                        hits.append(('UNLOCKED', rel, src.count('\n', 0, fm.start()) + 1, f'{fm.group(1)}:{name}', 'array slot by variable index written in a file that starts threads, no lock or interlocked op in the function'))
rows = ['\t'.join(map(str, h)) for h in hits]
if out: open(out, 'w').write('class\tfile\tline\twhat\tdetail\n' + '\n'.join(rows) + '\n')
else: print('\n'.join(rows))
from collections import Counter
print(dict(Counter(h[0] for h in hits)), file=sys.stderr)
