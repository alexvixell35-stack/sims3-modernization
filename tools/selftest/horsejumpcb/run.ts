// Offline self-check of horsejumpcb (docs/2089): the game-independent rule (mods/ts3fixes/src/HorseJumpCbCore.cs), the
// wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/horsejumpcb/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'HorseJumpCbTest.cs');
const core = 'HorseJumpCbCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'horsejumpcb-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('HorseJumpCb.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kHorseJumpCb = false;')) fail('kHorseJumpCb must exist, default off');
if (!fixes.includes('case "horsejumpcb": return Instantiator.kHorseJumpCb;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyHorseJumpCb();')) fail('ApplyHorseJumpCb must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyHorseJumpCb()'), glue.indexOf('public class HjcHook'));
const gate = apply.indexOf('if (!Instantiator.kHorseJumpCb) return;'), p1 = apply.indexOf('Patch(');
if (gate < 0 || p1 < gate) fail('the hook must install only when kHorseJumpCb is True at load');
if (!apply.includes('Patch(sHjcRun, "Cleanup", typeof(HjcHook), "CleanupHook", "CleanupOrig");')) fail('Cleanup swap');
const hook = glue.slice(glue.indexOf('public void CleanupHook()'), glue.indexOf('public void CleanupOrig()'));
const b = hook.indexOf('HjcBefore(this);'), o = hook.indexOf('CleanupOrig();');
if (b < 0 || o < b) fail('the callback goes before EA\'s Cleanup, which can throw');
const before = glue.slice(glue.indexOf('static void HjcBefore('));
if (!before.includes('HjcCore.Decide(ShortcutOn("horsejumpcb"), active, missing)')) fail('runtime switch decides');
const rm = before.indexOf('Delegate.Remove(Route.PostPlanCallback, Bind(typeof(Route.PostPlanDelegate), ia, sHjcPostPlan))');
const nul = before.indexOf('sHjcRoute.SetValue(ia, null);');
if (rm < 0 || nul < rm) fail('remove the same delegate EA added, then clear mActiveRoute so EA does not remove it twice');
if (!before.includes('jumps.RemoveAll(delegate (ObjectGuid g) { return GameObject.GetObject<HorseJump>(g) == null; });')) fail('only missing jumps are dropped');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kHorseJumpCb value="False" />')) fail('build-fixes.ts: kHorseJumpCb must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['always acts', 'if (!activeRoute && missing <= 0) return Ea;', ''],
  ['callback ignored', 'if (!activeRoute && missing <= 0) return Ea;', 'if (missing <= 0) return Ea;'],
  ['missing ignored', 'if (!activeRoute && missing <= 0) return Ea;', 'if (!activeRoute) return Ea;'],
  ['off acts', 'return on ? Act : Would;', 'return Act;'],
  ['on only counts', 'return on ? Act : Would;', 'return Would;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'HorseJumpCbCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'horsejumpcb-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
