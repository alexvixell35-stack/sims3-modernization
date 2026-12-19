// Offline self-check of roommateswitch (docs/2131): the game-independent rule (mods/ts3fixes/src/RoommateSwitchCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/roommateswitch/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RoommateSwitchTest.cs');
const core = 'RoommateSwitchCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'roommateswitch-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('RoommateSwitch.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kRoommateSwitch = false;')) fail('kRoommateSwitch must exist, default off');
if (!inst.includes('[Tunable] public static bool kRoommateSwitchHousehold = false;')) fail('kRoommateSwitchHousehold must exist, default off');
if (!fixes.includes('case "roommateswitch": return Instantiator.kRoommateSwitch;')) fail('roommateswitch not wired');
if (!fixes.includes('case "roommateswitchhh": return Instantiator.kRoommateSwitchHousehold;')) fail('roommateswitchhh not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyRoommateSwitch();')) fail('ApplyRoommateSwitch must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyRoommateSwitch()'), glue.indexOf('static int RswDecide('));
const gate = apply.indexOf('if (!Instantiator.kRoommateSwitch) return;'), patch = apply.indexOf('Patch(');
if (gate < 0 || patch < gate) fail('swaps only when kRoommateSwitch is True at load');
const dec = glue.slice(glue.indexOf('static int RswDecide('), glue.indexOf('public class RswHook'));
if (!dec.includes('RswCore.Decide(ShortcutOn("roommateswitch"), ShortcutOn("roommateswitchhh")')) fail('both runtime switches must gate the rule');
for (const [h, o] of [['ValHook', 'ValOrig();'], ['KickHook', 'KickOrig();']]) {
  const body = glue.slice(glue.indexOf(`public void ${h}()`), glue.indexOf(`public void ${o.replace('();', '')}()`));
  if (!body.includes('if (d == RswCore.Pause)') || !body.includes(o)) fail(h + ': EA runs unless the rule says Pause');
  if (body.indexOf('catch (Exception)') < 0) fail(h + ': an error must fall back to EA');
}
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kRoommateSwitch value="False" />') || !bf.includes('<kRoommateSwitchHousehold value="False" />')) fail('build-fixes.ts: both must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['off pauses', 'return on && hh ? Pause : Would;', 'return Pause;'],
  ['on only counts', 'return on && hh ? Pause : Would;', 'return Would;'],
  ['base alone acts', 'return on && hh ? Pause : Would;', 'return on ? Pause : Would;'],
  ['own roommates paused', 'listed <= 0 || inActive > 0 || inOther <= 0', 'listed <= 0 || inOther <= 0'],
  ['empty list paused', 'listed <= 0 || inActive > 0 || inOther <= 0', 'inActive > 0'],
  ['unresolved paused', 'listed <= 0 || inActive > 0 || inOther <= 0', 'listed <= 0 || inActive > 0'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'RoommateSwitchCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'roommateswitch-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
