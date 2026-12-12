// Offline self-check of nearportalclip (docs/2002): the game-independent rules (mods/ts3fixes/src/NearPortalClipCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/nearportalclip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'NearPortalClipTest.cs');
const core = 'NearPortalClipCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'nearportalclip-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'latin1');
const inst = rd('Instantiator.cs'), glue = rd('NearPortalClip.cs'), fixes = rd('Fixes.cs'), shl = rd('ShareLanes.cs'), sw = rd('StandWait.cs'),
  swl = rd('StandWaitLane.cs'), lpc = rd('LanePlanClip.cs'), bu = rd('BlockedUse.cs');
if (!inst.includes('[Tunable] public static bool kNearPortalClip = false;')) fail('kNearPortalClip must exist, default off');
if (!inst.includes('[Tunable] public static bool kNearPortalClipHousehold = false;')) fail('kNearPortalClipHousehold must exist, default off');
if (!fixes.includes('case "nearportalclip": return Instantiator.kNearPortalClip;') || !fixes.includes('case "nearportalcliphh": return Instantiator.kNearPortalClipHousehold;')) fail('switches not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyNearPortalClip();')) fail('ApplyNearPortalClip must be called from ApplyTuned (tuning-gated)');
if (/\bPatch\(/.test(glue)) fail('nearportalclip must not swap a method of its own');
if (!glue.includes('sNpzOn = ShortcutOn("nearportalclip");')) fail('armed only when on at load');
for (const fn of ['static bool NpzPass(', 'static bool NpzCycle(', 'static bool NpzLaneClipDue(', 'static bool NpzDoorShare(', 'static void NpzAddStairs('])
  if (!glue.includes(fn)) fail('missing ' + fn);
const pass = glue.slice(glue.indexOf('static bool NpzPass('), glue.indexOf('static bool NpzCycle('));
if (!pass.includes('if (!sNpzOn) return false;')) fail('NpzPass: off at load = one static test');
if (!pass.includes('ShouldIgnoreAllObstacles')) fail('NpzPass: a walker already ignoring is left alone');
if (!pass.includes('RoutingParent == sim')) fail('NpzPass: followers skipped as the game does');
if (!pass.includes('ShlNearPortal(sim, sNpzSeen)')) fail('NpzPass: the zone is simpass\'s near-portal test');
if (!pass.includes('kSpsDestRadius')) fail('NpzPass: the route-end test must use the game\'s 0.6 m');
if (!pass.includes('catch (ResetException) { throw; }')) fail('a reset must pass through');
if (!shl.includes('&& !SpsPass(sim, route, obstacles, kSpsAtEvent, ref counted))') || !shl.includes('NpzPass(sim, route, obstacles, kNpzAtEvent, 0f);')) fail('ObstHook: nearportalclip after simpass');
if (!shl.includes('|| NpzPass(sim, path, obstacles, kNpzAtBegin, 0f));')) fail('SpsAction: nearportalclip at the wait begin');
if (!shl.includes('bool npzHh = !(on && hhOn) && NpzDoorShare(kind);')) fail('FreeLaneHook: door share for household');
if (!sw.includes('&& NpzCycle(this, mRoutingSim, mInterruptedPath) && ClwObstacleCycle(')) fail('CycleHook: nearportalclip before clipwait');
if (!swl.includes('|| NpzLaneClipDue(sim, st.LaneRun, st.LaneClipCycle > 0)')) fail('SwnClip: lane clip at cycle 1');
if (!lpc.includes('NpzAddStairs(simLot);') || !lpc.includes('NearPortalClipCore.LpcOn(lpc, npz)')) fail('laneplanclip: stairs and switches');
if (!bu.includes('sLpcOn || sNpzOn ? RouteLanePlan(sim, r)')) fail('DoRoute: laneplanclip rule with nearportalclip');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kNearPortalClip value="False" />') || !bf.includes('<kNearPortalClipHousehold value="False" />')) fail('build-fixes.ts: must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['far passes', 'if (!near) return kKeptFar;', ''],
  ['big object passes', 'if (other > 0) return kKeptObject;', ''],
  ['route end passes', 'if (atDest) return kKeptDest;', ''],
  ['off acts', 'if (!on) return kWould;', ''],
  ['household exempt dropped', 'if (walkerHh && !hhOn) return kExempt;', ''],
  ['scope dropped', 'if (simsOutOfScope > 0) return kKeptScope;', ''],
  ['walker dropped', 'if (!walkerOk) return kKeptWalker;', ''],
  ['objects-only case', 'if (sims <= 0 && minor <= 0) return kNone;', ''],
  ['wide minor', 'kMinorWidth = 1.05f;', 'kMinorWidth = 3f;'],
  ['high minor', 'kMinorHeight = 1.3f;', 'kMinorHeight = 3f;'],
  ['portal minor', 'if (isPortal || isCrib || isSim) return false;', 'if (isCrib || isSim) return false;'],
  ['crib minor', 'if (isPortal || isCrib || isSim) return false;', 'if (isPortal || isSim) return false;'],
  ['NaN minor', 'if (!(dx >= 0f) || !(dy >= 0f) || !(dz >= 0f)) return false;', ''],
  ['x only', 'return dx <= kMinorWidth && dz <= kMinorWidth && dy <= kMinorHeight;', 'return dx <= kMinorWidth && dy <= kMinorHeight;'],
  ['timer unclamped', 'return Math.Min(5f, Math.Max(0.5f, tunable));', 'return tunable;'],
  ['lane clip always 1', 'return inScope ? 1 : built;', 'return 1;'],
  ['stairs shared', '(kind == kDoor || kind == kGate)', '(kind == kDoor || kind == kGate || kind == 1)'],
  ['door share without hh', 'return npzOn && npzHh && (kind', 'return npzOn && (kind'],
  ['stairs unarmed', 'return npzOnAtLoad && npzOn;', 'return npzOn;'],
  ['hh half loose', 'return (lpc && lpcHh) || (npz && npzHh);', 'return lpcHh || npzHh;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'NearPortalClipCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'latin1');
  const mexe = join(out, 'nearportalclip-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
