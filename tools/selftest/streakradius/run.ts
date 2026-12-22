// Offline self-check of streakradius (docs/2121): the game-independent rule (mods/ts3fixes/src/StreakRadiusCore.cs), the wiring by
// source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/streakradius/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'StreakRadiusTest.cs');
const core = 'StreakRadiusCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'streakradius-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('StreakRadius.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kStreakRadius = false;')) fail('kStreakRadius must exist, default false');
if (!fixes.includes('case "streakradius": return Instantiator.kStreakRadius;')) fail('streakradius not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyStreakRadius();')) fail('ApplyStreakRadius must run from ApplyTuned');
if (!glue.includes('if (!Instantiator.kStreakRadius) return;')) fail('the hook installs only when the switch is on at load');
if (!glue.includes('ShortcutOn("streakradius")')) fail('the runtime switch must gate the change');
if (!/catch \(ResetException\) \{ throw; \}/.test(glue)) fail('a reset must pass through the hook');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kStreakRadius value="False" />')) fail('build-fixes.ts: kStreakRadius must ship False');
const wiring: [string, string][] = [
  ["a range in order must go straight to EA", "if (StreakRadiusCore.Swapped(minRadius, maxRadius) && StkInOrder((object)this as RoutingComponent, destObj, minRadius, maxRadius))"],
  ["EA's body must always run", "return RangeOrig(destObj, minRadius, maxRadius);"],
  ["only a Sim in Streak routing to a stereo", "if (s == null || !(destObj is IStereo) || !(s.CurrentInteraction is Sim.Streak)) return false;"],
  ["only Streak's two tuned radii", "if (!StreakRadiusCore.IsStreakCall(minRadius, maxRadius, (float)sStkMin.GetValue(null), (float)sStkMax.GetValue(null))) return false;"],
  ["switch off must count would and keep EA's call", "if (!ShortcutOn(\"streakradius\")) { c[kStkWould]++; return false; }"],
  ["an error must keep EA's call", "catch (Exception) { c[kStkErrors]++; }\n            return false;"],
];
for (const [what, text] of wiring) if (!glue.includes(text)) fail(what);
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ["no-max form swapped", "return maxRadius > 0f && minRadius > maxRadius;", "return minRadius > maxRadius;"],
  ["band swapped", "return maxRadius > 0f && minRadius > maxRadius;", "return maxRadius > 0f && minRadius != maxRadius;"],
  ["any max", "&& minRadius == tunedMax && maxRadius == tunedMin;", "&& minRadius == tunedMax;"],
  ["any min", "&& minRadius == tunedMax && maxRadius == tunedMin;", "&& maxRadius == tunedMin;"],
  ["never", "return Swapped(minRadius, maxRadius) && minRadius", "return !Swapped(minRadius, maxRadius) && minRadius"],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'streakradiusCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'streakradius-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
