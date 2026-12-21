#!/usr/bin/env python3
"""Pairing / leak bug-shape scan from the 2026-12-21 session, set B (our own checks; run on a local decompile only).

    python3 -I tools/static/ea-shapes-1221b.py game-copy/decompiled [--out FILE]

One check per bug shape that produced a real bug this session:
  early-return-before-release  a method acquires X (buff by name, AddToUseList, DisableFootprint, Reserve*, hide /
                               opacity 0, listener or alarm handle in a field) and releases the same X later in the same
                               method, but a `return` sits between them and no finally / Cleanup / OnDispose / Exit* /
                               Stop* of the class releases it (PutDown.TryToPlaceOnSurface: surface and item stay in use)
  listener-never-removed       `field = EventTracker.AddListener(..)` with no RemoveListener(field) in the file and a
                               handler that can return Keep (Opportunity's Sim-died / Sim-created listeners outlive it)
Hits are candidates; confirm each one in the decompiled code (many `if (!Reserve..) return false;` style hits are fine).
"""
import argparse, os, re, sys

SIG = re.compile(r'^(\t+)(?:\[[^\]]*\]\s*)*(?:(?:public|private|protected|internal|static|override|virtual|sealed|abstract|new|unsafe|extern)\s+)+[\w<>\[\],\.\s?]+?\s+(\w+)\s*(?:<[^>]*>)?\s*\(')
CLS = re.compile(r'^(\t*)(?:(?:public|private|protected|internal|static|sealed|abstract|partial)\s+)*(?:class|struct)\s+(\w+)')

PAIRS = [
    ('buff', r'BuffManager\.AddElement\(\s*(BuffNames\.\w+)', r'(?:Remove|ForceRemove)Element\(\s*%s\b'),
    ('uselist', r'([\w\.]+)\.AddToUseList\(', r'%s\.RemoveFromUseList\('),
    ('footprint', r'([\w\.]+)\.DisableFootprint\(', r'%s\.EnableFootprint\('),
    ('reserve', r'([\w\.]+)\.(?:Reserve\w*|SetReserved\w*)\(', r'%s\.(?:Unreserve\w*|UnReserve\w*|Release\w*|ClearReserv\w*)\('),
    ('listener', r'(\w+)\s*=\s*EventTracker\.AddListener\(', r'RemoveListener\(\s*%s\b'),
    ('alarm', r'(\w+)\s*=\s*(?:[\w\.]*\.)?AddAlarm\w*\(', r'RemoveAlarm\(\s*%s\b'),
    ('hidden', r'([\w\.]+)\.(?:SetHiddenFlags\(HiddenFlags\.(?:Everything|Model)|SetOpacity\(0f)',
     r'%s\.(?:SetHiddenFlags\(HiddenFlags\.Nothing|SetOpacity\(1f|FadeIn|Destroy\()'),
]
RELEASERS = re.compile(r'(Cleanup|OnDispose|Dispose|OnFailure|Exit\w*|Stop\w*|OnCancel\w*|Destroy\w*)$')


def files(root):
    for dp, _, fs in os.walk(root, followlinks=True):
        if any(s in dp for s in ('ScriptCore', 'Sims3Metadata', os.sep + 'UI')):
            continue
        for f in fs:
            if f.endswith('.cs'):
                yield os.path.join(dp, f)


def methods(lines):
    """(class, name, start, body_lines) for each block-bodied method (tab-indented decompile)."""
    stack, i, n = [], 0, len(lines)
    while i < n:
        l = lines[i]
        c = CLS.match(l)
        if c:
            ind = len(c.group(1))
            while stack and stack[-1][0] >= ind:
                stack.pop()
            stack.append((ind, c.group(2)))
            i += 1
            continue
        m = SIG.match(l)
        if m and '=' not in l.split('(')[0]:
            ind = m.group(1)
            j = i + 1
            while j < n and not lines[j].startswith(ind + '{') and lines[j].startswith(ind + '\t'):
                j += 1
            if j < n and lines[j] == ind + '{':
                k = j + 1
                while k < n and lines[k] != ind + '}':
                    k += 1
                while stack and stack[-1][0] >= len(ind):
                    stack.pop()
                yield (stack[-1][1] if stack else '?'), m.group(2), j + 1, lines[j + 1:k]
                i = k + 1
                continue
        i += 1


def scan(root):
    out = []
    for p in files(root):
        lines = open(p, encoding='utf-8-sig', errors='ignore').read().split('\n')
        rel = os.path.relpath(p, root)
        ms = list(methods(lines))
        text = '\n'.join(lines)
        for cls, name, start, body in ms:
            for tag, acq, relpat in PAIRS:
                for i, l in enumerate(body):
                    m = re.search(acq, l)
                    if not m:
                        continue
                    R = re.compile(relpat % re.escape(m.group(1)))
                    rest = body[i + 1:]
                    idx = [j for j, x in enumerate(rest) if R.search(x)]
                    if not idx or any('finally' in x for x in body[:i + 1 + idx[0]]):
                        break
                    ret = next((j for j, x in enumerate(rest[:idx[0]])
                                if re.match(r'\s*return\b', x) and not R.search(' '.join(rest[max(0, j - 3):j]))), None)
                    if ret is None:
                        break
                    if any(c == cls and RELEASERS.match(nm) and any(R.search(x) for x in b) for c, nm, _, b in ms):
                        break
                    out.append(('early-return-before-release', rel, start + i + 1,
                                '%s.%s %s %s; return at line %d' % (cls, name, tag, m.group(1), start + i + ret + 2)))
                    break
        for i, l in enumerate(lines):
            m = re.search(r'\b(\w+)\s*=\s*EventTracker\.AddListener\([^,]+,\s*(?:[\w\.]+\.)?(\w+)', l)
            if not m or re.search(r'RemoveListener\([^)]*\b%s\b' % re.escape(m.group(1)), text):
                continue
            h = re.search(r'ListenerAction\s+%s\s*\([^)]*\)\s*\n\s*\{(.*?)\n\t+\}\n' % re.escape(m.group(2)), text, re.S)
            if h and 'ListenerAction.Keep' in h.group(1):
                out.append(('listener-never-removed', rel, i + 1, '%s (handler %s can return Keep)' % (m.group(1), m.group(2))))
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('root')
    ap.add_argument('--out')
    a = ap.parse_args()
    rows = scan(a.root)
    txt = '\n'.join('%s\t%s:%d\t%s' % r for r in sorted(rows)) + '\n'
    if a.out:
        open(a.out, 'w').write(txt)
    else:
        sys.stdout.write(txt)
    sys.stderr.write('%d hits\n' % len(rows))


if __name__ == '__main__':
    main()
