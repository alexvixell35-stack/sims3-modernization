// A hook on an EA method that EA finds by an attribute must carry the same attribute (docs/604, correction of 2026-12-24).
// The game reads a method's attributes through its token and class, and Patch swaps both, so from then on the hooked method
// shows the attributes of the HOOK. Fixes.Apply() runs before EA's start-up scans: a score hooked without [ScoringFunction]
// is skipped by Autonomy.FindAllScoringFunctions and every order that uses it loses its score, whatever the fix's switch says.
// EA's side comes from the game's assemblies: methods with an attribute whose type EA's code loads (ldtoken), i.e. asks for.
// Our side is the source: any call with "EaMethod", ..., typeof(Hook), "HookMethod" (Patch, Hook and wrappers of them).
// shortcut: names in variables are not followed; the control below fails when the known hook is no longer read.
//   node tools/selftest/hookattr/run.ts [--src=<dir>]    (default mods/ts3fixes/src; needs game-copy/assemblies, so LOCAL_ONLY)
import { readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { decodeCi, methodIl, resolveMethodToken, tokenText, typeModel } from '../../managed-callgraph.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');

// Hooks that need not carry the attribute: "EaClass.Method Attribute" -> why.
const HARMLESS: Record<string, string> = {
  'AgeUp.RunNonPersistable TaskSaveSafe': 'only the save asks for it (TaskStateCollection.IsMethodSaveSafe), for a frame of a running task; '
    + 'while EA\'s body runs that frame is our stub, and Patch copies EA\'s header with token and class into the stub, so it still shows '
    + 'EA\'s attribute. Only our own wait before EA\'s body has begun is saved, when nothing of the age-up has started',
};

export type Asked = { type: string; attr: string };                 // the class (simple name) and attribute (without "Attribute")
export type Found = { target: string; hook: string; attr: string; file: string; ok: boolean };

// comments blanked, and with strings false string contents too; same length (hookbodies and swap-stack-audit run on import, so not theirs)
const mask = (s: string, strings: boolean) => s.replace(/\/\/[^\n]*|\/\*[\s\S]*?\*\/|@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*'/g,
  (x) => x[0] === '/' ? x.replace(/[^\n]/g, ' ') : strings || x.length < 2 ? x : '"' + ' '.repeat(x.length - 2) + '"');
const close = (code: string, open: number) => { let d = 0, i = open; for (; i < code.length; i++) { if ('([{'.includes(code[i])) d++; else if (')]}'.includes(code[i]) && --d === 0) break; } return i; };
function args(text: string, code: string, open: number): string[] {
  const out: string[] = [], end = close(code, open);
  for (let i = open + 1, from = i; i <= end; i++) {
    if ('([{'.includes(code[i])) i = close(code, i);
    else if (code[i] === ',' || i === end) { out.push(text.slice(from, i).trim()); from = i + 1; }
  }
  return out;
}
// every declaration of class.method with its modifiers and attributes
function declsOf(sources: string[], cls: string, name: string): string[] {
  const out: string[] = [];
  for (const code of sources) for (const c of code.matchAll(new RegExp(`\\bclass\\s+${cls}\\b[^{;()]*\\{`, 'g'))) {
    const from = c.index! + c[0].length - 1, body = code.slice(from, close(code, from));
    for (const m of body.matchAll(new RegExp(`(?<![\\w.])${name}\\s*\\([^)]*\\)\\s*\\{`, 'g'))) {
      let st = m.index!; while (st > 0 && !';{}'.includes(body[st - 1])) st--;
      out.push(body.slice(st, m.index!));
    }
  }
  return out;
}
const simple = (t: string) => t.trim().split(/[.+/]/).pop()!;
export function scan(files: Record<string, string>, ea: Map<string, Asked[]>): Found[] {
  const out: Found[] = [], sources = Object.values(files).map((s) => mask(s, false));
  for (const [file, src] of Object.entries(files)) {
    const text = mask(src, true), code = mask(src, false);
    for (const m of text.matchAll(/"(\w+)"/g)) {
      const asked = ea.get(m[1]);
      if (!asked) continue;
      let open = m.index! - 1, d = 0;                                // the call this literal is a direct argument of
      for (; open >= 0; open--) { if (')]}'.includes(code[open])) d++; else if ('([{'.includes(code[open]) && --d < 0) break; }
      if (open < 0 || code[open] !== '(') continue;
      const a = args(text, code, open), at = a.indexOf(m[0]);
      const hk = a.findIndex((x, i) => i > at && /^"\w+"$/.test(x));
      if (at < 1 || hk < 0) continue;                                // a lookup by name, no hook
      const target = /^typeof\(([^)]+)\)$/.exec(a[at - 1])?.[1];
      const hookCls = a.slice(at + 1, hk).reverse().map((x) => /^typeof\(([^)]+)\)$/.exec(x)?.[1]).find((x) => x);
      if (!hookCls) continue;
      const name = a[hk].slice(1, -1), decls = declsOf(sources, simple(hookCls), name);
      for (const w of asked) {
        if (target && simple(target) !== w.type) continue;
        const has = new RegExp(`\\[[^\\]]*\\b${w.attr}(Attribute)?\\b`);
        out.push({ target: `${w.type}.${m[1]}`, hook: `${simple(hookCls)}.${name}`, attr: w.attr, file, ok: decls.length > 0 && decls.every((x) => has.test(x)) });
      }
    }
  }
  return out;
}

