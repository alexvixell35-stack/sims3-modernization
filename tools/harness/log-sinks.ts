// Static log-sink check for queue logRequire rules (no game): a rule can only match lines that reach ts3native.log.
// ts3fixes writes there through DiagLine / HcLine (the [UserDiag] text channel, logged by ts3native as "ts3fixes: <line>");
// ShortcutLog only fills a 40-line memory ring (Fixes.cs RecentLog), so a rule on a ShortcutLog-only line can never pass
// (2026-12-04: a census queue failed that way). The check maps the string literals of mods/ts3fixes/src to their sink
// (direct calls, wrappers that pass a string parameter on, a variable or StringBuilder that is logged later in the file, a
// method whose result is logged) and takes native/ts3native and mods/ts3agent string literals as written to the file. Per rule it compares the
// regex's leading literal text and says:
//   file       a native line                     diag     a ts3fixes DiagLine / HcLine line (needs [UserDiag] Enabled=1)
//   unknown    the text is in ts3fixes but its sink was not traced (not flagged)
//   unchecked  the regex has no leading literal of 4+ characters, or a top-level "|" (not flagged)
//   ring-only  PROBLEM: only ShortcutLog writes it   unwritten  PROBLEM: no source line writes it
// Also a PROBLEM: a diag rule in a job whose ini sets UserDiag.Enabled 0. WARN: an anchored diag rule without "ts3fixes: ".
//   node tools/harness/log-sinks.ts [<queue.json> ...]   problems of the named queues (exit 1 if any), then one
//                                                        report-only count line over tools/harness/queues/*.json
//   node tools/harness/log-sinks.ts --self-check
// tools/pr-preflight.ts runs it on the queues a branch changes.
// shortcut: literal text only. A line built from parts the scan cannot join (a tag held in a table, a format read from
// tuning) counts as unknown or unwritten; when a real rule is flagged for that, extend the flow rules in sinkOf.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import { iniLine } from './extra-asi.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const FIXES_SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), AGENT_SRC = join(ROOT, 'mods', 'ts3agent', 'src'), NATIVE_SRC = join(ROOT, 'native', 'ts3native'), QUEUES = join(import.meta.dirname, 'queues');
type Kind = 'file' | 'ring';
type Lit = { segs: string[]; calls: string[]; recv: string; stmt: string; at: number };
type Call = { name: string; idents: string[]; at: number };
export type SinkLit = { segs: string[]; kinds: Kind[]; where: string };
export type SinkMap = { fixes: SinkLit[]; native: string[][] };
const BASE: Record<string, Kind> = { DiagLine: 'file', HcLine: 'file', ShortcutLog: 'ring' };
// names too common to be a log wrapper (list.Add("x") is not a log line)
const NOT_WRAPPER = /^(Add|Append|AppendLine|AppendFormat|Insert|Format|Concat|Join|ToString|Equals|Contains|StartsWith|EndsWith|IndexOf|Replace)$/;
const HOLE = '\u0000';

