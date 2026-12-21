// Offline self-check of the occult mask fixes (docs/2366): the game-independent rules
// (mods/ts3fixes/src/OccultMaskCore.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc),
// or TS3_CSC on Linux.
//   node tools/selftest/occultmask/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'OccultMaskTest.cs');
const core = 'OccultMaskCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'occultmask-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('OccultMask.cs'), fixes = rd('Fixes.cs');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const [sw, field] of [['occultmask', 'kOccultMask'], ['occultmaskhh', 'kOccultMaskHh']]) {
  if (!inst.includes(`[Tunable] public static bool ${field} = false;`)) fail(`${field} must exist, default off`);
  if (!fixes.includes(`case "${sw}": return Instantiator.${field};`)) fail(`${sw} not wired`);
  if (!bf.includes(`<${field} value="False" />`)) fail(`build-fixes.ts: ${field} must ship False`);
}
if (!glue.includes('ShortcutOn(sim.IsInActiveHousehold ? "occultmaskhh" : "occultmask")')) fail('household Sims must read occultmaskhh');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyOccultMask();')) fail('ApplyOccultMask must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyOccultMask()'), glue.indexOf('static bool OmOn('));
if (apply.indexOf('if (!Instantiator.kOccultMask && !Instantiator.kOccultMaskHh) return;') < 0 || apply.indexOf('Patch(') < apply.indexOf('return;')) fail('swap only when a switch is True at load');
if (!glue.includes('return AllowedOrig(sim) && !OmPackBlocked(sim);')) fail('backpack: EA decides first');
if (!glue.includes('if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;')) fail('Test: EA decides first');
const decay = glue.slice(glue.indexOf('public float DecayHook('), glue.indexOf('public float DecayOrig('));
if (decay.indexOf('DecayOrig(') > decay.indexOf('m.Commodity != CommodityKind.Temperature')) fail('DecayHook must run EA first');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8').replace(/\r\n/g, '\n');
const mutants: [string, string, string][] = [
  ['single type blocked', 'return on && TwoOrMore(types) && (types & noPack) != 0;', 'return on && (types & noPack) != 0;'],
  ['pack switch ignored', 'return on && TwoOrMore(types) && (types & noPack) != 0;', 'return TwoOrMore(types) && (types & noPack) != 0;'],
  ['any pair blocked', 'return on && TwoOrMore(types) && (types & noPack) != 0;', 'return on && TwoOrMore(types);'],
  ['single vampire floored', 'if (!on || (types & vampire) == 0 || types == vampire) return false;', 'if (!on || (types & vampire) == 0) return false;'],
  ['floor switch ignored', 'if (!on || (types & vampire) == 0 || types == vampire) return false;', 'if ((types & vampire) == 0 || types == vampire) return false;'],
  ['imaginary real ignored', 'bool bothCaps = (types | tempOccults) != tempOccults && !imaginaryReal;', 'bool bothCaps = (types | tempOccults) != tempOccults;'],
  ['two caps ignored', 'return !bothCaps && !coldImmune && !polarBear;', 'return !coldImmune && !polarBear;'],
  ['cold immune ignored', 'return !bothCaps && !coldImmune && !polarBear;', 'return !bothCaps && !polarBear;'],
  ['polar bear ignored', 'return !bothCaps && !coldImmune && !polarBear;', 'return !bothCaps && !coldImmune;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'OccultMaskCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'occultmask-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
