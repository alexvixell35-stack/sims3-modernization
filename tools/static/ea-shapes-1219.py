#!/usr/bin/env python3
"""Bug-shape scan from the 2026-12-19 session (our own checks; run on a local decompile only).

    python3 -I tools/static/ea-shapes-1219.py game-copy/decompiled [--tuning DIR --clsmap TSV] [--out FILE] [--no-semgrep]

One check per bug shape that produced a real bug this session:
  dead-clamp                    clamped copy computed, raw value still indexes / is returned (FVShoppingRegister)
  computed-unused-multiplier    tuning-derived multiplier local read 0-1 times in a method with sibling arms (werewolf)
  enum-random-includes-sentinel random enum pick whose range reaches None/Any/Count (omni seed Quality.Any)
  name-unit-mismatch            AddAlarm / SimClock / TimeUnit call whose operand name says another unit (vacation)
  actor-only-branch             `x == ...SimA/SimDescriptionA` effect with no B counterpart in the method (LTR)
  gain-mult-on-loss             gain/boost multiplier applied to a delta with no sign check (Nurturing on decay)
  listener-for-unsent-event     EventTypeId listened for but never sent anywhere in code (dead feature)
  tuned-never-read              [Tunable] set by shipped XML but never read; read fields XML never sets, placeholder
                                default (needs --tuning: dir of <fnv64>.xml dumps, --clsmap: fnv64<TAB>class<TAB>file)
  dup-operand-pair              semgrep rules in ea-shapes-1219.semgrep.yml (also enum-random-cast)
Hits are candidates, ranked; confirm each one in the decompiled code.
"""
import collections
import json
import os
import re
import shutil
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SIG = re.compile(r'^\s*(?:\[[^\]]*\]\s*)*(?:(?:public|private|protected|internal|static|override|virtual|sealed|'
                 r'unsafe|extern|abstract|new|async)\s+)+[^;=]*\)\s*(?:where .*)?$|^\s*(?:get|set|add|remove)\s*$')
SENTINEL = re.compile(r'^(None|Any|Count|Invalid|Undefined|Unknown|All|Max\w*|Num\w*|Last|Total|Size|Unset|kNone|'
                      r'Default|Empty|Error)$')


def walk(root):
    for dp, _, fs in os.walk(root):
        for f in sorted(fs):
            if f.endswith('.cs'):
                yield os.path.join(dp, f)


def read(p):
    with open(p, encoding='utf-8-sig', errors='ignore') as fh:
        return fh.read().split('\n')


def methods(lines):
    """(start, end) line spans of method / accessor bodies (ILSpy puts block braces on their own lines)."""
    out, stack = [], []
    for i, l in enumerate(lines):
        s = l.strip()
        if s == '{':
            stack.append((i, i > 0 and bool(SIG.match(lines[i - 1]))))
        elif s in ('}', '};', '},', '});') and stack:
            st, ism = stack.pop()
            if ism and not any(m for _, m in stack):
                out.append((st - 1, i))
    return out


def stmts(lines, a, b):
    """Statements (joined lines ending in ; or a block start) with their first line index."""
    buf, start = [], None
    for i in range(a, b + 1):
        s = lines[i].strip()
        if not s or s.startswith('//'):
            continue
        if start is None:
            start = i
        buf.append(s)
        if s.endswith(';') or s.endswith('{') or s == '}' or s.endswith(')') and s.startswith(('if', 'else', 'while', 'for', 'switch')):
            yield start, ' '.join(buf)
            buf, start = [], None
    if buf:
        yield start, ' '.join(buf)


def wc(text, name):
    return len(re.findall(r'(?<![\w.])' + re.escape(name) + r'(?!\w)', text)) if '.' not in name else \
        len(re.findall(r'(?<!\w)' + re.escape(name) + r'(?!\w)', text))


# ---------------------------------------------------------------- 1 dead-clamp
CLAMPF = r'(?:Math\.(?:Min|Max)|MathUtils\.Clamp|Math\.Clamp|MathHelpers\.Clamp|Clamp)'
DECL = re.compile(r'^(?:(?:int|float|uint|long|double|byte|var)\s+)?(\w+)\s*=\s*(.+);$')


