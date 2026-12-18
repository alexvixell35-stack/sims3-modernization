// Offline self-check of moonzombie (docs/2087): the game-independent rules (mods/ts3fixes/src/MoonZombieCore.cs), the
// wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/moonzombie/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'MoonZombieTest.cs');
const core = 'MoonZombieCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'moonzombie-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('MoonZombie.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kMoonZombie = false;')) fail('kMoonZombie must exist, default off');
if (!fixes.includes('case "moonzombie": return Instantiator.kMoonZombie;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyMoonZombie();')) fail('ApplyMoonZombie must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyMoonZombie()'), glue.indexOf('public class MzPickHook'));
const gate = apply.indexOf('if (!Instantiator.kMoonZombie) return;'), p1 = apply.indexOf('Patch(');
if (gate < 0 || p1 < gate) fail('hooks must install only when kMoonZombie is True at load');
if (!apply.includes('"IsZombifiable", typeof(MzPickHook), "PickHook", "PickOrig"')) fail('IsZombifiable swap');
if (!apply.includes('"Run", typeof(MzRiseHook), "RunHook", "RunOrig"')) fail('BeReanimatedSolo.Run swap');
const pick = glue.slice(glue.indexOf('public static bool PickHook('), glue.indexOf('public static bool PickOrig('));
if (!pick.includes('MzCore.Pick(ShortcutOn("moonzombie"), simdesc != null && simdesc.IsZombie)')) fail('pick reads the runtime switch and IsZombie');
if (!pick.includes('return PickOrig(simdesc);')) fail('pick falls through to EA');
const rise = glue.slice(glue.indexOf('public bool RunHook()'), glue.indexOf('public bool RunOrig()'));
if (!rise.includes('HasElement(BuffNames.Zombie)')) fail('rise tests the Zombie buff before EA hides the Sim');
const tr = rise.indexOf('try { return RunOrig(); }'), fin = rise.indexOf('finally { MzAfterRun(ia, actor, on); }');
if (tr < 0 || fin < tr) fail('the reveal check must run after EA\'s Run on every exit (finally)');
const after = glue.slice(glue.indexOf('static void MzAfterRun('));
if (!after.includes('bi != null && bi.EffectsApplied')) fail('revealed = the kept buff instance had its effects applied');
if (!after.includes('actor.SetOpacity(1f, 0f);')) fail('a Sim with no reveal is made visible');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kMoonZombie value="False" />')) fail('build-fixes.ts: kMoonZombie must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['pick all', 'if (!isZombie) return Ea;\n            return on ? Act : Would;', 'return on ? Act : Would;'],
  ['pick off acts', 'if (!isZombie) return Ea;\n            return on ? Act : Would;', 'if (!isZombie) return Ea;\n            return Act;'],
  ['start ignores buff', 'if (!hasZombieBuff) return Ea;', 'return Ea;'],
  ['start off acts', 'if (!hasZombieBuff) return Ea;\n            return on ? Act : Would;', 'if (!hasZombieBuff) return Ea;\n            return Act;'],
  ['reveal always', 'if (revealed) return Ea;', ''],
  ['reveal never', 'if (revealed) return Ea;\n            return on ? Act : Would;', 'return Ea;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'MoonZombieCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'moonzombie-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
