// Offline self-check of firerescuecount (docs/2001): the game-independent rules (mods/ts3fixes/src/FireRescueCountCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/firerescuecount/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'FireRescueCountTest.cs');
const core = 'FireRescueCountCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'firerescuecount-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('FireRescueCount.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kFireRescueCount = true;')) fail('kFireRescueCount must exist, default on (EA intent, 2026-12-21)');
if (!fixes.includes('case "firerescuecount": return Instantiator.kFireRescueCount;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyFireRescueCount();')) fail('ApplyFireRescueCount must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyFireRescueCount()'), glue.indexOf('static int FrcRoom('));
const gate = apply.indexOf('if (!Instantiator.kFireRescueCount) return;'), patch = apply.indexOf('Patch(');
if (gate < 0 || patch < gate) fail('the hooks must install only when kFireRescueCount is True at load');
for (const p of ['Patch(typeof(FireFightingJob), "SetupTask"', 'Patch(typeof(FireFightingJob), "SetupTasks"', 'Patch(typeof(FirefighterEmergencySituation), "OnReset"'])
  if (!apply.includes(p)) fail('missing ' + p);
const check = glue.slice(glue.indexOf('static void FrcCheck('), glue.indexOf('public class FrcJobHook'));
if (!check.includes('FrcCore.Decide(ShortcutOn("firerescuecount"), true, ')) fail('runtime switch must gate the put-back');
if (!check.includes('!IsPlayerSim(sim)')) fail('household / selected Sims must never be moved');
if (!check.includes('FirefighterEmergencySituation.VictimState.TrappedInRoom')) fail('only TrappedInRoom victims');
const reset = glue.slice(glue.indexOf('public void ResetHook('), glue.indexOf('public void ResetOrig('));
if (reset.indexOf('FrcCheck(') < 0 || reset.indexOf('ResetOrig(s);') < reset.indexOf('FrcCheck(')) fail('OnReset: put back before EA re-pushes Panic');
const st = glue.slice(glue.indexOf('public bool SetupTaskHook('), glue.indexOf('public bool SetupTaskOrig('));
if (st.indexOf('SetupTaskOrig(taskId)') < 0 || st.indexOf('FrcRecord(') < st.indexOf('SetupTaskOrig(taskId)')) fail('SetupTask: record after EA placed the Sim');
if ((glue.match(/catch \(ResetException\) \{ throw; \}/g) ?? []).length < 4) fail('a reset must pass through');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kFireRescueCount value="True" />')) fail('build-fixes.ts: kFireRescueCount must ship True (default on, 2026-12-21)');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['off moves', 'return on ? PutBack : Would;', 'return PutBack;'],
  ['on only counts', 'return on ? PutBack : Would;', 'return Would;'],
  ['in room moved', 'if (!recorded || freed || !trapped || !alive || inRoom) return None;', 'if (!recorded || freed || !trapped || !alive) return None;'],
  ['freed moved', 'if (!recorded || freed || !trapped || !alive || inRoom) return None;', 'if (!recorded || !trapped || !alive || inRoom) return None;'],
  ['untrapped moved', 'if (!recorded || freed || !trapped || !alive || inRoom) return None;', 'if (!recorded || freed || !alive || inRoom) return None;'],
  ['dead moved', 'if (!recorded || freed || !trapped || !alive || inRoom) return None;', 'if (!recorded || freed || !trapped || inRoom) return None;'],
  ['unrecorded moved', 'if (!recorded || freed || !trapped || !alive || inRoom) return None;', 'if (freed || !trapped || !alive || inRoom) return None;'],
  ['count check off', ' || after.Count != before.Count - 1', ''],
  ['second miss kept', 'if (found >= 0) return -1;', ''],
  ['probe no repro is fixed', 'return putBack ? "FIXED" : "NOT-REPRODUCED";', 'return "FIXED";'],
  ['probe out is fixed', 'if (!inTrapRoom) return "BROKEN";', 'if (!inTrapRoom && !putBack) return "BROKEN";'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'FireRescueCountCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'firerescuecount-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