def dead_clamp(path, lines, spans, hits):
    for a, b in spans:
        body = lines[a:b + 1]
        for k, l in enumerate(body):
            m = DECL.match(l.strip())
            if not m:
                continue
            v, rhs = m.group(1), m.group(2).strip()
            raw, clampline = None, None
            mc = re.match(CLAMPF + r'\((.*)\)$', rhs)
            if mc:
                args = [x.strip() for x in re.split(r',(?![^(]*\))', mc.group(1))]
                cands = [x for x in args if re.match(r'^[A-Za-z_][\w.]*(\(\))?$', x) and not x.startswith(('k', 'Math'))
                         and x != v]
                if len(cands) == 1:
                    raw, clampline = cands[0], k
            elif re.match(r'^[A-Za-z_][\w.]*(\(\))?$', rhs) and '.' in rhs:
                for j in range(k + 1, min(k + 7, len(body))):
                    t = body[j].strip()
                    if re.match(r'^if \(' + re.escape(v) + r'\s*[<>]=?', t) or \
                            re.match(r'^' + re.escape(v) + r'\s*=\s*' + CLAMPF + r'\(.*\b' + re.escape(v) + r'\b', t):
                        raw, clampline = rhs, j
                        break
            if not raw:
                continue
            rest = '\n'.join(body[clampline + 1:])
            esc = re.escape(raw)
            idx = re.findall(r'\[\s*' + esc + r'\s*(?:[-+]\s*\w+\s*)?\]', rest) + \
                re.findall(r'(?:GetValue|ElementAt|RemoveAt)\(\s*' + esc + r'\s*\)', rest) + \
                re.findall(r'return\s+' + esc + r'\s*;', rest)
            if not idx:
                continue
            vreads = wc(rest, v) - len(re.findall(r'(?<!\w)' + re.escape(v) + r'\s*=[^=]', rest))
            score = 3 if vreads == 0 else 2 if vreads < len(idx) else 1
            hits.append(('dead-clamp', score, path, a + clampline + 1,
                         f'{v} = clamp({raw}); raw used {len(idx)}x as index/return, {v} read {vreads}x'))


# ---------------------------------------------------- 2 computed-unused-multiplier
TUNE = re.compile(r'(?<![\w])(?:\w+\.)*k[A-Z]\w*|Tuning\.\w+|\.m\w*Tuning\b|\w+\.[A-Z]\w*(?:Multiplier|Modifier|Factor)\b')
MULTNAME = re.compile(r'(?i)mult|modif|factor|scale|ratio|bonus|boost|penalty|rate|slow|speed')
APPLY = re.compile(r'\.(?:SetDecay|ChangeMotive|SetValue|AddMotive|SetMax|AddPoints|ApplyDelta|SetMotiveDecay|'
                   r'UpdateMotive|\w*Multiplier\w*|AddToValue|ModifyMotive|AddBuff)\(|\*=|\+=')


def reads_of(text, v):
    return wc(text, v) - len(re.findall(r'(?<![\w.])' + re.escape(v) + r'\s*[-+*/]?=[^=]', text))


def unused_mult(path, lines, spans, hits):
    for a, b in spans:
        body = lines[a:b + 1]
        text = '\n'.join(body)
        seen = set()
        for k, l in enumerate(body):
            m = re.match(r'^(?:float|double|int)\s+(\w+)(?:\s*=\s*(.+))?;$', l.strip())
            if not m or m.group(1) in seen:
                continue
            v = m.group(1)
            seen.add(v)
            rhss = re.findall(r'(?<![\w.])' + re.escape(v) + r'\s*\*?=\s*([^;=][^;]*);', text)
            tuned_rhs = [r for r in rhss if TUNE.search(r) and (MULTNAME.search(r) or MULTNAME.search(v))]
            if not tuned_rhs:
                continue
            rest = '\n'.join(body[k + 1:])
            reads = reads_of(rest, v)
            # sibling statements: same compound-assignment target, share another factor, but lack v
            stl = [x.strip() for x in body]
            users = [x for x in stl if re.search(r'(?<![\w.])' + re.escape(v) + r'(?!\w)', x) and
                     re.match(r'^[\w.\[\]]+\s*[-+*]=', x)]
            sib = []
            for u in users:
                tgt = re.match(r'^([\w.\[\]]+\s*[-+*]=)', u).group(1)
                facs = set(re.findall(r'\b(num\d+|\w*[Mm]ult\w*)\b', u)) - {v}
                for x in stl:
                    if x.startswith(tgt) and x != u and not re.search(r'(?<![\w.])' + re.escape(v) + r'(?!\w)', x) \
                            and facs & set(re.findall(r'\b(num\d+|\w*[Mm]ult\w*)\b', x)):
                        sib.append(x)
            if sib:
                score, why = 3, f'siblings without it: {sib[0][:70]}'
            elif reads == 0:
                score, why = 3, 'never read'
            elif reads == 1 and len(re.findall(r'^\s*(?:case |else|if \()', text, re.M)) >= 2 and len(APPLY.findall(text)) >= 2:
                score, why = 1, 'read once in a branching method'
            else:
                continue
            hits.append(('computed-unused-multiplier', score, path, a + k + 1,
                         f'{v} <- {tuned_rhs[0][:70]} ; read {reads}x; {why}'))


