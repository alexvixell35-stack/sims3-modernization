// Shared by tools/selftest/alarmcarryshell/run.ts and tools/selftest/childplaceholder/run.ts: runs one real source file of
// mods/ts3fixes/src on the model world of AlarmModel.cs, then source mutants that must FAIL. Windows (.NET Framework csc).
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');

export type Mutant = [name: string, from: string, to: string];
const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
function cut(f: string, a: string, b: string): string {
  const t = src(f), from = t.indexOf(a), to = t.indexOf(b, from);
  if (from < 0 || to < 0) { console.log(`FAIL: ${a.trim()} not found in ${f}`); process.exit(1); }
  return t.slice(from, to);
}

// source = the file under test, more = other real sources it needs, test = the test's .cs
export function modelTest(NAME: string, source: string, more: string[], test: string, mutants: Mutant[], equivalent: [name: string, why: string][]): void {
  mkdirSync(out, { recursive: true });
  const body = src(source);
  // small real helpers the shell uses
  const helpers = 'using System;\nusing System.Collections.Generic;\nusing System.Reflection;\nusing System.Runtime.CompilerServices;\nusing Sims3.Gameplay.Utilities;\nnamespace Ts3Fixes\n{\n    public static partial class Fixes\n    {\n'
    + cut('CloudedCatchUp.cs', '        static FieldInfo sCxTimers', '        static ulong sCxPick;')
    + cut('CloudedCatchUp.cs', '        static bool CxReflect()', '        // page-in entry')
    + cut('CloudedSaveLoad.cs', '        sealed class CslRefEq', '        const BindingFlags kCslStatic') + '    }\n}\n';
  const libText = [readFileSync(test, 'utf8'), readFileSync(join(import.meta.dirname, 'AlarmModel.cs'), 'utf8'), helpers, ...['CloudedAlarmCarryCore.cs', 'DelegateBind.cs', ...more].map(src)];

  // One exe holds a batch of mutants, each with its own copy of the test under its own namespaces (Ts3Fixes -> T3, Sims3 -> G3), and
  // runs the one it is asked for: a virus scan of one fresh exe per mutant took most of the run time. Each mutant has its own process.
  function build(codes: string[], tag: string): string | null {
    const exe = join(out, `${NAME}-test${tag}.exe`), files: string[] = [];
    const put = (n: string, t: string) => { const f = join(out, `${NAME}${tag}-${n}.cs`); writeFileSync(f, t); files.push(f); };
    codes.forEach((c, i) => [c, ...libText].forEach((t, j) => put(`${i}-${j}`, t.replace(/\bTs3Fixes\b/g, 'T' + i).replace(/\bSims3\b/g, 'G' + i))));
    put('main', `static class Pick { static int Main(string[] a) { switch (a[0]) { ${codes.map((_, i) => `case "${i}": return T${i}.Fixes.Main();`).join(' ')} } return 2; } }\n`);
    try {
      execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414,0162,0219', '/platform:x86', '/langversion:5', '/main:Pick', `/out:${exe}`, ...files], { stdio: tag ? 'ignore' : 'inherit' });
      return exe;
    } catch { return null; }
  }
  // the test's output, or null when it failed
  function run(exe: string, i: number, show = false): string | null {
    try { return String(execFileSync(exe, [String(i)], { stdio: ['ignore', 'pipe', 'ignore'], timeout: 300000 })); }
    catch (e: any) { if (show) console.log(String(e.stdout)); return null; }
  }

  const exe0 = build([body], ''), ok = exe0 && run(exe0, 0, true);
  if (!ok) { console.log(`FAIL ${NAME}: the real source`); process.exit(1); }
  const cases = / (\d+) cases/.exec(ok)?.[1];

  let bad = 0;
  const fail = (why: string) => { console.log('FAIL mutant ' + why); bad++; };
  const todo = mutants.filter(([name, a]) => { const n = body.split(a).length - 1; if (n !== 1) fail(`text found ${n} times: ${name}`); return n === 1; });
  const BATCH = 20;
  for (let at = 0; at < todo.length; at += BATCH) {
    const part = todo.slice(at, at + BATCH), code = part.map(([, a, b]) => body.replace(a, () => b));
    const exe = build(code, '-mut');
    part.forEach(([name], i) => {
      const one = exe ?? build([code[i]], '-mut');   // a batch that does not compile: one by one
      if (!one) fail('does not compile: ' + name);
      else if (run(one, exe ? i : 0) !== null) fail('survived: ' + name);
    });
  }
  for (const [name, why] of equivalent) console.log(`equivalent: ${name} (${why})`);
  if (bad) process.exit(1);
  console.log(`${NAME}: ${cases} cases ok, ${mutants.length}/${mutants.length} mutants killed`);
}
