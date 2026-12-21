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
  same-tunable-two-kinds        helper(kindA, kX) + helper(kindB, kX): the second kind's tunable unused (semgrep; Natural Cook metric)
Round 2 (siblings of real bugs; field defaults, TunableComments and per-class shipped XML scope each tunable):
  roll-scale-mismatch           0-100 roll vs 0-1 chance or the reverse, RandomChance(0-1) / RandomChance01(1-100) (Take a Risk)
  noncumulative-buckets         if / else-if over one roll with raw (not cumulative) thresholds that make a full split
  inverted-clamp                Clamp(x, max, min), Math.Max(x, kMax*) / Math.Min(x, kMin*), clamp result discarded
  int-division-to-float         int / int stored or used as float (percent, ratio, average)
  outcome-key-swap              both branches show the same success / fail text or buff, or a Fail key under a success test
  wrong-desc-trait              trait checked on the actor, effect only on the target (or the reverse), named alike
  timeout-unit                  Hours / Days field passed as a buff timeout (sim minutes); SimClock hour fields vs minutes
  double-apply                  a multiplier twice in one value, or in a helper's return and again at its call site
  flag-test-bugs                (x & multi-bit) == mask, `x != null & x.` (no short circuit), `(x | A) != 0` (semgrep)
  localized-compare             localized / display name compared with a literal or ToString() (Money Tree journal row)
  off-by-one-level              level > kMax*Level, level == Max - 1, loops `<= n` over n = list.Count (gaps of
                                loop-le-count / level-gt-max in ea-gameplay-logic.semgrep.yml)
Round 3 (EP5/EP7 hunt):
  mixed-scale-sum               a 0-1 tunable added to a sum of percent tunables (MagicWand.SuccessChance full-moon row)
Round 4 (EP8 / stuff-pack hunt):
  static-array-alias-write      `T[] a = kTunable;` then `a[i] = ...` in the same method: writes the shared static
                                array for the rest of the session (Seasons lightning strike weights, fairy gift weights)
  cumulative-elapsed-decrement  `x -= (now - start).Minute` or `x -= ElapsedTime(.., start)` in a loop callback
                                whose start stamp is never moved: subtracts the running total each tick (HalfPipe turn)
Round 5 (angles-C 1221):
  claim-then-partial-release    `X.F = Actor;` then early returns where some release `X.F = null` and one does not:
                                the claim stays and the object's Test refuses every Sim (SkeeBall PlaySkeeBall.Run
                                WaitForTurn return, docs/2310)
Round 6 (angles-D 1221):
  reset-unsafe-flag             `Target.F = true;` (F named like *Being*/*Using*/*ing) in a Run, a Test in the file refuses on
                                `target.F`, and no Cleanup / DoReset / OnReset / finally in the file sets it back: a reset or
                                exception mid-Run keeps the saved flag and the object is refused for good (ChocolateFountain
                                CleanOut, docs/2325)
  inverted-retry-loop           `do { n--; ok = X(); if (!ok) Sleep(..); } while (ok && n > 0);`: loops on success, gives
                                up on the first failure (KissingBooth AttendToKissingBooth.Run route retry)
Round 7 (angles-E 1221):
  sim-alarm-only-release        `mF = sim;` next to `sim.AddAlarm*(.., Cb, ..)`, and `mF = null` only inside Cb: the alarm
                                dies with the Sim (AlarmManager.OnDispose), so a Sim leaving the world keeps the claim
                                (BeekeepingBox mCurrentAttackTarget, docs/2345)
