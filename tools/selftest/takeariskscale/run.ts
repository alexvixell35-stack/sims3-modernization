// Offline self-check of takeariskscale (docs/2220): the game-independent rule (mods/ts3fixes/src/TakeARiskScaleCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/takeariskscale/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'TakeARiskScaleTest.cs');
const core = 'TakeARiskScaleCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'takeariskscale-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('TakeARiskGuard.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kTakeARiskScale = false;')) fail('kTakeARiskScale must exist, default off');
if (!inst.includes('[Tunable] public static bool kTakeARiskScaleHh = false;')) fail('kTakeARiskScaleHh must exist, default off');
if (!fixes.includes('case "takeariskscale": return Instantiator.kTakeARiskScale;')) fail('takeariskscale not wired');
if (!fixes.includes('case "takeariskscalehh": return Instantiator.kTakeARiskScaleHh;')) fail('takeariskscalehh not wired');
const hook = glue.slice(glue.indexOf('public static void Hook(Career c)'), glue.indexOf('public static void Orig(Career c)'));
if (!hook.includes('TakeARiskScaleCore.Want(household, ShortcutOn("takeariskscale"), ShortcutOn("takeariskscalehh"))')) fail('both runtime switches must gate the scale');
if (!hook.includes('if (!scale && !ShortcutOn("takeariskguard")) { Orig(c); return; }')) fail('EA body when neither switch is on');
if (!hook.includes('if (scale) k = TakeARiskScaleCore.Scale(')) fail('the scale must apply only with the switch on');
if (!hook.includes('TakeARiskScaleCore.Outcome(n, o1 * k, o2 * k, o3 * k)')) fail('outcome must use the scaled chances');
if (!/catch \(Exception\)\s*\{[^}]*Orig\(c\); return;/.test(hook)) fail('a tunable miss must fall back to EA');
const hh = glue.slice(glue.indexOf('static bool RiskHousehold('), glue.indexOf('public static class TakeARiskHook'));
if (!hh.includes('d.Household == null || act == null || d.Household == act')) fail('unknown scope must count as household');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kTakeARiskScale value="False" />') || !bf.includes('<kTakeARiskScaleHh value="False" />')) fail('build-fixes.ts: both must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['EA scale', 'return 100f;', 'return 1f;'],
  ['sum unchecked', 'if (sum <= 0f || sum > 1.001f) return 1f;', ''],
  ['NaN passes', 'if (!(o1 >= 0f && o2 >= 0f && o3 >= 0f && o4 >= 0f)) return 1f;', ''],
  ['outcome 2 skipped', 'if (n < o1 + o2) return 2;', ''],
  ['inclusive bound', 'if (n < o1) return 1;', 'if (n <= o1) return 1;'],
  ['scope swapped', 'return player ? hhOn : on;', 'return player ? on : hhOn;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'TakeARiskScaleCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'takeariskscale-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