// EA's methods with an attribute that EA's code asks for
function eaMethods(dir: string): Map<string, Asked[]> {
  const { asms } = typeModel(dir, []), carry: { m: any; attr: string }[] = [], asked = new Set<string>();
  for (const a of asms) {
    for (const r of a.tables[0x0c] ?? []) {
      const [pt, pi] = decodeCi('HasCustomAttribute', r[0]);
      if (pt !== 6) continue;
      const [ct, ci] = decodeCi('CustomAttributeType', r[1]);
      const c = resolveMethodToken(a, ((ct === 6 ? 0x06 : 0x0a) << 24) | ci);
      carry.push({ m: a.methods[pi - 1], attr: c.m ? c.m.type.full : c.stub!.split('::')[0] });
    }
    for (const m of a.methods) for (const i of methodIl(m.gi)?.ins ?? []) if (i.op === 0xd0) { const t = tokenText(a, i.tok); if (t.endsWith('Attribute')) asked.add(t); }
  }
  const out = new Map<string, Asked[]>();
  for (const { m, attr } of carry) if (asked.has(attr)) {
    const l = out.get(m.name) ?? out.set(m.name, []).get(m.name)!, w = { type: simple(m.type.full), attr: simple(attr).replace(/Attribute$/, '') };
    if (!l.some((x) => x.type === w.type && x.attr === w.attr)) l.push(w);
  }
  return out;
}

const fails: string[] = [], ok = (c: boolean, w: string) => { if (!c) fails.push(w); };
// fixtures
{
  const ea = new Map([['Score', [{ type: 'Bed', attr: 'ScoringFunction' }]]]);
  const run = (call: string, attr: string) => scan({ 'a.cs': `class F { static void A() { ${call} } class H { ${attr} public static float S(Sim a) { return 0f; } public static float SOrig(Sim a) { return 0f; } } }` }, ea).map((f) => f.ok).join();
  const patch = 'Patch(typeof(Bed), "Score", new Type[] { typeof(Sim) }, typeof(H), "S", "SOrig");';
  ok(run(patch, '') === 'false', 'a hook without the attribute must fail');
  ok(run(patch, '[Sims3.Gameplay.Autonomy.ScoringFunction]') === 'true', 'a hook with the attribute must pass');
  ok(run(patch, '// [ScoringFunction]\n') === 'false', 'a commented attribute must not count');
  ok(run('Wrap("x", typeof(Bed), "Score", null, typeof(H), "S", "SOrig");', '') === 'false', 'a wrapper of Patch must be read');
  ok(run('Patch(typeof(Sofa), "Score", null, typeof(H), "S", "SOrig");', '') === '', 'the method of another class must not count');
  ok(run('Find("Score"); string[] a = { "Score", "S" }; // Patch(typeof(Bed), "Score", typeof(H), "S", "SOrig");', '') === '', 'a lookup, a list and a comment are no hooks');
}
const dir = resolve(process.argv.find((x) => x.startsWith('--src='))?.slice(6) ?? join(ROOT, 'mods', 'ts3fixes', 'src'));
const ea = eaMethods(join(ROOT, 'game-copy', 'assemblies'));
ok((ea.get('GetBrushTeethScore') ?? []).some((x) => x.attr === 'ScoringFunction'), 'control: EA\'s [ScoringFunction] on GetBrushTeethScore not read from the assemblies');
const found = scan(Object.fromEntries(readdirSync(dir).filter((f) => f.endsWith('.cs')).map((f) => [f, readFileSync(join(dir, f), 'utf8')])), ea);
ok(found.some((f) => f.target === 'Sink.GetBrushTeethScore'), 'control: our hook on Sink.GetBrushTeethScore not read from the source');
const used = new Set<string>();
for (const f of found) {
  const key = `${f.target} ${f.attr}`;
  if (f.ok) continue;
  if (HARMLESS[key]) { used.add(key); continue; }
  fails.push(`${f.file}: ${f.hook} hooks ${f.target} without [${f.attr}]: EA finds the method by that attribute and would not see it any more`);
}
for (const k of Object.keys(HARMLESS)) ok(used.has(k), `HARMLESS entry matches nothing: ${k}`);
for (const f of fails) console.error('FAIL ' + f);
if (fails.length) process.exit(1);
console.log(`hookattr ok: ${ea.size} EA method names with an attribute EA asks for, ${found.length} hooks on them, ${used.size} known harmless`);
