"""Adds __attribute__((format(printf, i, i+1))) to every `static ... f(..., const char* fmt, ...)` in a scratch copy of
native/ts3native (argument: the copy's folder), so clang's -Wformat checks our own loggers. docs/942 §2. Never run on
the real tree."""
import glob, os, re, sys

pat = re.compile(r'^(\s*)(static\s+[^;(=]*?\b\w+\s*\()([^()]*?)\bconst char\s*\*\s*(\w+)\s*,\s*\.\.\.\)', re.M)
n = 0
for f in glob.glob(os.path.join(sys.argv[1], '*.cpp')) + glob.glob(os.path.join(sys.argv[1], '*.h')):
    s = open(f, encoding='latin-1').read()

    def rep(m):
        global n
        idx = m.group(3).count(',') + 1 if m.group(3).strip() else 1
        n += 1
        return f'{m.group(1)}__attribute__((format(printf,{idx},{idx+1}))) {m.group(2)}{m.group(3)}const char* {m.group(4)}, ...)'

    s2 = pat.sub(rep, s)
    if s2 != s:
        open(f, 'w', encoding='latin-1').write(s2)
print(f'annotated {n} functions')