// One pass over C# text: every string literal with the calls it sits in, and every call with the identifiers of its arguments.
export function scanCs(src: string): { lits: Lit[]; calls: Call[] } {
  const lits: Lit[] = [], calls: Call[] = [], stack: { name: string; recv: string; at: number }[] = [];
  let stmt = 0;
  for (let i = 0; i < src.length; i++) {
    const c = src[i], d = src[i + 1];
    if (c === '/' && d === '/') { i = src.indexOf('\n', i); if (i < 0) break; continue; }
    if (c === '/' && d === '*') { i = src.indexOf('*/', i + 2); if (i < 0) break; i++; continue; }
    if (c === "'") { let j = i + (d === '\\' ? 3 : 2); while (j < src.length && src[j] !== "'" && j < i + 12) j++; i = j; continue; }
    if (c === ';' || c === '{' || c === '}') { stmt = i + 1; continue; }
    if (c === '(') { const m = /([A-Za-z_][\w.]*)\s*$/.exec(src.slice(Math.max(0, i - 90), i)), ch = m ? m[1].split('.') : ['']; stack.push({ name: ch.pop()!, recv: ch.pop() ?? '', at: i }); continue; }
    if (c === ')') { const s = stack.pop(); if (s?.name) calls.push({ name: s.name, idents: [...new Set(src.slice(s.at + 1, Math.min(i, s.at + 900)).match(/[A-Za-z_]\w*/g) ?? [])], at: s.at }); continue; }
    if (c !== '"') continue;
    const pre = src.slice(Math.max(0, i - 2), i), verbatim = /@\$?$|@$/.test(pre) || /\$@$/.test(pre), interp = /\$@?$/.test(pre) || /@\$$/.test(pre), start = i;
    let text = '', j = i + 1;
    for (; j < src.length; j++) {
      const ch = src[j];
      if (verbatim) { if (ch === '"') { if (src[j + 1] === '"') { text += '"'; j++; continue; } break; } }
      else if (ch === '\\') { const e = src[++j]; text += e === 'n' ? '\n' : e === 't' ? '\t' : e === 'r' ? '\r' : e; continue; }
      else if (ch === '"' || ch === '\n') break;
      if (interp && ch === '{') {
        if (src[j + 1] === '{') { text += '{'; j++; continue; }
        let depth = 1; // a hole: skip to its closing brace (a string inside it is skipped whole)
        for (j++; j < src.length && depth; j++) { if (src[j] === '"') { j = src.indexOf('"', j + 1); if (j < 0) { j = src.length; break; } } else if (src[j] === '{') depth++; else if (src[j] === '}') depth--; }
        j--; text += HOLE; continue;
      }
      if (interp && ch === '}' && src[j + 1] === '}') j++;
      text += ch;
    }
    i = j;
    const top = stack[stack.length - 1];
    lits.push({ segs: text.replace(/\{\d+(?:[,:][^}]*)?\}/g, HOLE).split(HOLE), calls: stack.map(s => s.name), recv: top?.recv ?? '', stmt: src.slice(stmt, start).trim().slice(-200), at: start });
  }
  return { lits, calls };
}

// method declarations with their string parameters; a body runs to the next declaration
function decls(src: string): { name: string; params: string[]; start: number; end: number }[] {
  const out = [...src.matchAll(/^[ \t]*(?:(?:public|private|internal|protected|static|unsafe|override|sealed|virtual|new)\s+)+[\w.<>\[\], ]+?\s+(\w+)\s*\(([^)]*)\)\s*(?:\{|\/\/|$)/gm)]
    .map(m => ({ name: m[1], params: [...m[2].matchAll(/\bstring\s+(\w+)/g)].map(p => p[1]), start: m.index!, end: src.length }));
  out.forEach((d, i) => { if (out[i + 1]) d.end = out[i + 1].start; });
  return out;
}

