// Offline self-check of the showtime leftover-lead fixes (docs/2365): the game-independent rules
// (mods/ts3fixes/src/ShowtimeLeadsCore.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc),
// or TS3_CSC on Linux.
//   node tools/selftest/showtimeleads/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'ShowtimeLeadsTest.cs');
const core = 'ShowtimeLeadsCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'showtimeleads-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('ShowtimeLeads.cs'), fixes = rd('Fixes.cs');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const ON = new Set(['kMagicVolunteerWait', 'kStageLightStuck']);  // switches that ship ON (EA intent, 2026-12-21)
for (const [sw, field] of [['stagelightstuck', 'kStageLightStuck'], ['magicvolunteerwait', 'kMagicVolunteerWait'], ['stagefootprintfail', 'kStageFootprintFail']]) {
  if (!inst.includes(`[Tunable] public static bool ${field} = ${ON.has(field) ? 'true' : 'false'};`)) fail(`${field} must exist, default ${ON.has(field) ? 'on' : 'off'}`);
  if (!fixes.includes(`case "${sw}": return Instantiator.${field};`)) fail(`${sw} not wired`);
  if (!bf.includes(`<${field} value="${ON.has(field) ? 'True' : 'False'}" />`)) fail(`build-fixes.ts: ${field} must ship ${ON.has(field) ? 'True' : 'False'}`);
  if (!glue.includes(`ShortcutOn("${sw}")`)) fail(`${sw}: hook must read its switch`);
  const apply = glue.slice(glue.indexOf('static void ApplyShowtimeLeads()'), glue.indexOf('static void StlOwner('));
  const gate = apply.indexOf(`if (Instantiator.${field}`);
  if (gate < 0 || apply.indexOf('Patch(', gate) < gate) fail(`${sw}: swap only when the switch is True at load`);
}
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyShowtimeLeads();')) fail('ApplyShowtimeLeads must be called from ApplyTuned (tuning-gated)');
const seq = glue.slice(glue.indexOf('public void SeqHook('), glue.indexOf('public void SeqOrig('));
if (seq.lastIndexOf('finally') < seq.indexOf('SeqOrig(Yield);  //')) fail('SeqHook must run EA\'s sequence inside try/finally');
{ const off = seq.slice(seq.indexOf('if (!on)'), seq.indexOf('return;', seq.indexOf('if (!on)')));  // off path: would-fix count, then EA's sequence
  if (seq.indexOf('if (!on)') < 0 || !off.includes('try { SeqOrig(Yield); }')) fail('SeqHook off path must be EA\'s'); }
const trick = glue.slice(glue.indexOf('public bool RunHook()'), glue.indexOf('public bool RunOrig()'));
if (trick.lastIndexOf('return RunOrig();') < trick.lastIndexOf('Simulator.Sleep(0u);')) fail('RunHook must end with EA\'s run');
const route = glue.slice(glue.indexOf('public bool RouteHook('), glue.indexOf('public bool RouteOrig('));
if (route.indexOf('if (routed) return true;') < 0) fail('RouteHook must keep a routed result as EA');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8').replace(/\r\n/g, '\n');
const mutants: [string, string, string][] = [
  ['running sequence cleared', 'return on && flag && owners <= 0;', 'return on && flag;'],
  ['stale ignores switch', 'return on && flag && owners <= 0;', 'return flag && owners <= 0;'],
  ['no cap', 'return on && waited > kLightWaitCap;', 'return false;'],
  ['cap off by one', 'return on && waited > kLightWaitCap;', 'return on && waited >= kLightWaitCap;'],
  ['returned sequence cleared', 'return on && !returned && flag;', 'return on && flag;'],
  ['gone ignored', 'if (gone) return 1;', 'if (false) return 1;'],
  ['cancel ignored', 'if (actorCancelled) return 2;', 'if (false) return 2;'],
  ['volunteer no cap', 'if (frames >= kVolunteerWaitCap) return 3;', 'if (false) return 3;'],
  ['footprint in SimFest', 'if (routed || !fromSetup || showInProgress || simFest) return 0;', 'if (routed || !fromSetup || showInProgress) return 0;'],
  ['footprint other callers', 'if (routed || !fromSetup || showInProgress || simFest) return 0;', 'if (routed || showInProgress || simFest) return 0;'],
  ['footprint off acts', 'return on ? 1 : 2;', 'return 1;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'ShowtimeLeadsCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'showtimeleads-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
