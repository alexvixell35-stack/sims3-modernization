// Offline self-check of fireplacesim / firerubblereuse / firejobgoal (docs/2001 §6-§8): the game-independent rules
// (mods/ts3fixes/src/FireLeadsCore.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/fireleads/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'FireLeadsTest.cs');
const core = 'FireLeadsCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'fireleads-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('FireLeads.cs'), fixes = rd('Fixes.cs');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const pairs: [string, string][] = [['fireplacesim', 'kFirePlaceSim'], ['fireplacesimhh', 'kFirePlaceSimHh'], ['firerubblereuse', 'kFireRubbleReuse'],
  ['firerubblereusehh', 'kFireRubbleReuseHh'], ['firejobgoal', 'kFireJobGoal'], ['firejobgoalhh', 'kFireJobGoalHh']];
const defaultOn = new Set(['kFirePlaceSim', 'kFirePlaceSimHh', 'kFireRubbleReuse', 'kFireRubbleReuseHh']);  // ON (EA intent, 2026-12-21)
for (const [n, k] of pairs) {
  const on = defaultOn.has(k);
  if (!inst.includes(`[Tunable] public static bool ${k} = ${on};`)) fail(`${k} must exist, default ${on ? 'on' : 'off'}`);
  if (!fixes.includes(`case "${n}": return Instantiator.${k};`)) fail(`switch ${n} not wired`);
  if (!bf.includes(`<${k} value="${on ? 'True' : 'False'}" />`)) fail(`build-fixes.ts: ${k} must ship ${on ? 'True' : 'False'}`);
}
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyFireLeads();')) fail('ApplyFireLeads must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyFireLeads()'), glue.indexOf('public class FpsHook'));
const gates: [string, string][] = [
  ['if (Instantiator.kFirePlaceSim || Instantiator.kFirePlaceSimHh)', 'Patch(typeof(FirefighterEmergencySituation), "PlaceSimTaskFunction"'],
  ['if (Instantiator.kFireRubbleReuse || Instantiator.kFireRubbleReuseHh)', 'Patch(sFlPanic, "AddRubbleTrappedPerson"'],
  ['if (Instantiator.kFireJobGoal || Instantiator.kFireJobGoalHh)', 'Patch(typeof(Lot), "PlanToLotEx"'],
];
let last = -1;
for (const [g, p] of gates) {
  const gi = apply.indexOf(g), pi = apply.indexOf(p);
  if (gi < 0 || pi < gi || gi < last) fail('each hook must install only under its tuning gate: ' + p);
  last = pi;
}
const place = glue.slice(glue.indexOf('public void PlaceHook()'), glue.indexOf('public void PlaceOrig()'));
{
  const gate = place.indexOf('if (!ShortcutOn("fireplacesim") && !ShortcutOn("fireplacesimhh"))'), orig = place.indexOf('PlaceOrig();', gate), run = place.indexOf('FpsRun(me);');
  if (gate < 0 || orig < 0 || !(orig < run) || !place.slice(gate, orig).includes('FpsWould(me)')) fail('place: runtime gate off -> would count, then EA');
}
const run = glue.slice(glue.indexOf('static void FpsRun('), glue.indexOf('// ---- firerubblereuse ----'));
if (!run.includes('FireLeadsCore.Spot(i, spots.Length)')) fail('place: the intended index');
if (!run.includes('FireLeadsCore.MovePast(IsPlayerSim(sim), ShortcutOn("fireplacesimhh"))')) fail('place: household past the list only with hh');
if (!run.includes('me.SetState(')) fail('place: Panic must be set');
const reuse = glue.slice(glue.indexOf('static bool FrrReuse('), glue.indexOf('// ---- firejobgoal ----'));
if (!reuse.includes('ShortcutOn(player ? "firerubblereusehh" : "firerubblereuse")')) fail('rubble: hh variant for household Sims');
const goal = glue.slice(glue.indexOf('static bool FjgAfter('), glue.indexOf('static void FjgLine('));
if (!goal.includes('ShortcutOn(player ? "firejobgoalhh" : "firejobgoal")')) fail('goal: hh variant for household Sims');
if (/Teleport|SetPosition|SetLockType|tLock\.Anybody/.test(goal)) fail('goal: no teleport, no unlock');
const hook = glue.slice(glue.indexOf('public RoutePlanResult PlanHook('), glue.indexOf('public RoutePlanResult PlanOrig('));
if (!hook.includes('if (r.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return r;')) fail('goal: only a locked-destination result');
if (!hook.includes('return again ? PlanOrig(route) : r;')) fail('goal: failed replans restore EA');
{
  const gi = apply.indexOf('if (Instantiator.kFireJobGoal || Instantiator.kFireJobGoalHh)');
  const pi = apply.indexOf('Patch(typeof(Lot), "PlanToLot", new Type[] { typeof(Route) }, typeof(FjgLotHook), "PlanLotHook", "PlanLotOrig")');
  if (gi < 0 || pi < gi) fail('goal: the firefighter trip hook (Lot.PlanToLot) must install only under the goal tuning gate');
}
const lotHook = glue.slice(glue.indexOf('public RoutePlanResult PlanLotHook('), glue.indexOf('public RoutePlanResult PlanLotOrig('));
if (!lotHook.includes('if (r.mType != RoutePlanResultType.FailedBecauseDestinationPortalLocked) return r;')) fail('goal (PlanToLot): only a locked-destination result');
if (!lotHook.includes('FjgAfter((Lot)(object)this, route, out n, out again)')) fail('goal (PlanToLot): the same rule');
if (!lotHook.includes('return again ? PlanLotOrig(route) : r;')) fail('goal (PlanToLot): failed replans restore EA');
if ((glue.match(/catch \(ResetException\) \{ throw; \}/g) ?? []).length < 6) fail('a reset must pass through');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['EA test kept', 'return i >= 0 && i < spots ? i : Ea;', 'return i > spots ? Ea : i;'],
  ['off by one up', 'return i >= 0 && i < spots ? i : Ea;', 'return i >= 0 && i <= spots ? i : Ea;'],
  ['EA model fixed', 'public static int EaSpot(int i, int spots) { return i > spots ? Ea : i; }', 'public static int EaSpot(int i, int spots) { return i >= spots ? Ea : i; }'],
  ['household moved', 'return !player || hhOn;', 'return true;'],
  ['npc kept', 'return !player || hhOn;', 'return hhOn;'],
  ['rubble off acts', 'return on ? Act : Would;\n        }\n\n        // firejobgoal', 'return Act;\n        }\n\n        // firejobgoal'],
  ['rubble without pile', 'if (!livePile || service) return None;', 'if (service) return None;'],
  ['rubble service', 'if (!livePile || service) return None;', 'if (!livePile) return None;'],
  ['goal any result', 'if (!portalLocked || !hasSim) return None;', 'if (!hasSim) return None;'],
  ['goal off acts', 'if (!portalLocked || !hasSim) return None;\n            return on ? Act : Would;', 'if (!portalLocked || !hasSim) return None;\n            return Act;'],
  ['place verdict', 'if (!panicSet) return "BROKEN";', ''],
  ['rubble verdict', 'if (pilesAfter > 1) return "BROKEN";', ''],
  ['goal verdict', 'if (lockedResults > 0) return "BROKEN";', ''],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'FireLeadsCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'fireleads-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