Round 8 (angles-F 1221):
  sim-alarm-only-release-method same as above, but the alarm is armed anywhere in the method that stores the Sim (a later
                                branch, often on the Sim's second use), so the +-4 line window misses it; also matches a
                                Sim reset (DeleteOnReset alarm) leaving the claim and the handle set
                                (GumballMachine mGumballUser / mRepeatingGumballUser, docs/2390)
Round 9 (angles-G 1221):
  desc-handle-sim-alarm         `mH = <sim>.AddAlarm*(..)` stored on saved SimDescription-level data (manager, skill,
                                career) while the alarm belongs to the Sim object, and `mH == AlarmHandle.kInvalidHandle`
                                gates a re-arm: the Sim object is re-created (despawn, trip) and the handle stays set, so
                                the re-arm never runs (HealthManager sick check / incubation, PrivateEye case calls,
                                docs/2410; CelebrityManager deflect cooldown, docs/2163)
  uselist-count-reset           AddToUseList / RemoveFromUseList overridden to keep a count, and DoReset does not undo it:
                                GameObject.DoReset clears the use list without RemoveFromUseList (MusicBox lot count,
                                docs/2411)
Round 10 (angles-H 1221):
  occupation-handle-dispose     a career / skill (`: ActiveCareer`, `: Career`, `: Occupation`, `: Skill`) keeps `mH =
                                <local Sim>.AddAlarm*(..)` (ownerSim / createdSim, which round 9 misses), gates on
                                `mH == kInvalidHandle`, and its OnDispose (run when the Sim object goes) never clears mH,
                                directly or through a method it calls (ActiveFireFighter thank-you / return-to-station,
                                docs/2410)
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
                        val = int(re.sub(r'(?<=[0-9a-fA-F])[uUlL]+$', '', e), 0)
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


# ================================================================ round 2 (2026-12-19, siblings of real bugs)
NUM = r'-?\d+(?:\.\d+)?'
FIELD = re.compile(r'^\s*(?:(?:public|private|protected|internal|static|readonly|const)\s+)+(float|int|uint|double|long|short|byte)\s+'
                   r'(\w+)\s*(?:=\s*(' + NUM + r')[fFdDuUlL]?\s*)?;\s*$')
RANGE01 = re.compile(r'(?i)(?:range|between|from)?\s*:?\s*0(?:\.0)?f?\s*(?:-|to|\.\.)\s*1(?:\.0)?f?(?![\d.])')
RANGE100 = re.compile(r'(?i)0(?:\.0)?f?\s*(?:-|to|\.\.)\s*100(?![\d.])|percent|\b\d+\s*%')


FLTPROP = re.compile(r'^\s*(?:(?:public|private|protected|internal|static|virtual|override|abstract|sealed)\s+)+(?:float|double)\s+(\w+)\s*(?:=>|\{|$|=|;)')
INTPROP = re.compile(r'^\s*(?:(?:public|private|protected|internal|static|virtual|override|abstract|sealed)\s+)+(?:int|uint|long|short|byte)\s+(\w+)\s*(?:=>|\{|$)')


def field_info(files_text):
    """field name -> {'vals': {default numbers}, 'cmt': TunableComment text, 'type': {decl types}} over all files."""
    info = collections.defaultdict(lambda: {'vals': set(), 'cmt': '', 'type': set(), 'files': set()})
    for p, lines in files_text:
        for i, l in enumerate(lines):
            pm = INTPROP.match(l)
            if pm:
                info['__intprop__'].setdefault('names', set()).add(pm.group(1))
            fm = FLTPROP.match(l)
            if fm:
                info['__fltprop__'].setdefault('names', set()).add(fm.group(1))
            m = FIELD.match(l)
            if not m:
                a = re.match(r'^\s*(?:(?:public|private|protected|internal|static|readonly)\s+)+[\w.<>\[\], ]+?\[\]\s+(\w+)\s*[=;]', l)
                if a:
                    info[(p, a.group(1))]['files'].add(p)  # array field: declared here, values from this class's XML only
                continue
            for d in (info[m.group(2)], info[(p, m.group(2))]):
                d['type'].add(m.group(1))
                d['files'].add(p)
                if m.group(3) is not None:
                    d['vals'].add(float(m.group(3)))
                for j in range(max(0, i - 4), i):
                    c = re.search(r'TunableComment\("([^"]*)"', lines[j])
                    if c:
                        d['cmt'] += ' ' + c.group(1)
    return info


def xml_by_file(root, tdir, clsmap, xv):
    """Add (scanned file path, tunable) -> shipped values, through the fnv64 -> class -> file map."""
    for line in open(clsmap, encoding='utf-8'):
        parts = line.rstrip('\n').split('\t')
        x = os.path.join(tdir, parts[0] + '.xml') if len(parts) >= 3 else ''
        if x and os.path.exists(x):
            for n, v in re.findall(r'<(k\w+) value="([^"]*)"', open(x, encoding='utf-8-sig', errors='ignore').read()):
                for y in v.split(','):
                    try:
                        xv.setdefault((os.path.join(root, parts[2]), n), set()).add(float(y.strip().rstrip('fF')))
                    except ValueError:
                        pass
    xv['__per_file__'] = True


def scale_of(name, info, xv, path=None):
    """'01' (a 0-1 chance), '100' (a 0-100 chance) or None, from the TunableComment, then code defaults + shipped XML.
    A field declared in the scanned file wins over same-named fields elsewhere; XML values come from that file's class
    when the --clsmap map is given (xv[(path, name)]), else from every dump."""
    if path and (path, name) in info:
        d = info[(path, name)]
        xs = xv.get((path, name), set()) if xv.get('__per_file__') else xv.get(name, set())
    else:
        d = info.get(name)
        if d and len(d['files']) > 1:
            return None, ''  # ambiguous short name
        xs = xv.get(name, set())
    cmt = d['cmt'] if d else ''
    if RANGE01.search(cmt) and not RANGE100.search(cmt):
        return '01', f'comment "{cmt.strip()[:40]}"'
    if re.search(r'(?i)0\s*(?:-|to)\s*100(?![\d.])', cmt):
        return '100', f'comment "{cmt.strip()[:40]}"'
    vals = set(d['vals']) if d else set()
    vals |= xs
    vals.discard(0.0)
    if not vals:
        return None, ''
    if all(0 < v < 1 for v in vals):
        return '01', f'values {sorted(vals)[:4]}'
    if all(1 < v <= 100 for v in vals):
        return '100', f'values {sorted(vals)[:4]}'
    return None, ''


R100 = (r'RandomUtil\.(?:GetFloat|GetInt|GetDouble)\(\s*(?:(?:0|1)(?:\.0)?[fd]?\s*,\s*)?(?:100|101|99)(?:\.0)?[fd]?\s*\)'
        r'|RandomUtil\.GetFloat\(\s*1(?:\.0)?f?\s*\)\s*\*\s*100(?:\.0)?f?')
R01 = r'RandomUtil\.(?:GetFloat|GetDouble)\(\s*(?:0(?:\.0)?[fd]?\s*,\s*)?1(?:\.0)?[fd]?\s*\)(?!\s*\*)'
CHANCE_NAME = re.compile(r'(?<![\w])(?:[\w]+\.)*(k[A-Z]\w*|\w*Chance\w*|\w*Odds\w*|\w*Percent\w*)\b(?!\s*\()')
SCALED = re.compile(r'[*/]\s*100(?:\.0)?f?|100(?:\.0)?f?\s*\*|\*\s*0\.01')


def cmp_names(text, v):
    """tunable-ish names compared with v (either side) in text."""
    out = []
    for c in re.finditer(r'(?<![\w.])' + re.escape(v) + r'\s*[<>]=?\s*([^;&|?]+)', text):
        rhs = c.group(1)
        if not SCALED.search(rhs):
            out += [m.group(1) for m in CHANCE_NAME.finditer(rhs)]
    for c in re.finditer(r'([\w.]+(?:\s*[*+]\s*[\w.]+)*)\s*[<>]=?\s*' + re.escape(v) + r'(?!\w)', text):
        if not SCALED.search(c.group(1)):
            out += [m.group(1) for m in CHANCE_NAME.finditer(c.group(1))]
    return out


def roll_scale(path, lines, spans, info, xv, hits):
    """Roll scale vs chance scale (Political.PoliticalTakeARisk: GetFloat(1, 100) < kChanceRiskOutcome1 = 0.1, "Range:0-1f").
    0-100 roll vs 0-1 chance, 0-1 roll vs 1-100 chance, RandomChance(0-1 chance), RandomChance01(1-100 chance)."""
    for a, b in spans:
        for k in range(a, b + 1):
            l = lines[k]
            checks = []
            for rx, roll in ((R100, '100'), (R01, '01')):
                for m in re.finditer(r'(?:float|int|double|var)\s+(\w+)\s*=\s*(?:\((?:float|int)\))?(?:' + rx + r')\s*;', l):
                    checks.append((roll, m.group(1), '\n'.join(lines[k + 1:min(b, k + 40) + 1])))
                for m in re.finditer(r'(?:' + rx + r')', l):
                    checks.append((roll, '\x00', l[:m.start()] + '\x00' + l[m.end():]))
            for m in re.finditer(r'RandomUtil\.RandomChance(01)?\(', l):
                arg = ' '.join(split_args(l, m.end() - 1)[0])
                if SCALED.search(arg):
                    continue
                want = '01' if m.group(1) else '100'
                for n in [x.group(1) for x in CHANCE_NAME.finditer(arg)]:
                    sc, why = scale_of(n, info, xv, path)
                    if sc and sc != want:
                        hits.append(('roll-scale-mismatch', 3, path, k + 1,
                                     f'RandomChance{m.group(1) or ""}({n}) takes 0-{"1" if want == "01" else "100"}, {n} is 0-{"1" if sc == "01" else "100"} ({why})'))
                        break
            for roll, v, text in checks:
                bad = []
                for n in cmp_names(text, v):
                    sc, why = scale_of(n, info, xv, path)
                    if sc and sc != roll:
                        bad.append(f'{n} ({why})')
                if bad:
                    hits.append(('roll-scale-mismatch', 3, path, k + 1,
                                 f'0-{"100" if roll == "100" else "1"} roll {"" if v == chr(0) else v + " "}compared with {", ".join(bad)[:140]}'))


# ------------------------------------------------------- 10 noncumulative-buckets
def num_of(expr, info, xv):
    expr = expr.strip().rstrip(')').strip()
    if re.fullmatch(NUM + r'f?', expr):
        return float(expr.rstrip('f'))
    n = expr.split('.')[-1]
    vals = set((info.get(n) or {'vals': set()})['vals']) | xv.get(n, set())
    return max(vals) if len(vals) == 1 else None


def buckets(path, lines, spans, info, xv, hits):
    """if / else-if chain over one roll (`r < a` ... `r < b`) whose thresholds are not cumulative, cumulative twice
    (`r -= a` and `r < a + b`), or cumulative past the roll range (later outcomes unreachable)."""
    for a, b in spans:
        text = lines[a:b + 1]
        for k, l in enumerate(text):
            m = re.search(r'(?:float|int|double)\s+(\w+)\s*=\s*(?:\((?:float|int)\))?RandomUtil\.(GetFloat|GetInt|GetDouble)\(([^;]*)\)\s*;', l)
            if not m:
                continue
            v, rng = m.group(1), [x.strip().rstrip('fd') for x in m.group(3).split(',')][-1]
            try:
                rng = float(rng)
            except ValueError:
                rng = None
            ths, decs = [], 0
            for j in range(k + 1, min(len(text), k + 80)):
                s = text[j].strip()
                if re.match(r'(?:float|int|double)?\s*' + v + r'\s*=[^=]', s):
                    break
                if ths and re.match(v + r'\s*-=', s):
                    decs += 1  # r -= a between bucket tests (a modifier before the first test is not a bucket)
                c = re.match(r'(?:else\s+)?if\s*\(\s*' + v + r'\s*<=?\s*(.+)\)$', s) or \
                    re.match(r'(?:else\s+)?if\s*\(\s*(.+?)\s*>=?\s*' + v + r'\s*\)$', s)
                if c and not re.search(r'&&|\|\|', c.group(1)):
                    ths.append((j, c.group(1).strip()))
            if len(ths) < 2:
                continue
            exprs = [t for _, t in ths]
            plain = all(re.fullmatch(r'[\w.]+', e) for e in exprs)
            vals = [num_of(e, info, xv) for e in exprs]
            where = path, a + ths[0][0] + 1
            if plain and len(set(exprs)) == len(exprs) and all(x is not None for x in vals):
                if decs:
                    continue  # r -= a between tests: plain thresholds are the right shape
                if any(y < x for x, y in zip(vals, vals[1:])):
                    hits.append(('noncumulative-buckets', 3, *where, f'{v} < {exprs} with values {vals}: a later bucket is '
                                 f'smaller than an earlier one, so it never runs (not cumulative)'))
                else:
                    pre = re.sub(r'\d+$', '', exprs[0].split('.')[-1])
                    sib = sorted({n for n in info if isinstance(n, str) and n.startswith(pre) and re.fullmatch(pre + r'\d+', n)} - {e.split('.')[-1] for e in exprs})
                    tot = sum(vals) + sum(num_of(n, info, xv) or 0 for n in sib)
                    if pre and any(abs(tot - f) < 0.02 * f for f in (1.0, 100.0)):
                        hits.append(('noncumulative-buckets', 3, *where, f'{v} < {exprs}{" + " + str(sib) if sib else ""}: values '
                                     f'{vals} sum to {tot:g} (a full split) but are tested raw, not cumulatively'))
            elif decs and any('+' in e for e in exprs):
                hits.append(('noncumulative-buckets', 3, *where, f'{v} -= ... and cumulative thresholds {exprs[:3]}: counted twice'))
            if rng and all(x is not None for x in vals) and len(vals) >= 2 and vals[0] >= rng:
                hits.append(('noncumulative-buckets', 2, *where, f'first threshold {exprs[0]}={vals[0]} >= roll range {rng}: later buckets unreachable'))


# ------------------------------------------------------------ 11 inverted-clamp
def inv_clamp(path, lines, spans, hits):
    for i, l in enumerate(lines):
        s = l.strip()
        for m in re.finditer(r'Math\.(Max|Min)\(([^(),]+),\s*([^(),]+)\)', s):
            f, x, y = m.groups()
            for p, q in ((x, y), (y, x)):
                nm = q.split('.')[-1]
                if f == 'Max' and re.match(r'(?i)k?max(?!imumMin)', nm) and not re.match(r'(?i)k?max\w*min', nm) or \
                        f == 'Min' and re.match(r'(?i)k?min(?!ute)', nm) and not re.match(r'(?i)k?min\w*max', nm):
                    hits.append(('inverted-clamp', 2, path, i + 1, f'Math.{f}(.., {q}) caps the wrong way: {s[:120]}'))
                    break
        for m in re.finditer(r'(?:MathUtils|MathHelpers|Math)\.Clamp\(', s):
            args, _ = split_args(s, m.end() - 1)
            if len(args) == 3:
                lo, hi = args[1].split('.')[-1], args[2].split('.')[-1]
                if re.search(r'(?i)max|high|upper', lo) and re.search(r'(?i)min|low|lower', hi) or \
                        re.fullmatch(NUM + r'f?', lo) and re.fullmatch(NUM + r'f?', hi) and float(lo.rstrip('f')) > float(hi.rstrip('f')):
                    hits.append(('inverted-clamp', 3, path, i + 1, f'Clamp(value, {args[1]}, {args[2]}): low/high swapped: {s[:120]}'))
        if re.match(r'(?:MathUtils|MathHelpers|Math)\.(?:Clamp|Min|Max)\(.*\);$', s):
            hits.append(('inverted-clamp', 3, path, i + 1, f'clamp result discarded: {s[:120]}'))


# ------------------------------------------------------- 12 int-division-to-float
INTT = r'(?:int|uint|long|short|byte)'
FLT_HINT = re.compile(r'(?i)percent|ratio|average|avg|fraction|frac|pct|mean|progress|chance|rate|portion|share')


def int_div(path, lines, spans, info, hits):
    for a, b in spans:
        body = '\n'.join(lines[a:b + 1])
        ints = set(re.findall(r'\b' + INTT + r'\s+(\w+)\s*(?:[=;,)]|in\b)', body))
        if not ints and '.Count' not in body and '.Length' not in body:
            continue
        props = info['__intprop__'].get('names', set()) - info['__fltprop__'].get('names', set())
        isint = lambda o: o in ints or re.fullmatch(r'[\w.]+\.(?:Count|Length)|\d+', o) or \
            ('.' in o and o.split('.')[-1] in props and o.split('.')[-1] not in flts) or \
            (info.get(o.split('.')[-1]) and info[o.split('.')[-1]]['type'] <= {'int', 'uint', 'long', 'short', 'byte'}
             and o not in re.findall(r'\b(?:float|double)\s+(\w+)', body))
        flts = set(re.findall(r'\b(?:float|double)\s+(\w+)\s*[=;]', body))
        for i, s in stmts(lines, a, b):
            for m in re.finditer(r'(?<![\w.)\]])([\w.]+)\s*/\s*([\w.]+)(?![\w.(\[])', s):
                x, y = m.groups()
                if not (isint(x) and isint(y)) or re.fullmatch(r'\d+', x) and re.fullmatch(r'\d+', y):
                    continue
                pre = s[:m.start()]
                ctx = re.match(r'(?:float|double)\s+(\w+)\s*=', s) or re.match(r'(\w+)\s*[+\-*]?=', s)
                tofloat = re.search(r'\((?:float|double)\)\s*\(\s*$', pre) or \
                    (ctx and (ctx.group(1) in flts or s.startswith(('float', 'double')))) or \
                    re.search(r'\*\s*(?:' + NUM + r'f|\(float\)\w+)\s*$', pre)
                if not tofloat:
                    continue
                lit = re.fullmatch(r'\d+', y)
                score = 3 if FLT_HINT.search(s) and not lit else (1 if lit else 2)
                hits.append(('int-division-to-float', score, path, i + 1, f'{x} / {y} is integer division, used as float: {s[:120]}'))


# ------------------------------------------------------- 13 outcome-key-swap
def match_brace(lines, i):
    d = 0
    for j in range(i, len(lines)):
        s = lines[j].strip()
        d += s.count('{') - s.count('}') if s in ('{', '}', '};', '});', '},') else 0
        if d == 0:
            return j
    return len(lines) - 1


KEYLINE = re.compile(r'Locali[sz]|ShowEvent|ShowTNS|Notification|TNS|StyledNotification|\bShow\w*\(|SetMessage')
GOOD = re.compile(r'(?i)succe|\bwin|won\b|pass(ed)?\b|correct|good|accept')
BAD = re.compile(r'(?i)fail|lose|lost|loss|bad|wrong|reject|declin|refus')


def keys_of(block):
    ks = set()
    for l in block:
        if KEYLINE.search(l):
            ks |= set(re.findall(r'"([A-Za-z][\w/:.]{3,})"', l))
        if 'AddElement' in l or 'RemoveElement' in l:
            ks |= set(re.findall(r'\bBuffNames\.\w+', l))
    return ks


def polar(k):
    k = re.sub(r'(?i)failsafe', '', k.split('/')[-1].split(':')[-1])
    g, bd = bool(GOOD.search(k)), bool(BAD.search(k))
    return 1 if g and not bd else -1 if bd and not g else 0


def outcome_swap(path, lines, spans, hits):
    for i, l in enumerate(lines):
        s = l.strip()
        m = re.match(r'if \((.+)\)$', s)
        if m and i + 1 < len(lines) and lines[i + 1].strip() == '{':
            e1 = match_brace(lines, i + 1)
            if e1 + 2 < len(lines) and lines[e1 + 1].strip() == 'else' and lines[e1 + 2].strip() == '{':
                e2 = match_brace(lines, e1 + 2)
                if e2 - e1 > 60 or e1 - i > 60:
                    continue
                top = lambda blk: [x for x in blk if x[:len(x) - len(x.lstrip())] == blk[0][:len(blk[0]) - len(blk[0].lstrip())]] if blk else []
                T, F = top(lines[i + 2:e1]), top(lines[e1 + 3:e2])  # top level only: nested rolls pick their own text
                kt, kf = keys_of(T), keys_of(F)
                lt = {re.sub(r'\s+', '', x) for x in T if keys_of([x])}
                same = {k for k in kt & kf if polar(k) and any(k in x for x in lt & {re.sub(r'\s+', '', y) for y in F})}
                cond = m.group(1)
                if same and [x.strip() for x in T] != [x.strip() for x in F]:
                    hits.append(('outcome-key-swap', 3, path, i + 1, f'both branches of if ({cond[:50]}) use {sorted(same)[:2]}'))
                cp = (1 if GOOD.search(cond) and not BAD.search(cond) else -1 if BAD.search(cond) and not GOOD.search(cond) else 0)
                if cond.startswith('!'):
                    cp = -cp
                if cp:
                    wt = [k for k in kt - kf if polar(k) == -cp]
                    wf = [k for k in kf - kt if polar(k) == cp]
                    if wt or wf:
                        hits.append(('outcome-key-swap', 3, path, i + 1, f'if ({cond[:50]}) shows {(wt or wf)[0]} in the '
                                     f'{"true" if wt else "else"} branch'))
                elif any(polar(k) == -1 for k in kt) and any(polar(k) == 1 for k in kf) and \
                        not any(polar(k) == 1 for k in kt) and re.search(r'(?i)succe|result|outcome|flag\d*$', cond):
                    hits.append(('outcome-key-swap', 1, path, i + 1, f'if ({cond[:50]}): fail key in true branch, success key in else'))
        for t in re.finditer(r'(!?)([\w.]+)\s*\?\s*"([^"]+)"\s*:\s*"([^"]+)"', s):
            neg, c, x, y = t.groups()
            cp = 1 if GOOD.search(c) and not BAD.search(c) else -1 if BAD.search(c) and not GOOD.search(c) else 0
            if neg:
                cp = -cp
            if x == y and polar(x):
                hits.append(('outcome-key-swap', 3, path, i + 1, f'ternary on {c} picks {x} both ways'))
            elif cp and (polar(x) == -cp or polar(y) == cp):
                hits.append(('outcome-key-swap', 3, path, i + 1, f'{neg}{c} ? "{x}" : "{y}" looks swapped'))


# ------------------------------------------------------- 14 wrong-desc-trait
SIDES = {'a': r'(?:base\.)?(?:Actor|actor|mActor|ActorSim|actorSim)', 't': r'(?:base\.)?(?:Target|target|mTarget|TargetSim|targetSim|targetSimDesc|Recipient|recipient)'}
TRAITCHK = r'\b({})(?:\.SimDescription)?\.(?:HasTrait|TraitManager\.HasElement)\((?:TraitNames\.)?(\w+)\)'
EFFECT = r'\b({})(?:\.SimDescription)?\.(?:BuffManager\.AddElement\((?:BuffNames\.)?(\w+)|Motives\.\w+\((?:CommodityKind\.)?(\w+)|SkillManager\.\w+\((?:SkillNames\.)?(\w+)|ModifyFunds|Motives\.)'


def words(n):
    return {w.lower() for w in re.findall(r'[A-Z][a-z]{3,}|[a-z]{4,}', n)} - {'buff', 'trait', 'sims', 'level'}


def wrong_trait(path, lines, spans, hits):
    for i, l in enumerate(lines):
        s = l.strip()
        if not s.startswith(('if (', 'else if (')) or 'TraitNames.' not in s or i + 1 >= len(lines) or lines[i + 1].strip() != '{':
            continue
        chk = {sd: re.findall(TRAITCHK.format(rx), s) for sd, rx in SIDES.items()}
        if bool(chk['a']) == bool(chk['t']):
            continue
        sd = 'a' if chk['a'] else 't'
        other = 't' if sd == 'a' else 'a'
        e = match_brace(lines, i + 1)
        body = '\n'.join(lines[i + 2:e])
        eff = {x: re.findall(EFFECT.format(rx), body) for x, rx in SIDES.items()}
        if eff[other] and not eff[sd]:
            trait = chk[sd][0][1]
            names = [n for t in eff[other] for n in t[1:] if n]
            shared = words(trait) & set().union(*(words(n) for n in names)) if names else set()
            hits.append(('wrong-desc-trait', 3 if shared else 1, path, i + 1,
                         f'{trait} checked on {chk[sd][0][0]}, effect only on {eff[other][0][0]} ({", ".join(names[:3]) or "motive/funds"})'))


# ------------------------------------------------------- 15 timeout-unit
def timeout_unit(path, lines, spans, hits):
    for a, b in spans:
        for i, s in stmts(lines, a, b):
            for m in re.finditer(r'\b(AddElement|AddElementIgnoreDelay)\s*\(', s):
                args, _ = split_args(s, m.end() - 1)
                for e in args[1:]:
                    if re.match(r'^(?:Origin|MoodAxis|ProductVersion|TraitNames|BuffNames)\.', e):
                        continue
                    if re.fullmatch(r'\w+', e) and not UNITWORD.match(e):
                        e = ' + '.join(re.findall(r'(?<![\w.])' + e + r'\s*[-+*/]?=\s*([^;]+);', '\n'.join(lines[a:i + 1]))[-2:])
                    name = unit_mismatch(e, 'Minutes')
                    if name and not re.search(r'(?i)mood|count|level', name):
                        hits.append(('timeout-unit', 3, path, i + 1, f'{name} passed as a buff timeout (sim minutes): {s[:130]}'))
                        break
            for m in re.finditer(r'\b(m?TimeoutCount|mTimeoutLength|TimeoutLength)\s*=\s*([^;]+);', s):
                name = unit_mismatch(m.group(2), 'Minutes')
                if name:
                    hits.append(('timeout-unit', 3, path, i + 1, f'{name} stored as {m.group(1)} (sim minutes): {s[:130]}'))
            for m in re.finditer(r'SimClock\.(HoursPassedOfDay|Hours24|CurrentDayOfWeek|ElapsedTimeInDays|CurrentTime\(\)\.Hour)\s*[<>]=?\s*([^;&|)]+)', s):
                want = {'HoursPassedOfDay': 'Hours', 'Hours24': 'Hours', 'ElapsedTimeInDays': 'Days'}.get(m.group(1))
                if want:
                    name = unit_mismatch(m.group(2), want)
                    if name:
                        hits.append(('timeout-unit', 2, path, i + 1, f'SimClock.{m.group(1)} compared with {name}: {s[:120]}'))


# ------------------------------------------------------- 16 double-apply
def double_apply(path, lines, spans, hits):
    helpers = {}
    for a, b in spans:
        nm = re.search(r'(\w+)\s*\(', lines[a])
        if not nm:
            continue
        rets = [l.strip() for l in lines[a:b + 1] if l.strip().startswith('return ')]
        if len(rets) == 1:
            ks = set(re.findall(r'[*+]\s*(?:[\w.]*\.)?(k[A-Z]\w*)', rets[0]))
            if ks:
                helpers[nm.group(1)] = (ks, a)
    for a, b in spans:
        own = re.search(r'(\w+)\s*\(', lines[a])
        mul = collections.defaultdict(list)
        for i, s in stmts(lines, a, b):
            if s.startswith(('if', 'else', 'for', 'while', 'switch', '{', '}')):
                continue
            for k in set(re.findall(r'(?:[\w.]*\.)?(k[A-Z]\w*(?:Mult|Multiplier|Bonus|Modifier|Factor|Scale)\w*)', s)):
                n = len(re.findall(r'(?<![\w])' + k + r'\b', s))
                if n > 1 and re.search(r'\*\s*(?:[\w.]*\.)?' + k + r'\b.*\*\s*(?:[\w.]*\.)?' + k + r'\b', s):
                    hits.append(('double-apply', 3, path, i + 1, f'{k} multiplied twice in one expression: {s[:120]}'))
            mv = re.match(r'(\w+)\s*\*=\s*(.+);', s)
            if mv:
                for k in re.findall(r'(?<![\w.])((?:[A-Z]\w*\.)*k[A-Z]\w*(?:\.\w+)*)', mv.group(2)):
                    mul[(mv.group(1), k)].append(i)
            for h, (ks, ha) in helpers.items():
                if own and own.group(1) == h or not re.search(r'(?<![\w])' + h + r'\(', s):
                    continue
                for k in ks:
                    if re.search(r'[*+]\s*(?:[\w.]*\.)?' + k + r'\b|\b' + k + r'\s*[*+]', s.replace(h + '(', '')):
                        hits.append(('double-apply', 3, path, i + 1, f'{k} applied in {h}() (line {ha + 1}) and again here: {s[:110]}'))
        for (v, k), ls in mul.items():
            if len(ls) > 1:
                # same `v *= k` twice: drop if-else twins (one line each side of an else)
                between = '\n'.join(lines[ls[0]:ls[-1]])
                if not re.search(r'^\s*else\b', between, re.M) and not re.search(r'^\s*case\b|^\s*break;', between, re.M):
                    hits.append(('double-apply', 2, path, ls[0] + 1, f'{v} *= {k} at lines {[x + 1 for x in ls]}'))


# ------------------------------------------------------- 17 flag-test (python part; the rest is in the semgrep file)
def flag_test(path, lines, spans, emap, hits):
    for i, l in enumerate(lines):
        s = l.strip()
        for m in re.finditer(r'\(\s*([\w.]+)\s*&\s*(\w+)\.(\w+)\s*\)\s*==\s*\2\.\3\b', s):
            v = emap.get(m.group(2), {}).get(m.group(3))
            if isinstance(v, int) and v > 0 and bin(v).count('1') > 1:
                hits.append(('flag-test-bugs', 2, path, i + 1, f'(x & {m.group(2)}.{m.group(3)}) == mask with {bin(v).count("1")} bits: needs all of them'))
        for m in re.finditer(r'(?<![\w.])([\w.]+)\s*!=\s*null\s*&\s*(?!&)(?:!?\s*)\1\.', s):
            hits.append(('flag-test-bugs', 3, path, i + 1, f'non-short-circuit `{m.group(1)} != null & {m.group(1)}.`: NRE when null'))
        for m in re.finditer(r'(?<![\w.])([\w.]+)\s*==\s*null\s*\|\s*(?!\|)(?:!?\s*)\1\.', s):
            hits.append(('flag-test-bugs', 3, path, i + 1, f'non-short-circuit `{m.group(1)} == null | {m.group(1)}.`: NRE when null'))


# ------------------------------------------------------- 18 localized-compare
LOCSIDE = re.compile(r'Locali[sz]\w*\(|\.CatalogName\b|\.Name\b(?!\s*\()|\.\w+String\b(?!\()|GetLocalizedName\(|LocalizedName|DisplayName|\.GetLocalized\w*\(|\.FullName\b|\.FirstName\b|\.LastName\b|ShowName\b|\.Title\b|\.Caption\b|GetName\w*\(\)')


def loc_compare(path, lines, spans, hits):
    for i, l in enumerate(lines):
        s = l.strip()
        for m in re.finditer(r'([^=!&|(,]+?)\s*(==|!=)\s*([^=&|);,]+)|([\w.()\[\]]+)\.Equals\(([^;]+?)\)|string\.(?:Compare|Equals)\(([^;]+)\)', s):
            if m.group(2):
                x, y = m.group(1), m.group(3)
            elif m.group(4):
                x, y = m.group(4), m.group(5)
            else:
                parts, _ = split_args('(' + m.group(6) + ')', 0)
                if len(parts) < 2:
                    continue
                x, y = parts[0], parts[1]
            for p, q in ((x, y), (y, x)):
                if re.search(r'(?i)(node|xml|element|attr|variable|param|field|type|prop|method|info|file|asm|key|item\w*|row|column|state|smc|stream)\w*\.Name\b', p) and not LOCSIDE.search(p.replace('.Name', '')):
                    continue  # data / reflection names, not display text
                if LOCSIDE.search(p) and (re.search(r'\.ToString\(\)\s*$', q) or re.fullmatch(r'\s*"[A-Za-z][A-Za-z ]+"\s*', q)) \
                        and not re.search(r'"\s*"|== ""', q) and 'Locali' not in q:
                    hits.append(('localized-compare', 3 if 'ToString' in q or 'Locali' in p else 2, path, i + 1,
                                 f'display / localized text compared with {q.strip()[:40]}: {s[:110]}'))
                    break


# ------------------------------------------------------- 19 off-by-one-level (gaps of loop-le-count / level-gt-max)
def off_by_one(path, lines, spans, hits):
    for a, b in spans:
        cnt = {}
        for i in range(a, b + 1):
            s = lines[i].strip()
            m = re.match(r'(?:int\s+)?(\w+)\s*=\s*([\w.]+)\.(Count|Length)\s*;', s)
            if m:
                cnt[m.group(1)] = m.group(2)
            for m in re.finditer(r'(?<![\w.])([\w.]*(?:Level|level)\w*)\s*>\s*([\w.]*\.)?(k\w*Max\w*Level\w*|kMax\w*|Max\w*Level\w*)\b(?!\s*[-+(])', s):
                if re.search(r'\.(SkillLevel|CareerLevel|Level)$', m.group(1)) and m.group(3) in ('MaxSkillLevel', 'HighestLevel', 'MaxLevel'):
                    continue  # level-gt-max covers these
                hits.append(('off-by-one-level', 2, path, i + 1, f'{m.group(1)} > {m.group(3)} (never true at the cap?): {s[:110]}'))
            for m in re.finditer(r'(?<![\w.])([\w.]*(?:Level|level)\w*)\s*==\s*([\w.]*Max\w*)\s*-\s*1\b', s):
                hits.append(('off-by-one-level', 2, path, i + 1, f'{m.group(1)} == {m.group(2)} - 1: {s[:110]}'))
            m = re.match(r'(?:for|while)\s*\(.*?(\w+)\s*<=\s*([\w.]+)\s*[;)]', s)
            if m and (m.group(2) in cnt or re.search(r'\.(Count|Length)$', m.group(2)) and not s.startswith('for')):
                lst = cnt.get(m.group(2), m.group(2).rsplit('.', 1)[0])
                if re.search(re.escape(lst) + r'\[\s*' + m.group(1) + r'\s*\]', '\n'.join(lines[i:b + 1])):
                    hits.append(('off-by-one-level', 3, path, i + 1, f'loop {m.group(1)} <= {m.group(2)} indexes {lst}[{m.group(1)}]: {s[:100]}'))


# ------------------------------------------------------- round 3: mixed-scale-sum (EP5/EP7 hunt, 2026-12-19)
ARRDEF = re.compile(r'\b(?:float|double|int)\[\]\s+(\w+)\s*=\s*new\s+(?:float|double|int)\[\d*\]\s*\{([^}]*)\}')
SCALDEF = re.compile(r'\b(?:float|double|int)\s+(k\w+)\s*=\s*(' + NUM + r')[fFdD]?\s*;')
MIXTERM = re.compile(r'(?<![\w.])(?:\w+\.)*(k[A-Z]\w*)(?:\[[^\]]*\])?(?!\s*\()')
MIXNAME = re.compile(r'Chance|Rate|Modifier|Bonus|Percent')


def mix_values(files_text, tdir):
    """tunable name -> every number seen: code defaults (scalars and array initializers) and shipped XML lists."""
    vals = collections.defaultdict(set)
    for _, lines in files_text:
        t = '\n'.join(lines)
        for m in ARRDEF.finditer(t):
            for x in m.group(2).split(','):
                try:
                    vals[m.group(1)].add(float(x.strip().rstrip('fFdD')))
                except ValueError:
                    pass
        for m in SCALDEF.finditer(t):
            vals[m.group(1)].add(float(m.group(2)))
    if tdir:
        for f in os.listdir(tdir):
            if f.endswith('.xml'):
                src = open(os.path.join(tdir, f), encoding='utf-8-sig', errors='ignore').read()
                for n, v in re.findall(r'<(k\w+) value="([^"]*)"', src):
                    for y in v.split(','):
                        try:
                            vals[n].add(float(y.strip().rstrip('fF')))
                        except ValueError:
                            pass
    return vals


def mixed_sum(path, lines, spans, mv, hits):
    """A 0-1 tunable added to a sum whose other tunable terms are percents (MagicWand.SuccessChance:
    BaseSuccessChance + level * kSkillLevelSuccessRateMultiplier (3) ... + kMoonPhaseSuccessRateModifier[phase] (0.25),
    rolled with RandomChance 0-100, so the full-moon bonus is a quarter of a point)."""
    def scale(n):
        v = {x for x in mv.get(n, ()) if x != 0}
        if not v:
            return None
        if all(abs(x) <= 1 and x != int(x) for x in v):
            return '01'
        if all(abs(x) >= 2 for x in v):
            return 'big'
        return None
    for a, b in spans:
        for k in range(a, b + 1):
            l = lines[k]
            if not re.search(r'\breturn\b|[^=!<>]=[^=]', l) or 'RandomChance01' in l:
                continue
            if re.search(r'[^<]<[^<=]|[^>-]>[^>=]|<=|>=|\b1f?\s*[-+]\s', l):
                continue  # comparisons and 1 +/- variance factors
            parts = re.split(r'\s[+-]\s', l)
            if len(parts) < 3:
                continue
            small, big = set(), set()
            for part in parts:
                names = [m.group(1) for m in MIXTERM.finditer(part)]
                for n in names:
                    s = scale(n)
                    if s == 'big' and MIXNAME.search(n):
                        big.add(n)
                    elif s == '01' and MIXNAME.search(n) and not re.search(r'[*/]', part):
                        small.add(n)
            if small and big:
                hits.append(('mixed-scale-sum', 3, path, k + 1,
                             f'0-1 term {", ".join(sorted(small))} added to percent terms {", ".join(sorted(big)[:3])}'))


# ------------------------------------------------------- round 4: EP8 / stuff-pack hunt (2026-12-19)
ALIASDEF = re.compile(r'^\s*(?:float|double|int|uint|bool|string|[A-Z]\w*)\[\]\s+(\w+)\s*=\s*((?:[A-Z]\w*\.)*[ks][A-Z]\w*)\s*;')
ELAPSED = re.compile(r'(\w+)\s*-=\s*(?:\(\s*[\w.()]+\s*-\s*(\w+)\s*\)\.(?:Minute|Hour)\b'
                     r'|SimClock\.ElapsedTime\(\s*TimeUnit\.\w+\s*,\s*(\w+)\s*\))')


def alias_write(path, lines, spans, hits):
    """A local array bound to a static field and then written through: the write changes the static for every later
    caller (SeasonsManager RainEvent.DoLightning zeroes kLightningStrikeTypeWeights[0] when the lot has no Sim; the
    fairy gift socials zero kRequestGiftWeights[0]). A rebinding to a copy (Clone, new, ToArray) ends the alias."""
    for a, b in spans:
        alias = {}
        for k in range(a, b + 1):
            l = lines[k]
            m = ALIASDEF.match(l)
            if m:
                alias[m.group(1)] = (m.group(2), k)
                continue
            for v in list(alias):
                if re.search(r'\b%s\s*=\s*(?!=)' % re.escape(v), l) and not re.search(r'\b%s\s*\[' % re.escape(v), l.split('=')[0]):
                    del alias[v]  # rebound (Clone / new / other array)
                    continue
                if re.search(r'\b%s\s*\[[^\]]+\]\s*(?:[-+*/]?=(?!=)|\+\+|--)' % re.escape(v), l) or \
                        re.search(r'(?:Array\.(?:Sort|Reverse|Clear)|\.Shuffle)\(\s*%s\b' % re.escape(v), l):
                    hits.append(('static-array-alias-write', 3, path, k + 1,
                                 f'{v} aliases static {alias[v][0]} (line {alias[v][1] + 1}) and is written: {l.strip()[:110]}'))
                    del alias[v]


def elapsed_decrement(path, lines, spans, hits):
    """`x -= (SimClock.CurrentTime() - mStart).Minute` (or ElapsedTime(unit, mStart)) in a method that never moves
    mStart: every call subtracts the whole time since the start again, so x runs out in about sqrt(2 * x * tick)
    instead of x (HalfPipe.UseHalfPipe.LoopCallback: a 10-20 minute turn ends after about 5). Also flags the
    `.Minute` of a span, which wraps at 60."""
    for a, b in spans:
        body = '\n'.join(lines[a:b + 1])
        for k in range(a, b + 1):
            m = ELAPSED.search(lines[k])
            if not m:
                continue
            start = m.group(2) or m.group(3)
            if re.search(r'\b%s\s*=(?!=)' % re.escape(start), body) or re.search(r'=\s*\(?\s*%s\s*=' % re.escape(start), body):
                continue  # stamp moved inside the method: a true delta
            hits.append(('cumulative-elapsed-decrement', 3 if '.Minute' in lines[k] or '.Hour' in lines[k] else 2, path, k + 1,
                         f'{m.group(1)} -= time since {start}, which this method never moves: {lines[k].strip()[:100]}'))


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
        if cid in ('inverted-clamp', 'flag-or-test'):
            p, ln = x['path'], x['start']['line']
            hits.append(('inverted-clamp' if 'clamp' in cid else 'flag-test-bugs', 2, p, ln,
                         f'semgrep {cid}: ' + (read(p)[ln - 1].strip()[:120] if os.path.exists(p) else '')))
            continue
        if cid == 'same-tunable-two-kinds':
            p, ln = x['path'], x['start']['line']
            if any(h[0] == cid and h[2] == p and h[3] == ln for h in hits):
                continue  # two patterns of the rule match one expression
            hits.append((cid, 3, p, ln, 'semgrep same-tunable-two-kinds: ' + (read(p)[ln - 1].strip()[:120] if os.path.exists(p) else '')))
            continue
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



CLAIM_SET = re.compile(r'^\s*([\w\.]+\.\w+)\s*=\s*(?:Actor|actor|a|sim|base\.Actor|this\.Actor)\s*;')
CLAIM_RET = re.compile(r'^\s*return\s+(?:false|null|ExitReason\.\w+)?\s*;')


def claim_release(path, lines, spans, hits):
    """claim-then-partial-release: a method claims an object for the actor (`Target.F = Actor;`) and then has early
    returns, some preceded in their own block by `Target.F = null;` and at least one not. EA's own released returns show
    the intent; the unreleased one leaves the claim, and a Test on the field refuses the object to every Sim (SkeeBall
    PlaySkeeBall.Run after a failed WaitForTurn, docs/2310)."""
    for a, b in spans:
        for i in range(a, b + 1):
            m = CLAIM_SET.match(lines[i])
            if not m or m.group(1).split('.')[-1] in ('Actor', 'mActor'):
                continue
            clr = re.compile(r'^\s*' + re.escape(m.group(1)) + r'\s*=\s*null\s*;')
            released, unreleased = 0, []
            for j in range(i + 1, b - 1):
                if not CLAIM_RET.match(lines[j]):
                    continue
                k, rel = j - 1, False
                while k > i and lines[k].strip() != '{':
                    if clr.match(lines[k]):
                        rel = True
                    k -= 1
                if rel:
                    released += 1
                else:
                    unreleased.append(j)
            if released and unreleased:
                hits.append(('claim-then-partial-release', 3, path, unreleased[0] + 1,
                             f'{m.group(1)} claimed at line {i + 1}; {released} early return(s) release it, this one does not'))


FLAG_SET = re.compile(r'^\s*(?:base\.|this\.)?Target\.(m?\w*(?:Being|Using|InUse|ing)\w*)\s*=\s*true\s*;')
RESETISH = re.compile(r'\b(?:Cleanup|DoReset|OnReset|ResetToDefault|OnSimReset|Dispose|OnExitPosture)\s*\(')


def reset_unsafe_flag(path, lines, spans, hits):
    """reset-unsafe-flag: a Run sets `Target.F = true;`, a Test in the file refuses on `target.F`, and nothing that runs on
    an abnormal end (Cleanup / DoReset / OnReset / a finally block) sets it back. A Sim reset or exception mid-Run keeps
    the flag (saved with the object) and the object is refused for good (ChocolateFountain CleanOut, docs/2325)."""
    text = '\n'.join(lines)
    for a, b in spans:
        if not re.search(r'\bRun\w*\s*\(', lines[a]):
            continue
        for i in range(a, b + 1):
            m = FLAG_SET.match(lines[i])
            if not m:
                continue
            f = m.group(1)
            if not re.search(r'\btarget\.' + f + r'\b', text):
                continue
            clr = re.compile(r'\b' + f + r'\s*=\s*false\s*;')
            safe = False
            for c, d in spans:
                body = lines[c:d + 1]
                if RESETISH.search(lines[c]) and any(clr.search(x) for x in body):
                    safe = True
                if c <= i <= d and any(x.strip() == 'finally' for x in lines[i:d]) and any(clr.search(x) for x in lines[i:d]):
                    safe = True
            if not safe:
                hits.append(('reset-unsafe-flag', 3, path, i + 1,
                             f'Target.{f} set in a Run, refused on in a Test, not cleared by Cleanup/reset/finally'))


RETRY_WHILE = re.compile(r'^\s*(?:\}\s*)?while\s*\(\s*(\w+)\s*&&\s*(\w+)\s*>\s*0\s*\)\s*;')


def inverted_retry(path, lines, spans, hits):
    """inverted-retry-loop: a do/while retry whose body sleeps when `ok` is false, but whose condition loops while `ok`
    is true: it repeats the call on success and gives up on the first failure (KissingBooth route retry)."""
    for i, l in enumerate(lines):
        m = RETRY_WHILE.match(l)
        if not m:
            continue
        ok = m.group(1)
        body = '\n'.join(lines[max(0, i - 15):i])
        if re.search(r'if\s*\(\s*!' + ok + r'\s*\)', body) and 'Sleep' in body:
            hits.append(('inverted-retry-loop', 3, path, i + 1, f'do/while retries while {ok} is true; the body sleeps when it is false'))


SIM_ALARM = re.compile(r'\b(m[A-Z]\w*)\s*=\s*(\w+)\s*;')


def sim_alarm_release(path, lines, spans, hits):
    """sim-alarm-only-release: an object field takes a Sim and the only `field = null` is inside an alarm callback that
    was registered on that Sim. Disposing the Sim drops the alarm, so the field keeps a dead Sim and anything that
    refuses on it refuses for good (BeekeepingBox mCurrentAttackTarget, docs/2345)."""
    for i, l in enumerate(lines):
        m = SIM_ALARM.search(l)
        if not m or m.group(2) in ('null', 'true', 'false', 'this', 'value'):
            continue
        f, s = m.group(1), m.group(2)
        win = '\n'.join(lines[max(0, i - 4):i + 5])
        a = re.search(r'\b(?:' + s + '|' + f + r')\.AddAlarm\w*\([^;]*?,\s*(\w+)\s*,', win)
        if not a:
            continue
        cb = a.group(1)
        clr = re.compile(r'\b' + f + r'\s*=\s*null')
        owners = set()
        for c, d in spans:
            if any(clr.search(x) for x in lines[c:d + 1]):
                n = re.search(r'(\w+)\s*\(', lines[c])
                owners.add(n.group(1) if n else '?')
        if owners and owners <= {cb} and re.search(r'\b' + f + r'\s*!=\s*null|\b' + f + r'\s*==\s*null', '\n'.join(lines)):
            hits.append(('sim-alarm-only-release', 3, path, i + 1, f'{f} = {s}; released only in alarm callback {cb} registered on the Sim'))


def sim_alarm_release_method(path, lines, spans, hits):
    """sim-alarm-only-release-method: like sim-alarm-only-release, with the alarm armed anywhere in the method that
    stores the Sim (GumballMachine.ValidateForGumballSickness arms it on the second gumball, docs/2390). Hits that the
    +-4 line rule already reports are skipped."""
    for a, b in spans:
        for i in range(a, b + 1):
            m = SIM_ALARM.search(lines[i])
            if not m or m.group(2) in ('null', 'true', 'false', 'this', 'value'):
                continue
            f, s = m.group(1), m.group(2)
            near = '\n'.join(lines[max(0, i - 4):i + 5])
            pat = r'\b(?:' + s + '|' + f + r')\.AddAlarm\w*\([^;]*?,\s*(\w+)\s*,'
            if re.search(pat, near):
                continue
            al = re.search(pat, '\n'.join(lines[a:b + 1]))
            if not al:
                continue
            cb = al.group(1)
            clr = re.compile(r'\b' + f + r'\s*=\s*null')
            owners = set()
            for c, d in spans:
                if any(clr.search(x) for x in lines[c:d + 1]):
                    n = re.search(r'(\w+)\s*\(', lines[c])
                    owners.add(n.group(1) if n else '?')
            if owners and owners <= {cb} and re.search(r'\b' + f + r'\s*!=\s*null|\b' + f + r'\s*==\s*null', '\n'.join(lines)):
                hits.append(('sim-alarm-only-release-method', 3, path, i + 1, f'{f} = {s}; released only in alarm callback {cb} armed on the Sim later in the method'))


SIM_OBJ_ALARM = re.compile(r'\b(m[A-Z]\w*)\s*=\s*([\w\.]*(?:CreatedSim|OwnerSim|OwningSim|mSim)|createdSim)\.AddAlarm\w*\([^;]*?,\s*(\w+)\s*,[^;]*AlarmType\.(\w+)')


def desc_handle_sim_alarm(path, lines, spans, hits):
    """desc-handle-sim-alarm: a saved handle of an alarm owned by the Sim object, gated on kInvalidHandle (docs/2410)."""
    text = '\n'.join(lines)
    for i, l in enumerate(lines):
        m = SIM_OBJ_ALARM.search(l)
        if not m or m.group(4) == 'DeleteOnReset':
            continue
        f, cb = m.group(1), m.group(3)
        if re.search(r'\[Persistable\(false\)\]\s*\n[^\n]*\b' + f + r'\s*[;=]', text):
            continue
        if not re.search(r'(?:if|&&|\|\||return)[^;\n]*\b' + f + r'\s*==\s*AlarmHandle\.kInvalidHandle', text):
            continue
        hits.append(('desc-handle-sim-alarm', 3, path, i + 1, f'{f} = Sim-owned alarm ({cb}, {m.group(4)}), saved, re-arm gated on kInvalidHandle'))


OCC_BASE = re.compile(r'class \w+\s*:\s*(?:ActiveCareer|Career|Occupation|Skill)\b')
LOCAL_SIM_ALARM = re.compile(r'\b(m[A-Z]\w*)\s*=\s*(\w+)\.AddAlarm\w*\([^;]*?,\s*(\w+)\s*,')


def occupation_handle_dispose(path, lines, spans, hits):
    """occupation-handle-dispose: career / skill handle of a Sim-owned alarm, gated, not cleared by OnDispose (docs/2410)."""
    text = '\n'.join(lines)
    if not OCC_BASE.search(text):
        return
    bodies = {}
    for c, d in spans:
        n = re.search(r'(\w+)\s*\(', lines[c])
        if n:
            bodies.setdefault(n.group(1), []).extend(lines[c:d + 1])
    disp = list(bodies.get('OnDispose', []))
    for x in list(disp):
        for callee in re.findall(r'^\s*(\w+)\(', x):
            if callee != 'OnDispose':
                disp += bodies.get(callee, [])
    disp = '\n'.join(disp)
    for i, l in enumerate(lines):
        m = LOCAL_SIM_ALARM.search(l)
        if not m or not re.search(r'sim$', m.group(2), re.I) or 'DeleteOnReset' in l:
            continue
        f, cb = m.group(1), m.group(3)
        if not re.search(r'\b' + f + r'\s*==\s*AlarmHandle\.kInvalidHandle', text) or re.search(r'\b' + f + r'\b', disp):
            continue
        hits.append(('occupation-handle-dispose', 3, path, i + 1, f'{f} = {m.group(2)}-owned alarm ({cb}), gated on kInvalidHandle, OnDispose keeps it'))


def uselist_count_reset(path, lines, spans, hits):
    """uselist-count-reset: AddToUseList / RemoveFromUseList keep a count that DoReset does not undo (docs/2411)."""
    text = '\n'.join(lines)
    a = re.search(r'override void AddToUseList\(Sim \w+\)\s*\{([^}]*)\}', text)
    r = re.search(r'override void RemoveFromUseList\(Sim \w+\)\s*\{([^}]*)\}', text)
    if not a or not r:
        return
    calls = [c for c in re.findall(r'\b([A-Z]\w*)\(\)', a.group(1)) if c != 'AddToUseList']
    inc = re.search(r'\+\+|\+=|Increase|Increment', a.group(1)) or calls
    if not inc:
        return
    d = re.search(r'override void DoReset\([^)]*\)\s*\{(.*?)\n\t\}', text, re.S)
    body = d.group(1) if d else ''
    undo = [c for c in re.findall(r'\b([A-Z]\w*)\(\)', r.group(1)) if c != 'RemoveFromUseList']
    if any(u in body for u in undo) or 'ActorsUsingMe' in body:
        return
    ln = text[:a.start()].count('\n') + 1
    hits.append(('uselist-count-reset', 3, path, ln, 'AddToUseList keeps a count (' + ','.join(calls[:2]) + '), DoReset never undoes it'))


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
    info = field_info(files_text)
    xv = xml_values(opts['--tuning']) if '--tuning' in opts else {}
    if '--tuning' in opts and '--clsmap' in opts:
        xml_by_file(root, opts['--tuning'], opts['--clsmap'], xv)
    mv = mix_values(files_text, opts.get('--tuning'))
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
        roll_scale(p, lines, sp, info, xv, hits)
        buckets(p, lines, sp, info, xv, hits)
        inv_clamp(p, lines, sp, hits)
        int_div(p, lines, sp, info, hits)
        outcome_swap(p, lines, sp, hits)
        wrong_trait(p, lines, sp, hits)
        timeout_unit(p, lines, sp, hits)
        double_apply(p, lines, sp, hits)
        flag_test(p, lines, sp, emap, hits)
        loc_compare(p, lines, sp, hits)
        off_by_one(p, lines, sp, hits)
        mixed_sum(p, lines, sp, mv, hits)
        alias_write(p, lines, sp, hits)
        elapsed_decrement(p, lines, sp, hits)
        claim_release(p, lines, sp, hits)
        reset_unsafe_flag(p, lines, sp, hits)
        inverted_retry(p, lines, sp, hits)
        sim_alarm_release(p, lines, sp, hits)
        sim_alarm_release_method(p, lines, sp, hits)
        desc_handle_sim_alarm(p, lines, sp, hits)
        uselist_count_reset(p, lines, sp, hits)
        occupation_handle_dispose(p, lines, sp, hits)
    lis, other = listeners(files_text, hits)
    for x, where in sorted(lis.items()):
        if other[x] == 0:
            hits.append(('listener-for-unsent-event', 2, where[0][0], where[0][1],
                         f'EventTypeId.{x}: {len(where)} listener(s), never sent in code'))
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
