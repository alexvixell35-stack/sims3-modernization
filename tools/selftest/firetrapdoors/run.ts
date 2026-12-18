// Offline self-check of firetrapdoors (docs/2082): the game-independent rules (mods/ts3fixes/src/FireTrapDoorsCore.cs with
// FireDoorKeepCore.cs for FdkState), the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC
// on Linux.
//   node tools/selftest/firetrapdoors/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'FireTrapDoorsTest.cs');
const core = 'FireTrapDoorsCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src, join(SRC, 'FireDoorKeepCore.cs')], { stdio: 'inherit' });
};
const exe = join(out, 'firetrapdoors-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('FireTrapDoors.cs'), fixes = rd('Fixes.cs'), fdk = rd('FireDoorKeep.cs');
if (!inst.includes('[Tunable] public static bool kFireTrapDoors = false;')) fail('kFireTrapDoors must exist, default off');
if (!fixes.includes('case "firetrapdoors": return Instantiator.kFireTrapDoors;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyFireTrapDoors();')) fail('ApplyFireTrapDoors must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyFireTrapDoors()'), glue.indexOf('static void FtdRecord('));
const gate = apply.indexOf('if (!Instantiator.kFireTrapDoors) return;'), arm = apply.indexOf('sFtdArmed = true;');
if (gate < 0 || arm < gate) fail('recording must be armed only when kFireTrapDoors is True at load');
if (apply.includes('Patch(')) fail('firetrapdoors has no swap of its own');
const rec = glue.slice(glue.indexOf('static void FtdRecord('), glue.indexOf('static void FtdForgetJob('));
if (!rec.includes('if (!sFtdArmed ')) fail('FtdRecord must do nothing unless armed');
if (!rec.includes('now.Bare(FdkState.Nobody)')) fail('only doors EA set to bare Nobody are the trap\'s');
const tick = glue.slice(glue.indexOf('static void FtdTick()'), glue.indexOf('static void FtdRelease('));
if (!tick.includes('FtdCore.Decide(ShortcutOn("firetrapdoors")') && !tick.includes('bool on = ShortcutOn("firetrapdoors");')) fail('runtime switch must gate the release');
if (!tick.includes('if (sFtdTraps.Count > 0) FtdArm();')) fail('the check must stop when no trap is open');
const rel = glue.slice(glue.indexOf('static void FtdRelease('), glue.indexOf('public static object FireTrapDoorsCheck('));
if (!rel.includes('FtdCore.DoorBack(kv.Value, FdkOf(d), FtdCore.Shares(')) fail('each door through DoorBack with the held rooms');
if (!rel.includes('!releasing.Contains(o)')) fail('traps released together must not hold each other');
const lock = fdk.slice(fdk.indexOf('public void LockHook('), fdk.indexOf('public void LockOrig('));
if (lock.indexOf('FtdRecord(') < lock.indexOf('LockOrig(roomId, traversedRooms);')) fail('LockHook: record after EA locked the doors');
const clean = fdk.slice(fdk.indexOf('public void CleanHook('), fdk.indexOf('public void CleanOrig('));
if (clean.indexOf('FtdForgetJob(job);') < 0 || clean.indexOf('FtdForgetJob(job);') > clean.indexOf('CleanOrig();')) fail('CleanHook: drop the job\'s traps before EA\'s cleanup');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kFireTrapDoors value="False" />')) fail('build-fixes.ts: kFireTrapDoors must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['off releases', 'return on ? Release : Would;', 'return Release;'],
  ['on only counts', 'return on ? Release : Would;', 'return Would;'],
  ['inside acts', 'if (outside <= 0) return None;', ''],
  ['no debounce', 'if (outside < OutChecks) return Wait;', ''],
  ['broken door relocked', 'if (!cur.Bare(FdkState.Nobody)) return null;', ''],
  ['shared door opened', 'if (shared) return null;', ''],
  ['player lock lifted', 'if (before.Type != FdkState.Anybody) return null;', ''],
  ['shares always', 'foreach (int r in doorRooms) if (held.Contains(r)) return true;', 'return true;'],
  ['shares never', 'foreach (int r in doorRooms) if (held.Contains(r)) return true;', ''],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'FireTrapDoorsCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'firetrapdoors-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