# ---------------------------------------------- 3 enum-random-includes-sentinel
def enums(files):
    """enum name -> {members}; on a short-name clash the gameplay assemblies win over SimIFace / UI ones."""
    out, rank = collections.defaultdict(dict), {}
    pat = re.compile(r'\benum\s+(\w+)(?:\s*:\s*\w+)?\s*\{([^}]*)\}', re.S)
    for p in files:
        try:
            src = '\n'.join(read(p))
        except OSError:
            continue
        if 'enum ' not in src:
            continue
        prio = 0 if '/Sims3Gameplay' in p or '/Sims3Store' in p else 1
        for m in pat.finditer(src):
            if rank.get(m.group(1), 9) < prio:
                continue
            if rank.get(m.group(1), 9) > prio:
                out[m.group(1)] = {}
            rank[m.group(1)] = prio
            val = -1
            for item in m.group(2).split(','):
                item = re.sub(r'\[[^\]]*\]', '', item).strip()
                if not item:
                    continue
                if '=' in item:
                    n, e = [x.strip() for x in item.split('=', 1)]
                    try:
                        val = int(e, 0)
                    except ValueError:
                        val = out[m.group(1)].get(e.split('.')[-1], val + 1)
                else:
                    n, val = item, val + 1
                out[m.group(1)][n] = val
    return out


def ev(expr, emap, e):
    expr = expr.strip().replace('(int)', '').strip('() ')
    try:
        return int(expr, 0)
    except ValueError:
        pass
    m = re.match(r'^(?:[\w.]*\.)?(\w+)\.(\w+)\s*([-+])?\s*(\d+)?$', expr)
    if m and m.group(1) in emap and m.group(2) in emap[m.group(1)]:
        v = emap[m.group(1)][m.group(2)]
        if m.group(3):
            v += int(m.group(4)) * (1 if m.group(3) == '+' else -1)
        return v
    return None


def enum_random(path, lines, spans, emap, hits):
    for a, b in spans:
        body = lines[a:b + 1]
        text = '\n'.join(body)
        for k, l in enumerate(body):
            for m in re.finditer(r'\((\w+)\)\s*RandomUtil\.GetInt\(([^;]*?)\)(?=[;),\s])', l):
                e, args = m.group(1), [x.strip() for x in m.group(2).split(',')]
                if e not in emap or e in ('int', 'float', 'uint'):
                    continue
                lo, hi = (0, ev(args[0], emap, e)) if len(args) == 1 else (ev(args[0], emap, e), ev(args[1], emap, e))
                if lo is None or hi is None:
                    hits.append(('enum-random-includes-sentinel', 1, path, a + k + 1, f'({e}) GetInt({m.group(2)}) range unresolved'))
                    continue
                bad = [n for n, v in emap[e].items() if lo <= v <= hi and SENTINEL.match(n)]
                if bad and not re.search(r'(?:==|!=)\s*' + e + r'\.(?:' + '|'.join(bad) + r')\b', text):
                    hits.append(('enum-random-includes-sentinel', 3, path, a + k + 1,
                                 f'({e}) GetInt [{lo},{hi}] includes {",".join(bad)}'))
            mg = re.search(r'Enum\.GetValues\(typeof\((\w+)\)\)', l)
            if mg and re.search(r'RandomUtil|GetRandom', '\n'.join(body[k:k + 12])):
                e = mg.group(1)
                bad = [n for n in emap.get(e, {}) if SENTINEL.match(n)]
                filt = re.search(e + r'\.(?:' + '|'.join(bad or ['__']) + r')\b', '\n'.join(body[k:k + 25]))
                if bad and not filt:
                    hits.append(('enum-random-includes-sentinel', 3, path, a + k + 1,
                                 f'random over Enum.GetValues({e}) incl. {",".join(bad)}, no filter'))


