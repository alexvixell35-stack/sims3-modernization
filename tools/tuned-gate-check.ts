// A fix whose install method decides at Fixes.Apply() time whether to patch, from a tuning ([Tunable] k-field, ShortcutOn,
// Instantiator.TuningSet), never installs from a package that turns it on: Apply runs in Instantiator's static
// constructor, before the tuning loader writes the fields, so every tuning reads its C# default (docs/124 §17.8). Such
// patches go in Fixes.ApplyTuned (app startup / first world load); hooks that always patch and read the switch per call
// are fine. Seen 2026-12-05: packages built `--on` printed `settings on: kBeeperEnd` but `swaps 0/1` for every hook gated
// that way (PRs 929-937).
//   node tools/tuned-gate-check.ts                 scan mods/ts3fixes/src, one line per hit, exit 1 on a hit not in ALLOW
//   node tools/tuned-gate-check.ts --src <dir>     scan another tree (a worktree of another branch)
//   node tools/tuned-gate-check.ts --self-check    unit checks on small fixtures, then the scan
// Second check: every [Tunable] bool has a line in the tuning XML (tools/setup/build-fixes.ts). Without one there is no value
// to flip in the package and `--on` refuses the switch (docs/12243: 17 OFF switches had none).
// Static text scan (comments and strings blanked, methods found by brace matching, calls followed by name, overloads
// merged): reachable = every method called from Fixes.Apply(), directly or through other methods, not inside a delegate
// or lambda and not through ApplyTuned. Hit = a reachable method with an `if` whose condition reads a tuning (or a local
// set from one) and whose body installs (Patch / SwapMethod / a method that does), or returns before a later install.
import { readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..');
const INSTALL = new Set(['Patch', 'SwapMethod']);
const DEFERRED_ROOTS = new Set(['ApplyTuned']);  // runs once the tuning is set
// known gates kept on purpose: method -> reason (a hit listed here prints as "allowed" and does not fail)
export const ALLOW: Record<string, string> = {
  ApplyCloudedIdentity: 'kCloudedStableIds: not usable yet, its runtime part stays off without the hooks (docs/12243)',
  ApplyCloudedRabbitHoleHousehold: 'kCloudedRabbitHoleHousehold: not usable yet, household job lots stay in without the hooks (docs/12243)',
  ApplyCloudedRabbitHoleLive: 'kCloudedMapTags: not usable yet, its runtime part stays off without the hooks (docs/12243)',
};
const KEYWORDS = new Set(['if', 'for', 'foreach', 'while', 'switch', 'catch', 'using', 'lock', 'fixed', 'return', 'new', 'typeof', 'sizeof',
  'nameof', 'base', 'this', 'delegate', 'default', 'checked', 'unchecked', 'else', 'do', 'try', 'finally', 'throw', 'get', 'set', 'when']);

// comments, strings and chars become spaces (offsets and line numbers stay)
export function strip(s: string): string {
  const out = s.split('');
  const blank = (a: number, b: number) => { for (let k = a; k < b; k++) if (out[k] !== '\n') out[k] = ' '; };
  let i = 0;
  while (i < s.length) {
    const c = s[i], d = s[i + 1];
    if (c === '/' && d === '/') { const e = s.indexOf('\n', i); const j = e < 0 ? s.length : e; blank(i, j); i = j; continue; }
    if (c === '/' && d === '*') { const e = s.indexOf('*/', i + 2); const j = e < 0 ? s.length : e + 2; blank(i, j); i = j; continue; }
    if (c === '@' && d === '"' || c === '$' && d === '@' && s[i + 2] === '"' || c === '@' && d === '$' && s[i + 2] === '"') {
      let j = s.indexOf('"', i) + 1;
      while (j < s.length) { if (s[j] === '"') { if (s[j + 1] === '"') { j += 2; continue; } break; } j++; }
      blank(i + 1, j); i = j + 1; continue;
    }
    if (c === '"' || c === "'") {
      let j = i + 1;
      while (j < s.length && s[j] !== c && s[j] !== '\n') j += s[j] === '\\' ? 2 : 1;
      blank(i + 1, j); i = j + 1; continue;
    }
    i++;
  }
  return out.join('');
}

function match(s: string, open: number): number {  // index of the bracket closing s[open], or -1
  const o = s[open], cl = o === '(' ? ')' : o === '{' ? '}' : ']';
  let depth = 0;
  for (let i = open; i < s.length; i++) {
    if (s[i] === o) depth++;
    else if (s[i] === cl && --depth === 0) return i;
  }
  return -1;
}

// delegate { } / delegate (...) { } / => { } / => expr bodies blanked: they run later, not at Apply time
export function dropDeferred(body: string): string {
  const out = body.split('');
  const blank = (a: number, b: number) => { for (let k = a; k < b; k++) if (out[k] !== '\n') out[k] = ' '; };
  const re = /\bdelegate\b\s*(\([^)]*\))?\s*\{|=>\s*/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(body))) {
    let open = m.index + m[0].length - 1;
    if (m[0].startsWith('=>')) {
      const j = m.index + m[0].length;
      if (body[j] === '{') open = j;
      else {  // expression lambda: up to the first , ) ; at depth 0
        let k = j, depth = 0;
        for (; k < body.length; k++) {
          const ch = body[k];
          if (ch === '(' || ch === '{' || ch === '[') depth++;
          else if (ch === ')' || ch === '}' || ch === ']') { if (depth === 0) break; depth--; }
          else if ((ch === ',' || ch === ';') && depth === 0) break;
        }
        blank(j, k); re.lastIndex = k; continue;
      }
    }
    const close = match(body, open);
    if (close < 0) break;
    blank(open + 1, close); re.lastIndex = close;
  }
  return out.join('');
}

