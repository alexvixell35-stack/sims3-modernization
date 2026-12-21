// Offline self-check of mummyjarcount / plumbotlistenerdup (docs/2098): the game-independent rules
// (mods/ts3fixes/src/OccultGuards2Core.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc), or
// TS3_CSC on Linux.
//   node tools/selftest/occultguards2/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'OccultGuards2Test.cs');
const core = 'OccultGuards2Core.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'occultguards2-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('OccultGuards2.cs'), fixes = rd('Fixes.cs');
for (const [sw, k] of [['mummyjarcount', 'kMummyJarCount'], ['plumbotlistenerdup', 'kPlumbotListenerDup']]) {
  if (!inst.includes(`[Tunable] public static bool ${k} = true;`)) fail(`${k} must exist, default on`);
  if (!fixes.includes(`case "${sw}": return Instantiator.${k};`)) fail(`switch ${sw} not wired`);
}
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyOccultGuards2();')) fail('ApplyOccultGuards2 must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyOccultGuards2()'), glue.indexOf('static readonly SjStep sOg2JarStep'));
const g1 = apply.indexOf('if (Instantiator.kMummyJarCount'), p1 = apply.indexOf('SjRegister(sOg2JarStep)');
const g2 = apply.indexOf('if (Instantiator.kPlumbotListenerDup)'), p2 = apply.indexOf('"SetupInstantiatedSim"');
if (g1 < 0 || p1 < g1 || g2 < 0 || p2 < g2) fail('hooks must install only when their switch is True at load');
if (apply.includes('"SetupSimHandlers"')) fail('no load-path hook (SetupSimHandlers runs at load)');
// the shared GetMummyIngredients hook (SarcJarsShared.cs): EA's body once, unchanged, then every step with EA's count
const shared = rd('SarcJarsShared.cs');
const sh = shared.slice(shared.indexOf('public List<CollectableRelic> JarsHook('), shared.indexOf('public List<CollectableRelic> JarsOrig('));
if ((sh.match(/JarsOrig\(/g) ?? []).length !== 1 || !sh.includes('JarsOrig(sim, setInUse);')) fail('shared hook: EA call once, unchanged');
if (!sh.includes('int ea = list.Count;') || !sh.includes('sSjSteps[i](sim, ea, list)')) fail('shared hook: every step gets the count EA found');
if ((shared.match(/Patch\(/g) ?? []).length !== 1 || !shared.includes('if (sSjHooked) return true;')) fail('shared hook: installed once');
const jars = glue.slice(glue.indexOf('static void Og2Jars('), glue.indexOf('public class Og2RobotHook'));
if (!jars.includes('Og2Core.Jars(on, eaCount)')) fail('the step decides from EA\'s count, not the list an earlier step cut');
if (!jars.includes('SjTrim(list, Og2Core.Keep(eaCount))')) fail('on: the list is cut to the five EA marked');
const robot = glue.slice(glue.indexOf('public void SetupHook('), glue.indexOf('public void SetupOrig('));
if (robot.indexOf('SetupOrig(owningSim);') < 0 || robot.indexOf('SetupOrig(owningSim);') > robot.indexOf('Og2Dedupe(')) fail('EA setup runs first');
const dd = glue.slice(glue.indexOf('static void Og2Dedupe('));
if (!dd.includes('EventTracker.ContainsListener(cur)')) fail('the field listener must be registered before any other is removed');
if (!dd.includes('EventTypeId.kLeftConversation')) fail('only kLeftConversation listeners');
if (!dd.includes('d.Delegate.Target == (object)r')) fail('only this robot\'s listeners');
if (!dd.includes('"UpdateFacialVFXFromMood"')) fail('only the robot\'s face VFX mood handler');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const k of ['kMummyJarCount', 'kPlumbotListenerDup'])
  if (!bf.includes(`<${k} value="True" />`)) fail(`build-fixes.ts: ${k} must ship True`);
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['jars cut at five', 'if (found <= kJars) return Ea;', 'if (found < kJars) return Ea;'],
  ['jars never', 'if (found <= kJars) return Ea;', 'return Ea;'],
  ['jars off acts', 'if (found <= kJars) return Ea;\n            return on ? Act : Would;', 'if (found <= kJars) return Ea;\n            return Act;'],
  ['keep all', 'return found > kJars ? kJars : found;', 'return found;'],
  ['extra any owner', 'if (!ownedByThisRobot || isCurrent', 'if (isCurrent'],
  ['extra current', '|| isCurrent ', ''],
  ['extra no field', ' || !currentOk', ''],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'OccultGuards2Core.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'occultguards2-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