# --------------------------------------------------------- 4 name-unit-mismatch
UNITWORD = re.compile(r'(?<![\w.])((?:\w+\.)*(\w*?(Minute|Hour|Day|Week|Second)s?\w*))(?!\w)')
UNITS = {'Minute': 'Minutes', 'Hour': 'Hours', 'Day': 'Days', 'Week': 'Weeks', 'Second': 'Seconds'}
UNITOK = re.compile(r'(?i)per|ofday|dayofweek|dayof|hourof|timeofday|dayspassed|daysof|untilhour|weekday|'
                    r'^(?:SimClock|TimeUnit|Day|Days|Hours?|Minutes?)$|birthday|daycare|daydream|today|holiday|'
                    r'sunday|monday|tuesday|wednesday|thursday|friday|saturday|someday|dayshift|midday|everyday|'
                    r'daytime|daylight|startHour|endHour|hourToStart|Hours?Of|CurrentTime|weekend|secondary|'
                    r'second(?:Sim|Actor|Target|Object|Item|Pass|Hand|Slot|Phase|Option|State|Line|Name|Pose)')


def split_args(s, start):
    """Top-level comma-split argument list of the call whose '(' is at s[start]; returns (args, end)."""
    depth, cur, out = 0, '', []
    for j in range(start, len(s)):
        c = s[j]
        if c in '([{':
            depth += 1
            if depth == 1:
                continue
        elif c in ')]}':
            depth -= 1
            if depth == 0:
                out.append(cur.strip())
                return out, j
        elif c == ',' and depth == 1:
            out.append(cur.strip())
            cur = ''
            continue
        cur += c
    return out, len(s)


CONVERTED = r'\s*[*/]\s*(?:24|60|1440|7)(?:\.0)?f?\b'


def unit_mismatch(expr, tu):
    expr = re.sub(r'"[^"]*"', '', expr)
    for m in UNITWORD.finditer(expr):
        full, name, w = m.group(1), m.group(2), m.group(3)
        if UNITOK.search(name) or UNITS[w] == tu:
            continue
        tail = expr[m.end():]
        if re.match(r'\s*\(', tail) or re.match(CONVERTED, tail) or re.search(r'[*/]\s*(?:24|60|1440)(?:\.0)?f?\s*$', expr[:m.start()]):
            continue  # a call (its return unit is not the name's) or an explicit conversion
        return name
    return None


def name_unit(path, lines, spans, hits):
    for a, b in spans:
        for i, s in stmts(lines, a, b):
            if 'TimeUnit.' not in s:
                continue
            for m in re.finditer(r'\b(AddAlarm\w*|ConvertToTicks|ConvertFromTicks|ElapsedTime\w*)\s*\(', s):
                args, end = split_args(s, m.end() - 1)
                tus = [re.match(r'^TimeUnit\.(\w+)$', x) for x in args]
                k = next((n for n, t in enumerate(tus) if t), None)
                if k is None:
                    continue
                tu = tus[k].group(1)
                fn = m.group(1)
                if fn.startswith(('AddAlarm', 'ConvertToTicks')):
                    exprs = args[:k]  # the time operand(s) before the unit
                else:
                    # ElapsedTime / ConvertFromTicks return a value in tu: check what it is compared with or added to
                    exprs = [re.split(r'[;&|)]', s[end + 1:])[0]] if re.match(r'\s*[<>+\-]=?', s[end + 1:]) else []
                for e in exprs:
                    if re.match(r'^\w+$', e) and not UNITWORD.match(e):
                        # a bare local: check the right-hand sides it was assigned from in this method
                        e = ' + '.join(re.findall(r'(?<![\w.])' + e + r'\s*[-+*/]?=\s*([^;]+);', '\n'.join(lines[a:i + 1]))[-3:])
                    name = unit_mismatch(e, tu)
                    if name:
                        score = 3 if fn.startswith('AddAlarm') or fn.startswith('Elapsed') else 2
                        hits.append(('name-unit-mismatch', score, path, i + 1,
                                     f'{name} used as TimeUnit.{tu} in {fn}: {s[:140]}'))
                        break


# -------------------------------------------------------- 5 actor-only-branch
AB = re.compile(r'==\s*((?:[\w.]*\.)?(m?(?:SimDescription|Sim|Actor|Desc)A))\b|\b((?:[\w.]*\.)?(m?(?:SimDescription|Sim|Actor|Desc)A))\s*==')