export type Method = { name: string; file: string; line: number; body: string; params: string };

// every method (and local function / constructor) with a block body
export function methods(text: string, file: string): Method[] {
  const s = strip(text);
  const out: Method[] = [];
  const re = /\b(\w+)\s*\(/g;
  let m: RegExpExecArray | null;
  while ((m = re.exec(s))) {
    const name = m[1];
    if (KEYWORDS.has(name)) continue;
    const before = s.slice(Math.max(0, m.index - 40), m.index);
    if (/(\bnew|\.|:)\s*$/.test(before) || !/[\w>\]?]\s+$/.test(before)) continue;  // a declaration has a type before its name
    const pOpen = m.index + m[0].length - 1, pClose = match(s, pOpen);
    if (pClose < 0) continue;
    const after = /^\s*(where\b[^{;]*)?\{/.exec(s.slice(pClose + 1, pClose + 400));
    if (!after) continue;
    const bOpen = pClose + after[0].length, bClose = match(s, bOpen);
    if (bClose < 0) continue;
    out.push({ name, file, line: s.slice(0, m.index).split('\n').length, body: s.slice(bOpen + 1, bClose), params: s.slice(pOpen + 1, pClose) });
  }
  return out;
}

// names of the [Tunable] fields
export function tunables(text: string): Set<string> {
  const out = new Set<string>();
  for (const m of strip(text).matchAll(/\[\s*Tunable\s*\][^;=]*?\b(k\w+)\s*(=|;)/g)) out.add(m[1]);
  return out;
}

// [Tunable] bools without a line in the tuning XML
export function missingXml(files: { text: string }[], xml: string): string[] {
  const lines = new Set([...xml.matchAll(/^\s*<(k\w+)\s+value="/gm)].map(m => m[1]));
  const out: string[] = [];
  for (const f of files) for (const m of strip(f.text).matchAll(/\[\s*Tunable\s*\]([^;=]*?)\b(k\w+)\s*(?:=|;)/g))
    if (/\bbool\s+$/.test(m[1]) && !lines.has(m[2])) out.push(m[2]);
  return out;
}

export function readsTuning(expr: string, tun: Set<string>, locals: Set<string>): string | null {
  for (const m of expr.matchAll(/\b(?:Instantiator\s*\.\s*)?(k[A-Z]\w*)\b/g)) if (tun.has(m[1]) || /Instantiator/.test(m[0])) return m[0].replace(/\s+/g, '');
  const sc = /\b(ShortcutOn(?:Slow)?\s*\(|TuningSet\b)/.exec(expr);
  if (sc) return sc[1].replace(/\s*\($/, '(');
  for (const l of locals) if (new RegExp(`\\b${l}\\b`).test(expr)) return l;
  return null;
}

function callees(body: string, known: Set<string>): string[] {
  const out = new Set<string>();
  for (const m of body.matchAll(/(?<![\w.]|\.\s*)(?:Fixes\s*\.\s*)?\b(\w+)\s*\(/g)) if (known.has(m[1]) && !KEYWORDS.has(m[1])) out.add(m[1]);
  // Fixes.X( after a dot: the lookbehind above skips it, take it here
  for (const m of body.matchAll(/\bFixes\s*\.\s*(\w+)\s*\(/g)) if (known.has(m[1])) out.add(m[1]);
  return [...out];
}

// end (exclusive) of the statement starting at i: a block, or up to its ; (nested if/else kept whole)
function stmtEnd(s: string, i: number): number {
  while (i < s.length && /\s/.test(s[i])) i++;
  if (s[i] === '{') { const c = match(s, i); return c < 0 ? s.length : c + 1; }
  let depth = 0;
  for (let k = i; k < s.length; k++) {
    const ch = s[k];
    if (ch === '(' || ch === '{' || ch === '[') depth++;
    else if (ch === ')' || ch === '}' || ch === ']') depth--;
    else if (ch === ';' && depth === 0) {
      const rest = /^\s*else\b/.exec(s.slice(k + 1));
      return rest ? stmtEnd(s, k + 1 + rest[0].length) : k + 1;
    }
  }
  return s.length;
}

export type Hit = { method: string; file: string; line: number; gate: string; install: string; allowed?: string };

export function scan(files: { file: string; text: string }[], rootFile = 'Fixes.cs'): { hits: Hit[]; reachable: number; root: boolean } {
  const all: Method[] = [];
  const tun = new Set<string>();
  for (const f of files) { all.push(...methods(f.text, f.file)); for (const t of tunables(f.text)) tun.add(t); }
  const byName = new Map<string, Method[]>();
  for (const m of all) { m.body = dropDeferred(m.body); (byName.get(m.name) ?? byName.set(m.name, []).get(m.name)!).push(m); }
  const known = new Set(byName.keys());
  for (const n of INSTALL) known.delete(n);
  // installers: call Patch / SwapMethod, or a method that does (fixed point)
  const installs = new Set<string>(INSTALL);
  const instRe = () => new RegExp(`(?<![\\w])(${[...installs].join('|')})\\s*\\(`);
  for (let changed = true; changed;) {
    changed = false;
    const re = instRe();
    for (const [n, ms] of byName) if (!installs.has(n) && ms.some(m => re.test(m.body))) { installs.add(n); changed = true; }
  }
  const root = (byName.get('Apply') ?? []).find(m => m.file.endsWith(rootFile) && m.params.trim() === '');
  if (!root) return { hits: [], reachable: 0, root: false };
  const seen = new Set<string>(), queue = callees(root.body, known);
  while (queue.length) {
    const n = queue.pop()!;
    if (seen.has(n) || DEFERRED_ROOTS.has(n)) continue;
    seen.add(n);
    for (const m of byName.get(n) ?? []) queue.push(...callees(m.body, known));
  }
  const re = instRe();
  const hits: Hit[] = [];
  for (const n of seen) for (const m of byName.get(n) ?? []) {
    if (!installs.has(n)) continue;
    const b = m.body;
    const locals = new Set<string>();
    for (const d of b.matchAll(/\b(?:bool|var)\s+(\w+)\s*=([^;]*);/g)) if (readsTuning(d[2], tun, locals)) locals.add(d[1]);
    for (const d of b.matchAll(/\b(?:bool|var)\s+(\w+)\s*=([^;]*)/g)) {  // bool a = x, b = Instantiator.kY;
      for (const p of d[0].split(',').slice(1)) { const q = /^\s*(\w+)\s*=(.*)$/s.exec(p); if (q && readsTuning(q[2], tun, locals)) locals.add(q[1]); }
    }
    for (const f of b.matchAll(/\bif\s*\(/g)) {
      const cOpen = f.index! + f[0].length - 1, cClose = match(b, cOpen);
      if (cClose < 0) continue;
      const cond = b.slice(cOpen + 1, cClose);
      const gate = readsTuning(cond, tun, locals);
      if (!gate) continue;
      const end = stmtEnd(b, cClose + 1), then = b.slice(cClose + 1, end);
      const inBody = re.exec(then) ?? re.exec(cond);
      const later = /\breturn\b/.test(then) ? re.exec(b.slice(end)) : null;
      const inst = inBody ?? later;
      if (!inst) continue;
      const line = m.line + b.slice(0, cOpen).split('\n').length - 1;
      hits.push({ method: n, file: m.file, line, gate: `if (${cond.replace(/\s+/g, ' ').trim()})`, install: inst[1], allowed: ALLOW[n] });
      break;  // one per method
    }
  }
  hits.sort((a, b) => a.file.localeCompare(b.file) || a.line - b.line);
  return { hits, reachable: seen.size, root: true };
}

function readTree(src: string): { file: string; text: string }[] {
  return readdirSync(src).filter(f => f.endsWith('.cs')).sort().map(f => ({ file: f, text: readFileSync(join(src, f), 'utf8') }));
}

function selfCheck() {
  const fx = (body: string, extra = '') => [
    { file: 'Instantiator.cs', text: 'class Instantiator { [Tunable] public static bool kFoo = false; [Tunable] public static bool kBar = true;\n static Instantiator() { Fixes.Apply(); } }' },
    { file: 'Fixes.cs', text: `partial class Fixes {\n static void Patch(System.Type a, string b) { SwapMethod(null, null); }\n static byte[] SwapMethod(object a, object b) { return null; }\n public static void Apply()\n {\n${body}\n }\n internal static void ApplyTuned(string w) { ApplyLate(); }\n${extra}\n}` },
  ];
  const run = (body: string, extra = '') => scan(fx(body, extra)).hits.map(h => h.method);
  // early return on a tuning, then the patch: hit
  assert.deepEqual(run('ApplyA();', 'static void ApplyA() { if (!Instantiator.kFoo && !Instantiator.kBar) return; Patch(typeof(int), "X"); }'), ['ApplyA']);
  // the same method called only from ApplyTuned: no hit
  assert.deepEqual(run('', 'static void ApplyLate() { if (!Instantiator.kFoo) return; Patch(typeof(int), "X"); }'), []);
  // always patches, reads the switch in the hook: no hit
  assert.deepEqual(run('ApplyB();', 'static void ApplyB() { Patch(typeof(int), "X"); }\n class H { void Hook() { if (!ShortcutOn("foo")) return; } }'), []);
  // patch inside the gated block, through a helper, ShortcutOn gate: hit on the gating method
  assert.deepEqual(run('ApplyC();', 'static void ApplyC() { if (ShortcutOn("foo")) { Helper(); } }\n static void Helper() { Patch(typeof(int), "Y"); }'), ['ApplyC']);
  // transitive: Apply -> Group -> ApplyD, local bool from a tuning
  assert.deepEqual(run('Group();', 'static void Group() { ApplyD(); }\n static void ApplyD() { bool on = Instantiator.kFoo; if (!on) { Log(); return; } Patch(typeof(int), "Z"); }\n static void Log() { }'), ['ApplyD']);
  // called only from a world-load delegate registered in Apply: no hit
  assert.deepEqual(run('World.Loaded += delegate { ApplyE(); }; Hook(() => ApplyE());', 'static void ApplyE() { if (!Instantiator.kFoo) return; Patch(typeof(int), "W"); }\n static void Hook(object a) { }'), []);
  // a gate that only logs, patch unconditional: no hit
  assert.deepEqual(run('ApplyF();', 'static void ApplyF() { if (Instantiator.kFoo) Log(); Patch(typeof(int), "V"); }\n static void Log() { }'), []);
  // gate in a comment or string does not count
  assert.deepEqual(run('ApplyG();', 'static void ApplyG() { // if (!Instantiator.kFoo) return;\n Log("if (!Instantiator.kFoo) return;"); Patch(typeof(int), "U"); }\n static void Log(string s) { }'), []);
  // Fixes.-qualified call and bare tunable name
  assert.deepEqual(run('Fixes.ApplyH();', 'static void ApplyH() { if (kFoo) Patch(typeof(int), "T"); }'), ['ApplyH']);
  assert.equal(strip('a "x//y" /* z */ b').replace(/\s+/g, ' '), 'a " " b');
  // a bool without an XML line is named; one in a comment, a number and a listed bool are not
  assert.deepEqual(missingXml([{ text: '[Tunable] public static bool kFoo = false;\n[Tunable] public static bool kBar = true;\n// [Tunable] public static bool kOld = false;\n[Tunable] public static float kNum = 1f;' }],
    '<Current_Tuning>\n    <kBar value="True" />\n</Current_Tuning>'), ['kFoo']);
  console.log('tuned-gate-check self-check ok');
}

function main() {
  const argv = process.argv.slice(2);
  if (argv.includes('--self-check')) selfCheck();
  const si = argv.indexOf('--src');
  const src = si >= 0 ? resolve(argv[si + 1]) : join(ROOT, 'mods', 'ts3fixes', 'src');
  const files = readTree(src);
  const noXml = missingXml(files, readFileSync(join(src, '..', '..', '..', 'tools', 'setup', 'build-fixes.ts'), 'utf8'));
  const { hits, reachable, root } = scan(files);
  if (!root) { console.error(`tuned-gate-check: no Fixes.Apply() in ${src}`); process.exit(2); }
  for (const h of hits) console.log(`${h.allowed ? 'allowed' : 'HIT'}  ${h.method}  ${h.file}:${h.line}  ${h.gate} -> ${h.install}${h.allowed ? `  (${h.allowed})` : ''}`);
  const bad = hits.filter(h => !h.allowed);
  console.log(`tuned-gate-check: ${reachable} methods reachable from Fixes.Apply(), ${bad.length} tuning-gated install(s) outside ApplyTuned${hits.length - bad.length ? `, ${hits.length - bad.length} allowed` : ''}`);
  for (const k of noXml) console.log(`HIT  ${k}  no line in the tuning XML (tools/setup/build-fixes.ts): the switch cannot be set in the package`);
  console.log(`tuned-gate-check: ${noXml.length} bool tuning(s) without an XML line`);
  if (bad.length || noXml.length) process.exit(1);
}

main();
