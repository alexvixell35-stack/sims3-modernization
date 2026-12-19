// Offline self-check of moveinrejectonce (docs/2166): the game-independent rule (mods/ts3fixes/src/MoveInRejectOnceCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/moveinrejectonce/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'MoveInRejectOnceTest.cs');
const core = 'MoveInRejectOnceCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'moveinrejectonce-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('MoveInRejectOnce.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kMoveInRejectOnce = false;')) fail('kMoveInRejectOnce must exist, default off');
if (!inst.includes('[Tunable] public static bool kMoveInRejectOnceHousehold = false;')) fail('kMoveInRejectOnceHousehold must exist, default off');
if (!fixes.includes('case "moveinrejectonce": return Instantiator.kMoveInRejectOnce;')) fail('moveinrejectonce not wired');
if (!fixes.includes('case "moveinrejectoncehh": return Instantiator.kMoveInRejectOnceHousehold;')) fail('moveinrejectoncehh not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyMoveInRejectOnce();')) fail('ApplyMoveInRejectOnce must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyMoveInRejectOnce()'), glue.indexOf('public class MirHook'));
const gate = apply.indexOf('if (!Instantiator.kMoveInRejectOnce) return;'), patch = apply.indexOf('Patch(');
if (gate < 0 || patch < gate) fail('swaps only when kMoveInRejectOnce is True at load');
const body = glue.slice(glue.indexOf('public void RejHook()'), glue.indexOf('public void RejOrig()'));
if (!body.includes('MirCore.Decide(ShortcutOn("moveinrejectonce"), ShortcutOn("moveinrejectoncehh")')) fail('both runtime switches must gate the rule');
if (!body.includes('if (d == MirCore.Skip)') || !body.includes('RejOrig();')) fail('RejHook: EA runs unless the rule says Skip');
if (!body.includes('catch (Exception)') || !body.includes('d = MirCore.Ea;')) fail('RejHook: an error must fall back to EA');
if (body.indexOf('sMirLastTick = now;') < 0 || body.indexOf('sMirLast = me;') < 0) fail('RejHook: every call must update the last Sim and tick');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kMoveInRejectOnce value="False" />') || !bf.includes('<kMoveInRejectOnceHousehold value="False" />')) fail('build-fixes.ts: both must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['off skips', 'return on && hh ? Skip : Would;', 'return Skip;'],
  ['on only counts', 'return on && hh ? Skip : Would;', 'return Would;'],
  ['base alone acts', 'return on && hh ? Skip : Would;', 'return on ? Skip : Would;'],
  ['any repeat by the Sim skipped', 'if (!sameSim || !sameTick) return Ea;', 'if (!sameSim) return Ea;'],
  ['any call in the tick skipped', 'if (!sameSim || !sameTick) return Ea;', 'if (!sameTick) return Ea;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'MoveInRejectOnceCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'moveinrejectonce-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