def actor_only(path, lines, spans, hits):
    for a, b in spans:
        text = '\n'.join(lines[a:b + 1])
        if not AB.search(text):
            continue
        for k in range(a, b + 1):
            l = lines[k].strip()
            if not l.startswith(('if', 'else if')):
                continue
            m = AB.search(l)
            if not m:
                continue
            nameA = m.group(2) or m.group(4)
            nameB = nameA[:-1] + 'B'
            if re.search(r'(?<!\w)' + re.escape(nameB) + r'(?!\w)', text):
                continue
            blk = '\n'.join(lines[k + 1:k + 10])
            effect = re.search(r'\*=|\+=|AddBuff|Multiplier|Liking|AddPoints|UpdateLiking|ChangeMotive|-=', blk)
            hits.append(('actor-only-branch', 3 if effect else 1, path, k + 1,
                         f'branch on {nameA}, no {nameB} in method: {l[:110]}'))


PAIR = re.compile(r'(\w+)\.(Has\w*|Is\w*)\(([\w.]+)\)\s*(?:\|\||&&)\s*(\w+)\.\2\(\3\)')


def one_sided(path, lines, spans, hits):
    """The method checks some traits on both Sims (a.HasElement(X) || b.HasElement(X)); flag a check on one side only."""
    for a, b in spans:
        text = '\n'.join(lines[a:b + 1])
        pairs = {(m.group(1), m.group(4), m.group(2)) for m in PAIR.finditer(text) if m.group(1) != m.group(4)}
        if not pairs:
            continue
        for r1, r2, meth in pairs:
            for k in range(a, b + 1):
                l = lines[k].strip()
                if not l.startswith(('if', 'else if')):
                    continue
                for side, other in ((r1, r2), (r2, r1)):
                    for m in re.finditer(r'(?<![\w.])' + side + r'\.' + meth + r'\(([\w.]+)\)', l):
                        arg = m.group(1)
                        if re.search(r'(?<![\w.])' + other + r'\.' + re.escape(meth) + r'\(' + re.escape(arg) + r'\)', text):
                            continue
                        blk = '\n'.join(lines[k + 1:k + 6])
                        if re.search(r'\*=|\+=|-=|\* \w+|AddBuff', blk):
                            hits.append(('actor-only-branch', 2, path, k + 1,
                                         f'{side}.{meth}({arg}) only, though the method checks {r1}/{r2} symmetrically: {l[:100]}'))


# -------------------------------------------------------- 6 gain-mult-on-loss
GAIN = re.compile(r'(?i)(gain|boost|increase|faster|nurtur|bonus|positive|improve|learn)\w*(mult|modif|factor|scale|rate)|'
                  r'(mult|modif|factor|scale)\w*(gain|boost|increase|faster|positive)')
DELTA = re.compile(r'(?i)delta|change|decay|amount|diff|^num\d*$|value')


def sign_guarded(lines, a, k):
    """True when line k sits inside an if/else whose condition tests a sign (x > 0f, a bool set from one, IsPositive)."""
    signb = set(re.findall(r'bool\s+(\w+)\s*=\s*[^;]*[<>]=?\s*0f?\s*;', '\n'.join(lines[a:k])))
    stack, prev = [], ''
    for i in range(a, k):
        s = lines[i].strip()
        if s == '{':
            stack.append(prev)
        elif s.startswith('}') and stack:
            stack.pop()
        if s and s not in ('{', '}'):
            prev = s
    for c in stack:
        if re.search(r'[<>]=?\s*0f?\b|IsPositive|IsNegative', c) or any(re.search(r'\b' + x + r'\b', c) for x in signb):
            return True
    return False


def gain_loss(path, lines, spans, hits):
    for a, b in spans:
        for k in range(a, b + 1):
            l = lines[k].strip()
            m = re.match(r'^(\w+)\s*\*=\s*(.+);$', l) or re.match(r'^(?:float\s+)?(\w+)\s*=\s*\w+\s*\*\s*(.+);$', l)
            if not m:
                continue
            d, mult = m.groups()
            if not GAIN.search(mult) or not DELTA.search(d):
                continue
            if sign_guarded(lines, a, k):
                continue
            ctx = '\n'.join(lines[max(a, k - 8):k + 1])
            if re.search(r'(?<!\w)\w*\s*[<>]=?\s*0f?\b|Math\.(?:Max|Abs)\(|IsPositive|> 0', ctx):
                continue
            hits.append(('gain-mult-on-loss', 2, path, k + 1, f'{d} *= {mult[:80]} with no sign check'))