// files: name -> text of mods/ts3fixes/src. Returns every literal with the sinks it reaches ([] = not traced).
export function fixesSinks(files: Record<string, string>): SinkLit[] {
  const scans = Object.entries(files).map(([file, src]) => ({ file, src, ...scanCs(src), decls: decls(src) }));
  const sinks = new Map<string, Set<Kind>>(Object.entries(BASE).map(([k, v]) => [k, new Set([v])]));
  // wrappers: a method that hands one of its string parameters (or a value built from it) to a sink is a sink itself
  for (let round = 0, grew = true; grew && round < 6; round++) {
    grew = false;
    for (const s of scans) for (const d of s.decls) {
      if (!d.params.length || d.name in BASE || NOT_WRAPPER.test(d.name)) continue;
      const body = s.src.slice(d.start, d.end), taint = new Set(d.params);
      for (const m of body.matchAll(/(\w+)\s*=\s*([^;]*);/g)) if ([...taint].some(p => new RegExp(`\\b${p}\\b`).test(m[2]))) taint.add(m[1]);
      for (const c of s.calls) {
        if (c.at < d.start || c.at >= d.end || !sinks.has(c.name) || c.name === d.name || !c.idents.some(x => taint.has(x))) continue;
        const have = sinks.get(d.name) ?? new Set<Kind>(), n = have.size;
        for (const k of sinks.get(c.name)!) have.add(k);
        sinks.set(d.name, have); if (have.size > n) grew = true;
      }
    }
  }
  // identifiers handed to a sink: per file (variables) and over all files (methods, static fields)
  const all = new Map<string, Set<Kind>>(), note = (m: Map<string, Set<Kind>>, id: string, ks: Set<Kind>) => { const h = m.get(id) ?? new Set<Kind>(); for (const k of ks) h.add(k); m.set(id, h); };
  const perFile = scans.map(s => { const m = new Map<string, Set<Kind>>(); for (const c of s.calls) if (sinks.has(c.name)) for (const id of c.idents) { note(m, id, sinks.get(c.name)!); note(all, id, sinks.get(c.name)!); } return m; });
  const out: SinkLit[] = [];
  scans.forEach((s, si) => {
    const lineOf = (at: number) => s.src.slice(0, at).split('\n').length;
    for (const l of s.lits) {
      if (!l.segs.some(x => x.trim().length >= 2)) continue;
      const kinds = new Set<Kind>();
      for (const c of l.calls) for (const k of sinks.get(c) ?? []) kinds.add(k);
      if (!kinds.size) { // not inside a sink call: follow the variable, StringBuilder or method result it goes into
        const fn = [...s.decls].reverse().find(d => d.start <= l.at)?.name;
        const v = /^return\b/.test(l.stmt) ? '' : /(?:^|[\s(])([A-Za-z_]\w*)\s*\+?=(?!=)[^;]*$/.exec(l.stmt)?.[1] ?? (/^(Append|AppendLine|AppendFormat|Insert)$/.test(l.calls[l.calls.length - 1] ?? '') ? l.recv : '');
        for (const k of (v && perFile[si].get(v)) || (v && /^s[A-Z]/.test(v) && all.get(v)) || (fn && !NOT_WRAPPER.test(fn) && all.get(fn)) || []) kinds.add(k);
      }
      out.push({ segs: l.segs, kinds: [...kinds], where: `${s.file}:${lineOf(l.at)}` });
    }
  });
  return out;
}

// C string literals of the native sources, cut at printf fields; all count as written to the file (Log)
export const nativeLits = (src: string): string[][] => [...src.matchAll(/"((?:[^"\\\n]|\\.)*)"/g)]
  .map(m => m[1].replace(/\\(.)/g, (_, e) => e === 'n' ? '\n' : e === 't' ? '\t' : e).replace(/%%/g, '\u0001').replace(/%[-+ 0#]*[\d*]*(?:\.[\d*]+)?(?:hh|h|ll|l|z|I64)?[a-zA-Z]/g, HOLE).replace(/\u0001/g, '%').split(HOLE))
  .filter(s => s.some(x => x.trim().length >= 4));

// the literal text a regex starts with ('' = none usable): "^ts3fixes: farobj: park \\d+" -> anchored, "ts3fixes: farobj: park "
export function reLiteral(re: string): { anchored: boolean; lit: string } {
  const anchored = re.startsWith('^');
  let lit = '', i = anchored ? 1 : 0;
  for (; i < re.length; i++) {
    const c = re[i];
    if (c === '\\') { const e = re[i + 1]; if (e === undefined || /[dDwWsSbB0-9xupPk]/.test(e)) break; lit += e === 'n' ? '\n' : e === 't' ? '\t' : e; i++; continue; }
    if ('*?{'.includes(c)) { lit = lit.slice(0, -1); break; } // the character before is optional or repeated
    if ('.[(|+$)^'.includes(c)) break;
    lit += c;
  }
  for (let depth = 0, cls = false; i < re.length; i++) { // a top-level "|": the leading text is one alternative only
    const c = re[i];
    if (c === '\\') i++; else if (cls) cls = c !== ']'; else if (c === '[') cls = true; else if (c === '(') depth++; else if (c === ')') depth--; else if (c === '|' && depth === 0) return { anchored, lit: '' };
  }
  return { anchored, lit };
}

const agree = (a: string, b: string) => { const k = Math.min(a.length, b.length); return k >= Math.min(4, b.length) && a.slice(0, k) === b.slice(0, k); };
// an unanchored rule may start inside a source literal and run on into a field: "removal first: mode 1" on "footprint removal first: mode %d"
const runsOn = (s: string, lit: string) => { for (let k = Math.min(s.length, lit.length); k >= 6; k--) if (s.endsWith(lit.slice(0, k))) return true; return false; };
const strong = (segs: string[], lit: string, anchored: boolean) => anchored ? agree(segs[0], lit) : segs.some(s => s.includes(lit) || runsOn(s, lit));
const weak = (segs: string[], lit: string) => segs.some(s => s.includes(lit) || (s.length >= 6 && lit.includes(s)));

export type Verdict = 'file' | 'diag' | 'unknown' | 'unchecked' | 'ring-only' | 'unwritten';
type Judged = { verdict: Verdict; lit: string; where: string; prefixed: boolean };
const memo = new WeakMap<SinkMap, Map<string, Judged>>(); // queues repeat their rules: 11k rules, 1.1k distinct (2026-12-04)
export function judge(re: string, map: SinkMap): Judged {
  const m = memo.get(map) ?? new Map<string, Judged>(); memo.set(map, m);
  if (!m.has(re)) m.set(re, judge1(re, map));
  return m.get(re)!;
}
function judge1(re: string, map: SinkMap): Judged {
  const { anchored, lit: raw } = reLiteral(re), prefixed = raw.startsWith('ts3fixes: '), lit = prefixed ? raw.slice(10) : raw;
  const r = (verdict: Verdict, where = '') => ({ verdict, lit, where, prefixed });
  if (!prefixed && /^ts3native /.test(lit)) return r('file'); // the version line (queue.ts versionPinMiss checks it against the build)
  if (lit.trim().length < 4) return r('unchecked');
  const pick = <T,>(xs: T[], segs: (x: T) => string[]) => { const s = xs.filter(x => strong(segs(x), lit, anchored)); return { hits: s.length ? s : xs.filter(x => weak(segs(x), lit)), strong: s.length > 0 }; };
  const nat = prefixed ? { hits: [], strong: false } : pick(map.native, x => x), fx = pick(map.fixes, x => x.segs);
  if (nat.strong) return r('file');
  if (fx.hits.length) {
    const kinds = new Set(fx.hits.flatMap(h => h.kinds)), where = fx.hits.find(h => h.kinds.includes('ring'))?.where ?? fx.hits[0].where;
    if (kinds.has('file')) return r('diag', fx.hits.find(h => h.kinds.includes('file'))!.where);
    return r(fx.hits.every(h => h.kinds.length === 1 && h.kinds[0] === 'ring') ? 'ring-only' : 'unknown', where);
  }
  return r(nat.hits.length ? 'file' : 'unwritten');
}

export type Finding = { job: string; re: string; verdict: Verdict; problem: boolean; text: string };
// every logRequire rule of a queue (jobs' own; extraAsi and Apex rules read other logs). userDiagOn = the repo ini's [UserDiag] Enabled.
export function queueFindings(json: unknown, map: SinkMap, userDiagOn = true): Finding[] {
  const jobs: any[] = Array.isArray(json) ? json : (json as any)?.jobs ?? [], out: Finding[] = [];
  for (const j of jobs) for (const re of Object.keys(j?.logRequire ?? {})) {
    const v = judge(re, map), ud = j.ini?.['UserDiag.Enabled'], off = ud !== undefined ? Number(ud) === 0 : !j.iniBase && !userDiagOn;
    const f = (problem: boolean, text: string) => out.push({ job: String(j.id), re, verdict: v.verdict, problem, text: `${j.id}: logRequire /${re}/: ${text}` });
    if (v.verdict === 'ring-only') f(true, `"${v.lit}" is written only through ShortcutLog (${v.where}): that is a 40-line memory ring, never ts3native.log; send the line through DiagLine or drop the rule`);
    else if (v.verdict === 'unwritten') f(true, `no line of mods/ts3fixes/src or native/ts3native starts with or holds "${v.lit}"`);
    else if (v.verdict === 'diag' && off) f(true, `a ts3fixes DiagLine line (${v.where}) but the job runs with UserDiag.Enabled 0: nothing is written`);
    else if (v.verdict === 'diag' && !v.prefixed && reLiteral(re).anchored) f(false, `a ts3fixes DiagLine line (${v.where}) is logged as "ts3fixes: ${v.lit}...": an anchored rule needs that prefix`);
    else f(false, v.verdict);
  }
  return out;
}

export function loadMap(): SinkMap {
  const read = (dir: string, ext: RegExp) => Object.fromEntries(readdirSync(dir).filter(f => ext.test(f)).sort().map(f => [f, readFileSync(join(dir, f), 'utf8')]));
  // ts3agent handlers write repro marker lines to the same log ("stove-oven: arm 0 ..."): their literals count as written
  const agent = (dir: string): string[][] => readdirSync(dir, { withFileTypes: true }).flatMap(e => e.isDirectory() ? agent(join(dir, e.name)) : e.name.endsWith('.cs') ? scanCs(readFileSync(join(dir, e.name), 'utf8')).lits.map(l => l.segs).filter(s => s.some(x => x.trim().length >= 4)) : []);
  return { fixes: fixesSinks(read(FIXES_SRC, /\.cs$/)), native: [...Object.values(read(NATIVE_SRC, /\.(cpp|h)$/)).flatMap(nativeLits), ...agent(AGENT_SRC)] };
}
const repoUserDiag = () => { try { return !/=\s*0\s*$/.test(iniLine(readFileSync(join(NATIVE_SRC, 'ts3native.ini'), 'utf8'), 'UserDiag.Enabled')); } catch { return true; } };

function selfCheck(): void {
  // literal scan: a call's own literal, concatenation, holes, comments and char literals
  const s = scanCs('F("a {0} b", x); // G("no")\nchar c = \'"\'; G($"p{q("z")}r {{s}}" + @"v""w");');
  assert.deepEqual(s.lits.map(l => [l.segs.join('|'), l.calls.join('>')]), [['a | b', 'F'], ['p|r {s}', 'G'], ['v"w', 'G']]);
  assert.deepEqual(s.calls.map(c => c.name), ['F', 'G']);
  // sinks: direct, wrapper (parameter and a value built from it), variable, StringBuilder, static field in another file, method result.
  // Line shapes are the source's own: ShortcutLog(Actor.FullName + " -> " ...) Fixes.cs:3296, BgoLine BoatGetOutDiag.cs:139, DiagList UserDiag.cs.
  const A = `public static partial class Fixes {
    static void ShortcutLog(string line) { List<object> log = RecentLog(); log.Add(line); }
    static bool DiagLine(string s) { return DiagSend(2, 0); }
    static void BgoLine(string line) { sBgoLines++; DiagLine(line); }
    static bool DiagList(string head, List<string> items) { StringBuilder b = new StringBuilder(head); return DiagLine(b.ToString()); }
    static void Census() {
      ShortcutLog("farcensus: lots " + n + " sims " + m);
      DiagLine("settings on: " + list);
      BgoLine("boatgetout: " + sim);
      DiagList("script assemblies (" + n + "): ", names);
      string l = "deadrefs: sweep " + n; if (!DiagLine(l)) ShortcutLog(l);
      StringBuilder sb = new StringBuilder("farhold: "); sb.Append("released ").Append(n); DiagLine(sb.ToString());
      sClwLast = "clipwait: skipped " + n;
      ShortcutLog(Actor.FullName + " -> inside " + Target.Name);
      string t = "tooltip text here";
    }
    static string FhStatus() { return "farhub: status " + n; }
  }`, B = 'public static partial class Fixes { static void T() { DiagLine(sClwLast); DiagLine(FhStatus()); } }';
  const fx = fixesSinks({ 'A.cs': A, 'B.cs': B }), kindOf = (head: string) => fx.find(l => l.segs[0].startsWith(head))?.kinds.join(',');
  assert.equal(kindOf('farcensus: lots'), 'ring'); assert.equal(kindOf('settings on: '), 'file'); assert.equal(kindOf('boatgetout: '), 'file', 'wrapper');
  assert.equal(kindOf('script assemblies ('), 'file', 'wrapper through a StringBuilder'); assert.equal(kindOf('deadrefs: sweep'), 'file,ring', 'both sinks');
  assert.equal(kindOf('farhold: '), 'file', 'StringBuilder head'); assert.equal(kindOf('released '), 'file', 'Append'); assert.equal(kindOf('clipwait: skipped'), 'file', 'static field logged in another file');
  assert.equal(kindOf('farhub: status'), 'file', 'method result'); assert.equal(kindOf(' -> inside '), 'ring'); assert.equal(kindOf('tooltip text'), '', 'not traced');
  // native: Log("yieldrefuse: EA yield refused #%ld (thread %lu): %s", ...) yieldrefuse.cpp:80, the cas trim mode line, a version line
  const nat = nativeLits('Log("yieldrefuse: EA yield refused #%ld (thread %lu): %s", nr, id, line);\nLog("cas trim: on (docs/191 step 2), mode %d ", m); Log("100%% done \\"x\\" %s", s); x = "ab";');
  assert.deepEqual(nat, [['yieldrefuse: EA yield refused #', ' (thread ', '): ', ''], ['cas trim: on (docs/191 step 2), mode ', ' '], ['100% done "x" ', '']]);
  // regex literal: rules of real queues
  assert.deepEqual(reLiteral('^ts3fixes: settings on: (.*, )?kDnpSubjZero(, |$)'), { anchored: true, lit: 'ts3fixes: settings on: ' });
  assert.deepEqual(reLiteral('^cas trim: on \\(docs/191 step 2\\), mode 0 '), { anchored: true, lit: 'cas trim: on (docs/191 step 2), mode 0 ' });
  assert.deepEqual(reLiteral('^diag: mem #\\d+ mark ev=base '), { anchored: true, lit: 'diag: mem #' });
  assert.deepEqual(reLiteral('isweep done EP10 state done rows [1-9]'), { anchored: false, lit: 'isweep done EP10 state done rows ' });
  assert.equal(reLiteral('^ts3fixes: farobj: parks? ').lit, 'ts3fixes: farobj: park'); assert.equal(reLiteral('^save #\\d+ ok|^load ok').lit, '', 'top-level alternation');
  assert.equal(reLiteral('^a(b|c)d').lit, 'a'); assert.equal(reLiteral('^x[|]y+z').lit, 'x');
  // verdicts
  const map: SinkMap = { fixes: fx, native: nat }, v = (re: string) => judge(re, map).verdict;
  assert.equal(v('^ts3fixes: farcensus: lots \\d+ sims \\d+'), 'ring-only'); assert.equal(v('^farcensus: lots \\d+'), 'ring-only', 'without the prefix too');
  assert.equal(v('farcensus: lots'), 'ring-only', 'unanchored'); assert.equal(v('^ts3fixes: settings on: (.*, )?kX(, |$)'), 'diag');
  assert.equal(v('^ts3fixes: deadrefs: sweep [1-9]'), 'diag', 'DiagLine with a ring fallback is written'); assert.equal(v('^ts3fixes: farhold: released \\d+'), 'diag');
  assert.equal(v('^yieldrefuse: EA yield refused #\\d+ \\(thread'), 'file'); assert.equal(v('^cas trim: on \\(docs/191 step 2\\), mode 0 '), 'file', 'a literal value where the source has a printf field');
  assert.equal(v('yieldrefuse: EA yield refused #3 (thread 12'), 'file', 'unanchored, running on into a field'); assert.equal(v('d #3 xyz'), 'unwritten', 'under 6 shared characters is no match');
  assert.equal(v('^ts3native 0\\.36\\.238 '), 'file'); assert.equal(v('^ts3fixes: farcensuss: lots'), 'unwritten', 'a typo'); assert.equal(v('^ts3fixes: (.*, )?x'), 'unchecked');
  assert.equal(v('^ts3fixes: tooltip text here'), 'unknown', 'in the source, sink not traced'); assert.equal(v('^ts3fixes: yieldrefuse: EA yield'), 'unwritten', 'a native line is not a ts3fixes line');
  // mutation: the same source with the census line sent through DiagLine passes
  const fixed: SinkMap = { fixes: fixesSinks({ 'A.cs': A.replace('ShortcutLog("farcensus', 'DiagLine("farcensus'), 'B.cs': B }), native: nat };
  assert.equal(judge('^ts3fixes: farcensus: lots \\d+ sims \\d+', fixed).verdict, 'diag');
  // queue findings: problems, the UserDiag rule, the prefix warning
  const q = { jobs: [{ id: 'census', logRequire: { '^ts3fixes: farcensus: lots \\d+': 1, '^ts3fixes: settings on: ': 1 } }, { id: 'off', ini: { 'UserDiag.Enabled': 0 }, logRequire: { '^ts3fixes: settings on: ': 1, '^yieldrefuse: EA yield refused': 1 } },
    { id: 'bare', logRequire: { '^settings on: ': 1, 'settings on: ': 1 }, extraAsi: { logRequire: { '^nothing here': 1 } } }] };
  const f = queueFindings(q, map), probs = f.filter(x => x.problem).map(x => `${x.job} ${x.verdict}`);
  assert.deepEqual(probs, ['census ring-only', 'off diag'], 'the ring-only rule and the DiagLine rule with [UserDiag] off; a native rule needs no UserDiag');
  assert.match(f.find(x => x.problem)!.text, /^census: logRequire .* written only through ShortcutLog \(A\.cs:7\)/);
  assert.equal(f.filter(x => /needs that prefix/.test(x.text)).map(x => x.re).join(), '^settings on: ', 'anchored without the prefix: WARN; unanchored is fine');
  assert.equal(queueFindings(q, map, false).filter(x => x.problem).length, 5, 'repo ini with [UserDiag] off: every diag rule of a job that does not set it');
  assert.equal(queueFindings(q, fixed).filter(x => x.problem && x.job === 'census').length, 0, 'mutation: fixed source, no census problem');
  // the repo itself: the sink functions are found, known lines land where they are written
  const real = loadMap(), rv = (re: string) => judge(re, real).verdict;
  assert.ok(real.fixes.length > 5000 && real.native.length > 5000, 'sources read');
  assert.equal(rv('^ts3fixes: settings on: (.*, )?kFollowVeh(, |$)'), 'diag'); assert.equal(rv('^yieldrefuse: EA yield refused #\\d+'), 'file'); assert.equal(rv('^diag: mem #\\d+ mark ev=base '), 'file');
  assert.equal(repoUserDiag(), true, 'the repo ini ships [UserDiag] Enabled=1');
  assert.equal(rv('^ts3fixes: zzqx never written'), 'unwritten'); assert.equal(rv('removal first: mode 1'), 'file'); assert.equal(rv('stove-oven: arm 0 CookInOven seen'), 'file', 'a ts3agent marker line');
  console.log('log-sinks self-check ok');
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  const args = process.argv.slice(2);
  if (args.includes('--self-check')) selfCheck();
  else {
    const map = loadMap(), ud = repoUserDiag();
    let bad = 0;
    for (const p of args) {
      if (!existsSync(p)) { console.log(`log-sinks: ${p}: not there (deleted?), skipped`); continue; }
      const f = queueFindings(JSON.parse(readFileSync(p, 'utf8')), map, ud), probs = f.filter(x => x.problem), warns = f.filter(x => !x.problem && /needs that prefix/.test(x.text));
      for (const x of probs) console.log(`PROBLEM ${basename(p)}: ${x.text}`);
      for (const x of warns) console.log(`WARN ${basename(p)}: ${x.text}`);
      console.log(`log-sinks: ${basename(p)}: ${f.length} logRequire rule(s), ${probs.length} problem(s), ${warns.length} warning(s)`);
      bad += probs.length;
    }
    const n: Record<string, number> = {}, files = readdirSync(QUEUES).filter(f => f.endsWith('.json'));
    let rules = 0, probs = 0;
    for (const q of files) { try { for (const x of queueFindings(JSON.parse(readFileSync(join(QUEUES, q), 'utf8')), map, ud)) { rules++; n[x.verdict] = (n[x.verdict] ?? 0) + 1; if (x.problem) probs++; } } catch { n['bad json'] = (n['bad json'] ?? 0) + 1; } }
    console.log(`log-sinks: all queues (report only): ${files.length} queues, ${rules} logRequire rules, ${probs} would be flagged: ${Object.entries(n).sort((a, b) => b[1] - a[1]).map(([k, c]) => `${k} ${c}`).join(', ')}`);
    process.exitCode = bad ? 1 : 0;
  }
}
