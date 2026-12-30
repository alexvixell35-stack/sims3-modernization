// Shared by run.ts: cut one method out of a shipped source file, compile it against stubs, run it; mutants must fail.
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

export const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const OUT = join(ROOT, 'build', 'selftest', 'saveaudit');
mkdirSync(OUT, { recursive: true });
export const src = (f: string) => readFileSync(join(ROOT, f), 'utf8').replace(/\r\n/g, '\n');
export const fix = (f: string) => src('mods/ts3fixes/src/' + f);
let bad = 0;
export const check = (ok: boolean, what: string) => { console.log((ok ? 'PASS ' : 'FAIL ') + what); if (!ok) bad++; };
export const failures = () => bad;

// from the signature to its matching closing brace (no unbalanced braces in string literals of the methods used here)
export function method(s: string, sig: string): string {
  const i = s.indexOf(sig);
  if (i < 0) throw new Error('method not found: ' + sig);
  // braces in strings, chars and comments (mutant lines) do not count; same length, so the index holds
  const m = s.replace(/\/\/.*|\/\*[\s\S]*?\*\/|@"(?:[^"]|"")*"|"(?:[^"\\\r\n]|\\.)*"|'(?:[^'\\\r\n]|\\.)*'/g, (x) => ' '.repeat(x.length));
  let d = 0, j = m.indexOf('{', i);
  for (; j < m.length; j++) { if (m[j] === '{') d++; else if (m[j] === '}' && --d === 0) break; }
  return s.slice(i, j + 1);
}
// the anchor must occur exactly once (tools/selftest/mutant.ts)
export const swap = (s: string, a: string, b: string): string => once(s, a, b);
// The programs here answer by their Main's return value alone (0 = pass, any other number names the rule broken). An entry class calls
// that Main and turns an answer other than 0 into a FAIL line and exit 1, so only the program's own answer kills a mutant; a compile
// error, start failure, crash (a throw out of Main) or hang throws. Exit 1 also keeps an answer of 256 from reading as 0 on Linux.
const ENTRY = `static class SaEntry { static int Main() {
  foreach (System.Type t in typeof(SaEntry).Assembly.GetTypes()) {
    if (t == typeof(SaEntry)) continue;
    System.Reflection.MethodInfo m = t.GetMethod("Main", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic, null, System.Type.EmptyTypes, null);
    if (m == null) continue;
    object r = m.Invoke(null, null); int code = r is int ? (int)r : 0;
    if (code == 0) return 0;
    System.Console.WriteLine("FAIL saveaudit: the check answered " + code); return 1;
  }
  System.Console.WriteLine("saveaudit: no Main"); return 3;
} }`;
export function csharp(tag: string, code: string): boolean {
  const c = join(OUT, tag + '.cs'), e = join(OUT, tag + '-entry.cs'), exe = join(OUT, tag + '.exe');
  writeFileSync(c, code); writeFileSync(e, ENTRY);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/nowarn:0649,0414', '/main:SaEntry', `/out:${exe}`, c, e], { stdio: 'inherit' });
  return testPasses(exe, tag, 60000);
}
// the real code passes, every mutant of it fails (the test's own FAIL; an error is never a kill)
export function behaviour(name: string, build: (m: string) => string, real: string, mutants: [string, string][]) {
  let ok = false;
  try { ok = csharp(name, build(real)); } catch (x: any) { console.log(`  ${name}: ${String(x?.message ?? x).split('\n')[0].slice(0, 200)}`); }
  check(ok, name + ': shipped code');
  for (const [tag, m] of mutants) check(isKilled(`${name}-${tag}`, () => csharp(`${name}-${tag}`, build(m))), `${name}: mutant ${tag} killed`);
}
// wiring rules over a set of sources: none broken on the real ones, at least one on every mutant
export function wiring<T>(name: string, rules: (s: T) => string[], real: T, mutants: [string, T][]) {
  const e = rules(real);
  for (const m of e) console.log('  ' + m);
  check(e.length === 0, name + ': wiring');
  for (const [tag, s] of mutants) check(rules(s).length > 0, `${name}: mutant ${tag} killed`);
}