# ------------------------------------------------- 7 listener-for-unsent-event
def listeners(files_text, hits):
    lis = collections.defaultdict(list)
    other = collections.Counter()
    for p, lines in files_text:
        for i, l in enumerate(lines):
            if 'EventTypeId.' not in l:
                continue
            ids = re.findall(r'EventTypeId\.(\w+)', l)
            isl = re.search(r'AddListener|EventListener\(|new \w*Listener\w*\(|\.Listen\w*\(|ListenForEvent', l)
            for x in ids:
                if isl:
                    lis[x].append((p, i + 1))
                elif not re.search(r'case EventTypeId\.' + x + r'\s*:|==\s*EventTypeId\.' + x + r'|!=\s*EventTypeId\.' + x, l):
                    other[x] += 1
    return lis, other


# ----------------------------------------------------- 8 tuned-never-read
def tuned(root, files_text, tdir, clsmap, words, hits):
    byfile = collections.defaultdict(set)
    for line in open(clsmap, encoding='utf-8'):
        parts = line.rstrip('\n').split('\t')
        if len(parts) < 3:
            continue
        h, _, f = parts[:3]
        x = os.path.join(tdir, h + '.xml')
        if not os.path.exists(x):
            continue
        src = open(x, encoding='utf-8-sig', errors='ignore').read()
        m = re.search(r'<Current_Tuning>(.*?)</Current_Tuning>', src, re.S)
        if m:
            byfile[f] |= set(re.findall(r'^\s{4}<(\w+)[\s>/]', m.group(1), re.M))
    for p, lines in files_text:
        rel = os.path.relpath(p, root)
        if rel not in byfile:
            continue
        xmln = byfile[rel]
        for i, l in enumerate(lines):
            if '[Tunable' not in l:
                continue
            for j in range(i, min(i + 4, len(lines))):
                m = re.match(r'^\s*(?:public|private|protected|internal)?\s*(?:static\s+)?(?:readonly\s+)?[\w.<>\[\], ]+?\s+(k?\w+)\s*(=\s*(.+))?;\s*$', lines[j])
                if m and not lines[j].strip().startswith('['):
                    break
            else:
                continue
            name, init = m.group(1), (m.group(3) or '').strip()
            n = words.get(name, 0)
            if name in xmln and n <= 1:
                hits.append(('tuned-never-read', 3, p, j + 1, f'{name} set by shipped XML, never read in code'))
            elif name not in xmln and n >= 2 and re.match(r'^(0|0f|0\.0f?|null|)$', init):
                hits.append(('tuned-never-read', 1, p, j + 1, f'{name} read ({n - 1}x) but XML never sets it; default "{init or "unset"}"'))


def xml_values(tdir):
    """tunable name -> set of shipped values (scalar `value=` attributes) over every dumped tuning XML."""
    out = collections.defaultdict(set)
    for f in os.listdir(tdir):
        if f.endswith('.xml'):
            src = open(os.path.join(tdir, f), encoding='utf-8-sig', errors='ignore').read()
            for n, v in re.findall(r'<(k\w+) value="([^"]*)"', src):
                try:
                    out[n].add(float(v.rstrip('fF')))
                except ValueError:
                    pass
    return out


def roll_scale(path, lines, spans, xv, hits):
    """A 0-100 roll (GetFloat(100f), GetFloat(1f, 100f), GetInt(100)) compared with tunables shipped on a 0-1 scale
    (Political.PoliticalTakeARisk: GetFloat(1, 100) < kChanceRiskOutcome1 = 0.1, so only the last outcome ever runs)."""
    for a, b in spans:
        for k in range(a, b + 1):
            m = re.search(r'(?:float|int)\s+(\w+)\s*=\s*(?:\(float\))?RandomUtil\.(?:GetFloat|GetInt)\(\s*(?:(?:0|1)(?:\.0)?f?\s*,\s*)?(?:100|99)(?:\.0)?f?\s*\)', lines[k])
            if not m:
                continue
            v = m.group(1)
            cmp_ = []
            for j in range(k + 1, min(b, k + 30)):
                for c in re.finditer(r'(?<![\w.])' + v + r'\s*[<>]=?\s*([^;&|)]+)', lines[j]):
                    cmp_ += re.findall(r'\b(k[A-Z]\w*)\b', c.group(1))
            vals = {n: xv.get(n) for n in cmp_ if xv.get(n)}
            if vals and all(max(x) <= 1.0 for x in vals.values()):
                hits.append(('roll-scale-mismatch', 3, path, k + 1,
                             f'{v} rolled 0-100, compared with {", ".join(f"{n}={sorted(x)}" for n, x in vals.items())[:120]}'))


