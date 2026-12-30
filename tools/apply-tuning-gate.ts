// A [Tunable] switch read before the tuning loader ran holds its C# default. Fixes.Apply runs in Instantiator's static
// constructor, before the loader, so a gate there such as `if (!Instantiator.kCloudedRabbitHoleHousehold) return;` always
// returns (default false) or always patches (default true, the XML cannot turn it off). That left the clouded rabbit-hole
// household guards and the clouded stable-id hooks uninstalled for weeks (2026-12-08). Tuning-gated work goes in
// Fixes.ApplyTuned with a "tuned: <switch> on: ... patched|MISSING" line.
//   node tools/apply-tuning-gate.ts               gate, no game files: every static method reached by a direct call from
//                                                Instantiator's static constructor (Fixes.Apply and what it calls; bodies
//                                                of anonymous delegates and lambdas run later and are left out) must not
//                                                read a [Tunable] field, except the reads listed in ALLOW with a reason
//   node tools/apply-tuning-gate.ts --list        print every reached method that reads a tunable (allowed ones too)
//   node tools/apply-tuning-gate.ts --self-check  gate plus unit checks on small fixtures
import { readFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const ROOTS = ['Instantiator..cctor'];
// Fixes' runtime switch lookups: a name with no switch-table entry answers its tuning default (SwDefault)
const SWITCH_READERS = ['ShortcutOn', 'ShortcutOnSlow', 'SwDefault'];
// "<method> <tunable>": reads before the loader that are fine, each with its reason
// "<method> switch" covers every switch read of that method
const LOG_ONLY = 'a log line only: the hook goes in unconditionally and reads its switch per call; the line names the switches for tools/static/check-live-map.ts';
const ALLOW: Record<string, string> = {
  'Fixes.ApplyCleanDefer switch': LOG_ONLY,
  'Fixes.ApplyBcastOrder switch': 'the hook goes in unconditionally; the first and every 64th call re-read the switch',
  'Fixes.Fy15Repair switch': 'no-op in Apply, on or off: the pristine arrays are cloned from the live ones just before',
  'Fixes.ApplySeatClash switch': LOG_ONLY,
  'Fixes.ApplyMopClaim switch': LOG_ONLY,
  'Fixes.ApplyFamilyBath switch': LOG_ONLY,
};

export type Method = { cls: string; name: string; isStatic: boolean; body: string; raw: string; line: number };
export type Finding = { method: string; tunable: string; line: number; via: string };

// comments and string/char literals blanked (length and newlines kept), so braces and names inside them do not count
export function blank(src: string): string {
  let out = '';
  for (let i = 0; i < src.length; ) {
    const c = src[i], n = src[i + 1];
    let j = i;
    if (c === '/' && n === '/') { j = src.indexOf('\n', i); if (j < 0) j = src.length; }
    else if (c === '/' && n === '*') { j = src.indexOf('*/', i + 2); j = j < 0 ? src.length : j + 2; }
    else if (c === '@' && n === '"') { j = i + 2; while (j < src.length && !(src[j] === '"' && src[j + 1] !== '"')) j += src[j] === '"' ? 2 : 1; j++; }
    else if (c === '"' || c === "'") { j = i + 1; while (j < src.length && src[j] !== c && src[j] !== '\n') j += src[j] === '\\' ? 2 : 1; j++; }
    if (j === i) { out += c; i++; continue; }
    out += src.slice(i, j).replace(/[^\n]/g, ' ');
    i = j;
  }
  return out;
}

function close(s: string, open: number, a = '{', b = '}'): number {
  let d = 0;
  for (let i = open; i < s.length; i++) { if (s[i] === a) d++; else if (s[i] === b && --d === 0) return i; }
  return s.length - 1;
}

// anonymous delegate and lambda bodies blanked: they run when invoked, not when the enclosing method runs
export function dropDeferred(body: string): string {
  let s = body;
  for (;;) {
    const m = /\bdelegate\s*(\([^)]*\))?\s*\{|=>\s*/.exec(s);
    if (!m) return s;
    let a = m.index, e: number;
    if (m[0].startsWith('delegate')) e = close(s, m.index + m[0].length - 1);
    else {
      let i = m.index + m[0].length;
      if (s[i] === '{') e = close(s, i);
      else { let d = 0; for (; i < s.length; i++) { const c = s[i]; if ('([{'.includes(c)) d++; else if (')]}'.includes(c)) { if (d === 0) break; d--; } else if ((c === ',' || c === ';') && d === 0) break; } e = i - 1; }
      while (a > 0 && /[\w\s)]/.test(s[a - 1]) && !/[=,(;{]/.test(s[a - 1])) a--;  // the parameter list too
    }
    s = s.slice(0, a) + s.slice(a, e + 1).replace(/[^\n]/g, ' ') + s.slice(e + 1);
  }
}

const NOT_DECL = new Set(['if', 'for', 'foreach', 'while', 'switch', 'catch', 'using', 'lock', 'fixed', 'return', 'new', 'else', 'throw', 'in', 'is', 'as', 'case', 'typeof', 'sizeof', 'delegate', 'base', 'this']);

// the methods (and static constructors, named ".cctor") of one blanked source file
export function methods(text: string, raw = text): Method[] {
  const out: Method[] = [];
  const classes: { name: string; end: number }[] = [];
  const re = /\b(class|struct)\s+(\w+)[^{;]*\{|(\w+)\s*\(/g;
  for (let m; (m = re.exec(text)); ) {
    while (classes.length && classes[classes.length - 1].end < m.index) classes.pop();
    if (m[1]) { const o = m.index + m[0].length - 1; classes.push({ name: m[2], end: close(text, o) }); continue; }
    const name = m[3];
    if (NOT_DECL.has(name)) continue;
    const before = text.slice(Math.max(0, m.index - 200), m.index);
    const pre = /([\w>\]?]+)\s+$/.exec(before);
    if (!pre || NOT_DECL.has(pre[1]) || /[.=]\s*$/.test(before.slice(0, before.length - pre[0].length))) continue;
    const pClose = close(text, m.index + m[0].length - 1, '(', ')');
    const after = /^\s*(?::\s*(?:base|this)\s*\([^)]*\)\s*)?(?:where[^{;]*)?(\{|;|=>)/.exec(text.slice(pClose + 1));
    if (!after || after[1] !== '{') continue;
    const o = pClose + 1 + after[0].length - 1, e = close(text, o);
    const cls = classes.length ? classes[classes.length - 1].name : '';
    const lineStart = text.lastIndexOf('\n', m.index) + 1;
    const mods = text.slice(lineStart, m.index);
    const isStatic = /\bstatic\b/.test(mods);
    const ctor = name === cls;
    out.push({ cls, name: ctor ? (isStatic ? '.cctor' : '.ctor') : name, isStatic, body: text.slice(o, e + 1), raw: raw.slice(o, e + 1), line: text.slice(0, m.index).split('\n').length });
    re.lastIndex = e + 1;  // no methods inside a method
  }
  return out;
}

// [Tunable] field names
export function tunables(text: string): Set<string> {
  return new Set([...text.matchAll(/\[Tunable[^\]]*\][^;=]*?\b(k\w+)\s*[=;]/g)].map((m) => m[1]));
}

// mutant: ["deferred bodies counted", "const body = dropDeferred(m.body);", "const body = m.body;"]
// mutant: ["tunable reads ignored", "if (tun.has(r[0]))", "if (false)"]
// static methods reached from the roots by direct calls, and the tunables each of them reads
export function scan(ms: Method[], tun: Set<string>, roots: string[], sw = new Map<string, string>()): { reached: string[]; findings: Finding[] } {
  const byName = new Map<string, Method[]>();
  const classes = new Set(ms.map((m) => m.cls));
  for (const m of ms) if (m.isStatic) { const l = byName.get(m.name) ?? []; l.push(m); byName.set(m.name, l); }
  const key = (m: Method) => `${m.cls}.${m.name}`;
  const all = new Map(ms.map((m) => [key(m), m]));
  const seen = new Set<string>(), queue = roots.filter((r) => all.has(r));
  const parent = new Map<string, string>();
  const via = (k: string): string => { const p: string[] = []; for (let x: string | undefined = k; x; x = parent.get(x)) p.unshift(x); return p.join(' > '); };
  const findings: Finding[] = [];
  while (queue.length) {
    const k = queue.shift()!;
    if (seen.has(k)) continue;
    seen.add(k);
    const m = all.get(k)!;
    const body = dropDeferred(m.body);
    for (const c of body.matchAll(/(?:(\w+)\s*\.\s*)?\b(\w+)\s*\(/g)) {
      if (c[1] && !classes.has(c[1])) continue;  // instance call or a type we do not have
      if (/\bnew\s+$/.test(body.slice(Math.max(0, c.index! - 8), c.index))) continue;
      if (SWITCH_READERS.includes(c[2]) && !SWITCH_READERS.includes(m.name)) {  // a runtime switch read: no table yet, so the tuning default
        const a = /^\s*"(\w+)"/.exec(m.raw.slice(c.index! + c[0].length));
        const t = a ? sw.get(a[1]) : '?';  // a switch with a constant default reads no tuning
        if (t) findings.push({ method: k, tunable: a ? `switch ${a[1]} (${t})` : `switch <${c[2]} non-literal>`, line: m.line + body.slice(0, c.index).split('\n').length - 1, via: via(k) });
        continue;
      }
      const cands = (byName.get(c[2]) ?? []).filter((t) => !c[1] || t.cls === c[1] || c[1] === m.cls);
      const own = cands.filter((t) => t.cls === m.cls);  // an unqualified call binds in its own class first
      for (const t of c[1] || !own.length ? cands : own) { if (!parent.has(key(t)) && !seen.has(key(t))) parent.set(key(t), k); queue.push(key(t)); }
    }
    const lines = body.split('\n');
    lines.forEach((l, i) => {
      for (const r of l.matchAll(/\bk\w+\b/g)) if (tun.has(r[0])) findings.push({ method: k, tunable: r[0], line: m.line + i, via: via(k) });
    });
  }
  return { reached: [...seen], findings };
}

function repo() {
  const files = readdirSync(SRC).filter((f) => f.endsWith('.cs'));
  const ms: (Method & { file: string })[] = [];
  const tun = new Set<string>();
  for (const f of files) {
    const t = blank(readFileSync(join(SRC, f), 'utf8'));
    for (const n of tunables(readFileSync(join(SRC, f), 'utf8'))) tun.add(n);
    for (const m of methods(t, readFileSync(join(SRC, f), 'utf8'))) ms.push({ ...m, file: f });
  }
  const swd = ms.find((m) => m.name === 'SwDefault');
  return { ms, tun, sw: switchTunables(swd ? swd.raw : '') };
}

// switch name -> the tuning its default is (SwDefault's `case "a": case "b": return Instantiator.kX;` lines)
export function switchTunables(body: string): Map<string, string> {
  const sw = new Map<string, string>();
  for (const m of body.matchAll(/((?:case\s+"\w+"\s*:\s*)+)return\s+(?:Instantiator\.)?(k\w+)\s*;/g))
    for (const c of m[1].matchAll(/"(\w+)"/g)) sw.set(c[1], m[2]);
  return sw;
}

function allowKey(k: string, f: Finding): string | undefined {
  if (ALLOW[k]) return k;
  const sw = `${f.method} switch`;
  return f.tunable.startsWith('switch ') && ALLOW[sw] ? sw : undefined;
}

function runGate(list: boolean): number {
  const { ms, tun, sw } = repo();
  const { reached, findings } = scan(ms, tun, ROOTS, sw);
  const file = new Map(ms.map((m) => [`${m.cls}.${m.name}`, m.file]));
  const uniq = new Map<string, Finding>();
  for (const f of findings) { const k = `${f.method} ${f.tunable}`; if (!uniq.has(k)) uniq.set(k, f); }
  let bad = 0;
  for (const [k, f] of uniq) {
    const ak = allowKey(k, f);
    const ok = ak ? ALLOW[ak] : undefined;
    if (!ok) bad++;
    if (!ok || list) console.log(`${ok ? 'allowed' : 'FAIL'} ${file.get(f.method)}:${f.line} ${f.method} reads ${f.tunable} before the tuning loader ran (C# default only)${ok ? ': ' + ok : ': move the gate to Fixes.ApplyTuned with a tuned: line'}${list ? ` [${f.via}]` : ''}`);
  }
  const used = new Set([...uniq].map(([k, f]) => allowKey(k, f)));
  for (const k of Object.keys(ALLOW)) if (!used.has(k)) { bad++; console.log(`FAIL ALLOW entry "${k}" matches nothing: remove it`); }
  if (reached.length < 50 || tun.size < 100) { console.log(`FAIL scan looks broken: ${reached.length} methods reached, ${tun.size} tunables`); return 1; }
  if (!bad) console.log(`apply-tuning-gate: ${reached.length} methods run before the tuning loader, none reads one of ${tun.size} tunables (${Object.keys(ALLOW).length} allowed)`);
  return bad ? 1 : 0;
}

function selfCheck(): void {
  assert.equal(blank('a "x{" // }\nb'), 'a      //  \nb'.replace('//', '  '));
  const tun = tunables(`        [Tunable] public static bool kOn = false;   // c\n        [Tunable] public static int kN;\n        public const int kConst = 4;`);
  assert.deepEqual([...tun], ['kOn', 'kN']);
  const src = blank(`
namespace N {
    public class Instantiator {
        [Tunable] public static bool kOn = false;
        static Instantiator() {
            try { Fixes.Apply(); } catch (Exception) { }
            World.OnStartupAppEventHandler += delegate { Fixes.ApplyTuned("x"); };
        }
    }
    public static partial class Fixes {
        public static void Apply()
        {
            ApplyGood();
            ApplyBad(); // kOn in a comment
            Hook h = new Hook(); h.Run();
            sAlarm = delegate(object o) { if (Instantiator.kOn) ApplyLater(); };
            Later(x => Instantiator.kOn && x, 1);
        }
        static void ApplyGood() { Patch(typeof(A), "B", typeof(H), "C", "D"); }
        static void ApplyBad()
        {
            if (!Instantiator.kOn) return;   // the 12-08 shape
            Patch(typeof(A), "B", typeof(H), "C", "D");
        }
        static bool Patch(Type a, string b, Type c, string d, string e) { return true; }
        static void ApplyLater() { if (Instantiator.kN > 0) { } }
        internal static void ApplyTuned(string when) { if (Instantiator.kOn) ApplyLater(); }
        static void Later(Func<bool, bool> f, int i) { }
    }
    class Hook { public void Run() { if (Instantiator.kOn) { } } }
}`);
  const ms = methods(src);
  assert.deepEqual(ms.map((m) => `${m.cls}.${m.name}`), ['Instantiator..cctor', 'Fixes.Apply', 'Fixes.ApplyGood', 'Fixes.ApplyBad', 'Fixes.Patch', 'Fixes.ApplyLater', 'Fixes.ApplyTuned', 'Fixes.Later', 'Hook.Run']);
  const r = scan(ms, new Set(['kOn', 'kN']), ROOTS);
  assert.deepEqual(r.reached.sort(), ['Fixes.Apply', 'Fixes.ApplyBad', 'Fixes.ApplyGood', 'Fixes.Later', 'Fixes.Patch', 'Instantiator..cctor']);
  assert.deepEqual(r.findings.map((f) => `${f.method}:${f.tunable}:${f.line}`), ['Fixes.ApplyBad:kOn:21']);
  // runtime switch reads: a switch whose default is a tuning counts, a constant default does not; an unqualified call binds
  // in its own class (Fixes.Hook, not the nested hook class's Hook)
  const sw = switchTunables(`switch (name) { case "a": case "b": return Instantiator.kOn; case "c": return true; }`);
  assert.deepEqual([...sw], [['a', 'kOn'], ['b', 'kOn']]);
  const raw2 = `
    public class Instantiator { static Instantiator() { Fixes.Apply(); } }
    public static partial class Fixes {
        public static void Apply() { if (ShortcutOn("a") || ShortcutOn("c")) { } Hook(); }
        static void Hook() { }
        static bool ShortcutOn(string n) { return SwDefault(n); }
        static bool SwDefault(string n) { return Instantiator.kOn; }
        public static class H { public static void Hook() { if (Instantiator.kOn) { } } }
    }`;
  const r2 = scan(methods(blank(raw2), raw2), new Set(['kOn']), ROOTS, sw);
  assert.deepEqual(r2.findings.map((f) => `${f.method}:${f.tunable}`), ['Fixes.Apply:switch a (kOn)']);
  assert.ok(!r2.reached.includes('H.Hook') && r2.reached.includes('Fixes.Hook'));
  assert.equal(runGate(false), 0, 'repo gate');
  console.log('apply-tuning-gate self-check ok');
}

if (process.argv.includes('--self-check')) selfCheck();
else process.exit(runGate(process.argv.includes('--list')));
