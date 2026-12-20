// Offline self-check of boatsamenull / daycaresitnull (docs/2235): the game-independent rule
// (mods/ts3fixes/src/NullSimGuardCore.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc), or
// TS3_CSC on Linux.
//   node tools/selftest/nullsimguard/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'NullSimGuardTest.cs');
const core = 'NullSimGuardCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'nullsimguard-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('NullSimGuard.cs'), fixes = rd('Fixes.cs');
for (const [k, sw] of [['kBoatSameNull', 'boatsamenull'], ['kDaycareSitNull', 'daycaresitnull']]) {
  if (!inst.includes(`[Tunable] public static bool ${k} = false;`)) fail(`${k} must exist, default off`);
  if (!fixes.includes(`case "${sw}": return Instantiator.${k};`)) fail(`${sw} not wired`);
}
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyNullSimGuard();')) fail('ApplyNullSimGuard must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyNullSimGuard()'), glue.indexOf('public class BoatSameNullHook'));
const g1 = apply.indexOf('if (Instantiator.kBoatSameNull)'), p1 = apply.indexOf('Patch(typeof(Boat)');
const g2 = apply.indexOf('if (Instantiator.kDaycareSitNull)'), p2 = apply.indexOf('Patch(typeof(DaycareSituation)');
if (g1 < 0 || p1 < g1 || g2 < p1 || p2 < g2) fail('each swap only when its switch is True at load');
const boat = glue.slice(glue.indexOf('public static bool SameBoatHook('), glue.indexOf('public static bool SameBoatOrig('));
for (const s of ['ShortcutOn("boatsamenull")', 'NullSimGuardCore.WithoutNulls(sims)', 'return SameBoatOrig(kept);', 'return SameBoatOrig(sims);', 'catch (Exception)'])
  if (!boat.includes(s)) fail('SameBoatHook must contain ' + s);
if (boat.lastIndexOf('return SameBoatOrig(sims);') < boat.indexOf('return SameBoatOrig(kept);')) fail('SameBoatHook must end with EA\'s call on the original list');
const day = glue.slice(glue.indexOf('public static DaycareSituation DaycareHook('), glue.indexOf('public static DaycareSituation DaycareOrig('));
for (const s of ['ShortcutOn("daycaresitnull")', 'sim == null || sim.Autonomy == null || sim.Autonomy.SituationComponent == null', 'return DaycareOrig(sim);', 'catch (Exception)'])
  if (!day.includes(s)) fail('DaycareHook must contain ' + s);
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kBoatSameNull value="False" />') || !bf.includes('<kDaycareSitNull value="False" />')) fail('build-fixes.ts: both must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8').replace(/\r\n/g, '\n');
const mutants: [string, string, string][] = [
  ['always a copy', 'return sawNull ? kept : null;', 'return kept;'],
  ['never a copy', 'return sawNull ? kept : null;', 'return null;'],
  ['nulls kept', 'else kept.Add(x);', 'kept.Add(x);'],
  ['stops at first null', 'if (x == null) sawNull = true;', 'if (x == null) { sawNull = true; break; }'],
  ['null sequence copied', 'if (items == null) return null;', 'if (items == null) return new List<T>();'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'NullSimGuardCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'nullsimguard-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