def run_semgrep(root, hits):
    if not shutil.which('semgrep'):
        return
    cfg = os.path.join(HERE, 'ea-shapes-1219.semgrep.yml')
    r = subprocess.run(['semgrep', '--metrics=off', '--quiet', '--no-git-ignore', '-j', '4', '--json', '--config', cfg,
                        '--include', '*.cs', root], capture_output=True, text=True)
    try:
        d = json.loads(r.stdout)
    except ValueError:
        return
    for x in d.get('results', []):
        cid = x['check_id'].split('.')[-1]
        if cid not in ('dup-operand-pair',):
            continue  # the Python checks cover the other semgrep ids with sentinel / read-count filters
        p = x['path']
        ln = x['start']['line']
        try:
            txt = read(p)[ln - 1].strip()
        except (OSError, IndexError):
            txt = ''
        if re.search(r'\b(\w+)\(\)\s*(\|\||&&)\s*\1\(\)', txt):
            continue
        terms = [re.sub(r'\s+', '', t).strip('()!') for t in re.split(r'\|\||&&|(?<!\|)\|(?!\|)', re.sub(r'^(?:else\s+)?(?:if|while|return)\b', '', txt))]
        if len(terms) == len(set(terms)):
            continue  # semgrep unified two different literals; keep only a textual duplicate
        hits.append((cid, 2, p, ln, txt[:140]))


def main(argv):
    args = [a for a in argv if not a.startswith('--')]
    opts = dict(zip(argv, argv[1:]))
    root = args[0] if args else os.path.join(HERE, '..', '..', 'game-copy', 'decompiled')
    out = opts.get('--out')
    files = list(walk(root))
    files_text = [(p, read(p)) for p in files]
    words = collections.Counter()
    for _, lines in files_text:
        words.update(re.findall(r'\b[A-Za-z_]\w*\b', '\n'.join(lines)))
    emap = enums(files)
    hits = []
    for p, lines in files_text:
        sp = methods(lines)
        dead_clamp(p, lines, sp, hits)
        unused_mult(p, lines, sp, hits)
        enum_random(p, lines, sp, emap, hits)
        name_unit(p, lines, sp, hits)
        actor_only(p, lines, sp, hits)
        one_sided(p, lines, sp, hits)
        gain_loss(p, lines, sp, hits)
    lis, other = listeners(files_text, hits)
    for x, where in sorted(lis.items()):
        if other[x] == 0:
            hits.append(('listener-for-unsent-event', 2, where[0][0], where[0][1],
                         f'EventTypeId.{x}: {len(where)} listener(s), never sent in code'))
    if '--tuning' in opts:
        xv = xml_values(opts['--tuning'])
        for p, lines in files_text:
            roll_scale(p, lines, methods(lines), xv, hits)
    if '--tuning' in opts and '--clsmap' in opts:
        tuned(root, files_text, opts['--tuning'], opts['--clsmap'], words, hits)
    if '--no-semgrep' not in argv:
        run_semgrep(root, hits)
    hits = sorted(set(hits))
    cnt = collections.Counter(h[0] for h in hits)
    rows = ['# ea-shapes-1219 hits', '', '| rule | hits | score 3 |', '|---|---|---|']
    for r, n in sorted(cnt.items()):
        rows.append(f'| {r} | {n} | {sum(1 for h in hits if h[0] == r and h[1] == 3)} |')
    for r in sorted(cnt):
        rows += ['', f'## {r}']
        for h in sorted((h for h in hits if h[0] == r), key=lambda h: (-h[1], h[2], h[3])):
            rows.append(f'- [{h[1]}] {os.path.relpath(h[2], root)}:{h[3]} {h[4]}')
    text = '\n'.join(rows) + '\n'
    if out:
        with open(out, 'w', encoding='utf-8') as fh:
            fh.write(text)
    else:
        sys.stdout.write(text)
    return 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))
