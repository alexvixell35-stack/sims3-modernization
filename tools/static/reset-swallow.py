# reset-swallow: try blocks in our code whose body can yield inside a Sim task (Sleep, SafeSpot, routes, DoLoop) and whose
# catch (Exception) has no earlier catch (ResetException) { throw; }: a Sim reset during the wait would be swallowed and the
# task would go on as if nothing happened. Usage: python3 tools/static/reset-swallow.py mods/ts3fixes/src
# Known ok (own tasks, not a Sim task): CloudedRecloud, CloudedBorn, Compaction, UnseenFallbackSites.
import re, sys, os
Y = re.compile(r'Simulator\.Sleep|SafeSpot\(|\.DoRoute\(|RouteTo[A-Za-z]*(?<!Definition)\(|Simulator\.Yield|SpeedTrap\.Sleep|\bDoLoop\(|PlanHook|ExecuteRoute|\bWaitFor[A-Za-z]*\(')
def match(s, i):
    d = 0
    while i < len(s):
        c = s[i]
        if c == '{': d += 1
        elif c == '}':
            d -= 1
            if d == 0: return i
        elif c == '"':
            i += 1
            while i < len(s) and s[i] != '"':
                if s[i] == '\\': i += 1
                i += 1
        i += 1
    return -1
hits = []
for root, _, fs in os.walk(sys.argv[1]):
    for f in fs:
        if not f.endswith('.cs'): continue
        p = os.path.join(root, f); s = open(p, encoding='utf-8', errors='replace').read()
        for m in re.finditer(r'\btry\s*\{', s):
            b = m.end() - 1; e = match(s, b)
            if e < 0: continue
            body = s[b:e]
            if not Y.search(body): continue
            j = e + 1; reset = False
            while True:
                c = re.match(r'\s*catch\s*(\(([^)]*)\))?\s*\{', s[j:])
                if not c: break
                t = (c.group(2) or '').strip()
                ce = match(s, j + c.end() - 1)
                if 'ResetException' in t: reset = True
                elif (t == '' or t.startswith('Exception') or t.startswith('System.Exception')) and not reset:
                    cb = s[j + c.end(): ce]
                    if 'throw;' not in cb:
                        hits.append((p, s.count('\n', 0, m.start()) + 1, Y.search(body).group(0)))
                    break
                j = ce + 1
for h in hits: print(f'{os.path.relpath(h[0], sys.argv[1])}:{h[1]} yields via {h[2]}')
print(len(hits), 'hits')
