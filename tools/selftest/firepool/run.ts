// Offline self-check of the fire, repoman and pool fixes (docs/2367): the game-independent rules
// (mods/ts3fixes/src/FirePoolCore.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc),
// or TS3_CSC on Linux.
//   node tools/selftest/firepool/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'FirePoolTest.cs');
const core = 'FirePoolCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'firepool-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('FirePool.cs'), fixes = rd('Fixes.cs');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const apply = glue.slice(glue.indexOf('static void ApplyFirePool()'), glue.indexOf('public class FpFireHook'));
for (const [sw, field] of [['firesvcnull', 'kFireSvcNull'], ['reporeschedfire', 'kRepoReschedFire'], ['poolstraypet', 'kPoolStrayPet']]) {
  if (!inst.includes(`[Tunable] public static bool ${field} = false;`)) fail(`${field} must exist, default off`);
  if (!fixes.includes(`case "${sw}": return Instantiator.${field};`)) fail(`${sw} not wired`);
  if (!bf.includes(`<${field} value="False" />`)) fail(`build-fixes.ts: ${field} must ship False`);
  if (!glue.includes(`ShortcutOn("${sw}")`)) fail(`${sw}: hook must read its switch`);
  const gate = apply.indexOf(`if (Instantiator.${field}`);
  if (gate < 0 || apply.indexOf('Patch(', gate) < gate) fail(`${sw}: swap only when the switch is True at load`);
}
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyFirePool();')) fail('ApplyFirePool must be called from ApplyTuned (tuning-gated)');
const fire = glue.slice(glue.indexOf('public bool ReactHook('), glue.indexOf('public bool ReactOrig('));
if (!fire.includes('catch (NullReferenceException)') || !fire.includes(')) throw;')) fail('ReactHook catches only NullReferenceException and rethrows the rest');
const pool = glue.slice(glue.indexOf('public bool RunHook()'), glue.indexOf('public bool RunOrig()'));
if (!pool.includes('catch (NullReferenceException)') || !pool.includes(')) throw;')) fail('pool RunHook catches only NullReferenceException and rethrows the rest');
const repo = glue.slice(glue.indexOf('public void InitHook('), glue.indexOf('public void InitOrig('));
if (repo.lastIndexOf('InitOrig(parent);') < repo.lastIndexOf('return;')) fail('InitHook must end with EA\'s Init');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8').replace(/\r\n/g, '\n');
const mutants: [string, string, string][] = [
  ['swallow with situation', 'return on && hadService && !hasSituationNow;', 'return on && hadService;'],
  ['swallow any actor', 'return on && hadService && !hasSituationNow;', 'return on && !hasSituationNow;'],
  ['swallow off', 'return on && hadService && !hasSituationNow;', 'return hadService && !hasSituationNow;'],
  ['repo first visit', 'if (!fire || !rescheduled) return 0;', 'if (!fire) return 0;'],
  ['repo no fire', 'if (!fire || !rescheduled) return 0;', 'if (!rescheduled) return 0;'],
  ['repo off acts', 'return on ? 1 : 2;', 'return 1;'],
  ['pool home pet', 'return on && isPet && homeless && swimming && distress && realLot;', 'return on && isPet && swimming && distress && realLot;'],
  ['pool world lot', 'return on && isPet && homeless && swimming && distress && realLot;', 'return on && isPet && homeless && swimming && distress;'],
  ['pool no distress', 'return on && isPet && homeless && swimming && distress && realLot;', 'return on && isPet && homeless && swimming && realLot;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'FirePoolCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'firepool-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
