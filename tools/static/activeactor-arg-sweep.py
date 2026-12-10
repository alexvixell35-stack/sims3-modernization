# windowfirenull sibling sweep: the active / selected Sim passed as an argument (not dereferenced, so
# activeactor-sweep.py on post/eacaches-1209 misses it) on a line that routes, plans or places with it, outside UI and
# mode-state code. Each hit is a callee that may dereference a null Sim: read it by hand.
#   python3 -I tools/static/activeactor-arg-sweep.py game-copy/decompiled
# 2026-12-10: 3 hits; Windows.TestCanBeSetOnFire (fixed, windowfirenull) and PushableStatue's hand tool (build-mode only).
import os, re, sys
arg = re.compile(r'[(,]\s*(Sim\.ActiveActor|PlumbBob\.SelectedActor)\s*\)')
use = re.compile(r'route|plan|findgood|routable|position', re.I)
skip = re.compile(r'Sims3\.Gameplay\.UI|ModeState|PlayFlow|Camera\.cs')
for dp, _, fs in os.walk(sys.argv[1]):
    for f in fs:
        p = os.path.join(dp, f)
        if not f.endswith('.cs') or skip.search(p): continue
        for n, line in enumerate(open(p, encoding='utf-8', errors='ignore'), 1):
            if arg.search(line) and use.search(line) and not re.search(r'[!=]= null', line):
                print(f"{os.path.relpath(p, sys.argv[1])}:{n}\t{line.strip()[:160]}")
