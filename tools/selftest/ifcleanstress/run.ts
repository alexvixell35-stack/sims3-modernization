// Offline self-check of ifcleanstress (docs/2265): the game-independent rule (mods/ts3fixes/src/IfCleanStressCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/ifcleanstress/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'IfCleanStressTest.cs');
const core = 'IfCleanStressCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'ifcleanstress-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('IfCleanStress.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kIfCleanStress = false;')) fail('kIfCleanStress must exist, default off');
if (!fixes.includes('case "ifcleanstress": return Instantiator.kIfCleanStress;')) fail('ifcleanstress not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyIfCleanStress();')) fail('ApplyIfCleanStress must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyIfCleanStress()'), glue.indexOf('public class IfCleanStressHook'));
if (apply.indexOf('if (Instantiator.kIfCleanStress') < 0 || apply.indexOf('Patch(') < apply.indexOf('if (Instantiator.kIfCleanStress')) fail('swap only when the switch is True at load');
const hook = glue.slice(glue.indexOf('public bool RunHook()'), glue.indexOf('public bool RunOrig()'));
for (const s of ['ShortcutOn("ifcleanstress")', 'IfCleanStressCore.CheckStress(on, chained)', 'sIfStress.Invoke(self, null)', 'return false;', 'catch (Exception)', 'return RunOrig();'])
  if (!hook.includes(s)) fail('RunHook must contain ' + s);
if (hook.lastIndexOf('return RunOrig();') < hook.indexOf('catch (Exception)')) fail('RunHook must end with EA\'s run');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kIfCleanStress value="False" />')) fail('build-fixes.ts: must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8').replace(/\r\n/g, '\n');
const mutants: [string, string, string][] = [
  ['first run checked too', 'return on && chained;', 'return on;'],
  ['switch ignored', 'return on && chained;', 'return chained;'],
  ['never checked', 'return on && chained;', 'return false;'],
  ['first run counted', 'if (!chained || !stressed) return 0;', 'if (!stressed) return 0;'],
  ['off counted as stopped', 'return CheckStress(on, chained) ? 1 : 2;', 'return 1;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'IfCleanStressCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'ifcleanstress-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
