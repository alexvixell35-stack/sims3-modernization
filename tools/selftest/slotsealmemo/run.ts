// Offline self-check of slotsealmemo (docs/2010 §2): the game-independent rules (mods/ts3fixes/src/SlotSealMemoCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/slotsealmemo/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'SlotSealMemoTest.cs');
const core = 'SlotSealMemoCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'slotsealmemo-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'latin1');
const inst = rd('Instantiator.cs'), glue = rd('SlotSealMemo.cs'), rb = rd('RouteBackoff.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kSlotSealMemo = false;')) fail('kSlotSealMemo must exist, default off');
if (!fixes.includes('case "slotsealmemo": return Instantiator.kSlotSealMemo;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplySlotSealMemo();')) fail('ApplySlotSealMemo must be called from ApplyTuned (tuning-gated)');
if (!glue.includes('if (sSsmArmed || !Instantiator.kSlotSealMemo) return;')) fail('default off must arm nothing');
if (/\bPatch\(/.test(glue)) fail('slotsealmemo must not swap a method of its own');
const plan = rb.slice(rb.indexOf('public RoutePlanResult PlanHook()'), rb.indexOf('RoutePlanResult PlanBackoff('));
const ia = plan.indexOf('if (IaAnswer(0,'), ans = plan.indexOf('if (sSsmArmed && SsmAnswer(out iam))'), uf = plan.indexOf('r = UfPlan(0, Vector3.Invalid);'), aft = plan.indexOf('if (sSsmArmed) SsmAfter(r, rflT0);');
if (ia < 0 || ans < ia || uf < ans || aft < uf) fail('PlanHook order: iafailmemo, SsmAnswer, the plan, SsmAfter');
const answer = glue.slice(glue.indexOf('bool SsmAnswer('), glue.indexOf('void SsmAfter('));
const order = ['ShortcutOn("slotsealmemo")', 'WorldMemoMayUse()', 'SsmSim()', 'SsmSlots(', 'SlotSealMemoCore.Answer(!IsPlayerSim(sim)', 'res = FailFast('];
let at = -1;
for (const o of order) { const i = answer.indexOf(o); if (i < 0 || i < at) fail('SsmAnswer order: ' + o); at = i; }
if (!glue.includes('if (sStuckIn || sInOwnCheck || sInRoutableCheck || sUfInLeg) return null;')) fail('probes and own legs must be left alone');
if (!glue.includes('GetOption(Sims3.SimIFace.Route.RouteOption.PassThroughObjects)')) fail('the through-objects option must be part of the key');
if (!glue.includes('e.Stamp != stamp') || !glue.includes('WmStamp()') || !glue.includes('objs[i].Position - e.Pos')) fail('stamp and position must invalidate');
if (!glue.includes('catch (ResetException) { throw; }')) fail('a reset must pass through');
const after = glue.slice(glue.indexOf('void SsmAfter('), glue.indexOf('public static object SlotSealMemoCheck'));
if (!after.includes('if (sSsm.Remove(SsmKey(objs[i], through)))')) fail('a reached slot must drop its entry');
if (!after.includes('r.mBlockerType == RouteBlockerType.Sim || r.mBlockerType == RouteBlockerType.Vehicle')) fail('moving blockers must not record');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kSlotSealMemo value="False" />')) fail('build-fixes.ts: kSlotSealMemo must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['any failure recorded', 'if (!failedNoPath || blockerMoving', 'if (blockerMoving'],
  ['Sim blocker recorded', 'if (!failedNoPath || blockerMoving || !slotRoute)', 'if (!failedNoPath || !slotRoute)'],
  ['non-slot recorded', '|| blockerMoving || !slotRoute) return kRecNo;', '|| blockerMoving) return kRecNo;'],
  ['fast recorded', 'if (ms < kMinMs) return kRecFast;', ''],
  ['far recorded', 'if (!(nearestM <= kNearM) ||', 'if ('],
  ['NaN far recorded', 'if (!(nearestM <= kNearM)', 'if ((nearestM > kNearM)'],
  ['level up recorded', 'dy > kNearDy || dy < -kNearDy', 'dy < -kNearDy'],
  ['level down recorded', 'dy > kNearDy || dy < -kNearDy', 'dy > kNearDy'],
  ['min ms 0', 'kMinMs = 20;', 'kMinMs = 0;'],
  ['near 50 m', 'kNearM = 3f;', 'kNearM = 50f;'],
  ['unsealed answered', 'if (!allSealed) return kNotSealed;', ''],
  ['stale answered', 'if (!fresh || !(movedM <= kMovedM)) return kStale;', 'if (!(movedM <= kMovedM)) return kStale;'],
  ['moved answered', 'if (!fresh || !(movedM <= kMovedM)) return kStale;', 'if (!fresh) return kStale;'],
  ['household answered', 'if (!npc) return kHousehold;', ''],
  ['on slot answered', 'if (onSlotM <= kOnSlotM) return kOnSlot;', ''],
  ['never verifies', 'if (uses + 1 >= kVerifyEvery) return kVerify;', ''],
  ['verify off by one', 'if (uses + 1 >= kVerifyEvery)', 'if (uses >= kVerifyEvery)'],
  ['household before stale', '            if (!fresh || !(movedM <= kMovedM)) return kStale;\n            if (!npc) return kHousehold;', '            if (!npc) return kHousehold;\n            if (!fresh || !(movedM <= kMovedM)) return kStale;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'SlotSealMemoCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'latin1');
  const mexe = join(out, 'slotsealmemo-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
