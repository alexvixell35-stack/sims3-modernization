// Offline self-check of unseenskipwalk and npcclipgrace (docs/893): the game-independent rules
// (mods/ts3fixes/src/UnseenSkipWalkCore.cs, HhSharedCore.GraceFor), the wiring by source text, and hand mutants of both.
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/unseenskipwalk/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'UnseenSkipWalkTest.cs');
const exe = join(out, 'unseenskipwalk-test.exe');
const cores = ['UnseenSkipWalkCore.cs', 'HhSharedCore.cs'];
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, ...cores.map(c => join(SRC, c))], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('UnseenSkipWalk.cs'), plan = rd('RouteBackoff.cs'), fixes = rd('Fixes.cs'), hh = rd('HhShared.cs');
if (!inst.includes('[Tunable] public static bool kUnseenSkipWalk = false;')) fail('kUnseenSkipWalk must exist, default off');
if (!inst.includes('[Tunable] public static bool kNpcClipGrace = false;')) fail('kNpcClipGrace must exist, default off');
if (!inst.includes('[Tunable] public static float kNpcClipGraceMinutes = 1f;')) fail('kNpcClipGraceMinutes must be 1');
if (!inst.includes('[Tunable] public static float kClipGraceMinutes = 2.5f;')) fail('the household grace must stay 2.5');
if (!fixes.includes('case "unseenskipwalk": return Instantiator.kUnseenSkipWalk;') || !fixes.includes('case "npcclipgrace": return Instantiator.kNpcClipGrace;')) fail('switch defaults not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyUnseenSkipWalk();')) fail('ApplyUnseenSkipWalk must be called from ApplyTuned (tuning-gated)');
if (!glue.includes('if (sUswInstalled || !Instantiator.kUnseenSkipWalk) return;')) fail('default off must arm nothing');
if (!plan.includes('if (sUswInstalled && r.mType != RoutePlanResultType.Succeeded && UswPlace(r)) r = UswReplan();')) fail('the pass must sit behind the armed flag and a failed plan');
if (/Patch\(/.test(glue)) fail('unseenskipwalk must not swap a method of its own');
const place = glue.slice(glue.indexOf('static bool UswPlaceFor('), glue.indexOf('static bool UswCascadeDefer('));
const order = ['IsPlayerSim(sim)) return false;', 'ShortcutOn("unseenskipwalk")', 'UnseenSkipWalkCore.Decide(k)', 'SafeSpot(sim, lot, lot.EntryPoint()', 'UnseenSkipWalkCore.Spot(s)', 'PlaceSim(sim, pos, fwd'];
let at = -1;
for (const o of order) { const i = place.indexOf(o); if (i < 0 || i < at) fail('UswPlace order: ' + o); at = i; }
if (!place.includes('k.Why = UfWhy(sim);') || !place.includes('TownieUnseen(sim, null)')) fail('the Sim must be judged by UfWhy and TownieUnseen');
if (!place.includes('!UfLotSeen(lot) && FarFromViewers(lp)') || !place.includes('s.Unseen = UfGoalUnseen(pos);')) fail('the lot and the spot must both be unseen');
if (!place.includes('s.Ground = UfOutdoorGround(pos);') || !place.includes('s.Water = BelowGroundOutdoors(pos);') || !place.includes('s.SimThere = UswSimAt(pos, sim);')
  || !place.includes('TombRoomManager.IsPointInATombOrHiddenRoom(pos)')) fail('spot checks missing (ground, pool, hidden, Sim)');
if (!place.includes('!IsPlayerSim(sim) && ReferenceEquals(sim.CurrentInteraction, ii)')) fail('the case must be asked again after the spot search');
if (!place.includes('catch (ResetException) { throw; }')) fail('a reset must pass through');
// uswcascade (docs/893 §7): default off, armed only with unseenskipwalk and the PlanRouteIntoLot hook, decided at the cascade's end
if (!inst.includes('[Tunable] public static bool kUswCascade = false;') || !fixes.includes('case "uswcascade": return Instantiator.kUswCascade;')) fail('kUswCascade must exist, default off, wired');
if (!glue.includes('sUswCascadeArmed = Instantiator.kUswCascade && sE5LotEntryHooked;')) fail('uswcascade must arm at load only with its tuning and the PlanRouteIntoLot hook');
const ea5 = rd('EaBugs500.cs');
if (!ea5.includes('else sE5LotEntryHooked = Patch(typeof(Lot), "PlanRouteIntoLot"')) fail('the hook flag must come from the Patch result');
const lotHook = ea5.slice(ea5.indexOf('public void PlanHook(Route r, bool planToLotAsFallback, Sim actor)'), ea5.indexOf('public void PlanOrig(Route r, bool planToLotAsFallback, Sim actor)'));
if (!lotHook.includes('ulong uswTask = UswCascadeBegin(actor);') || !lotHook.includes('uswDeferred = UswCascadeTake(uswTask); }') || !lotHook.includes('if (uswDeferred)')
  || lotHook.indexOf('UswCascadeTake(uswTask)') > lotHook.indexOf('try { UswCascadeEnd(r); }') || lotHook.indexOf('try { UswCascadeEnd(r); }') > lotHook.indexOf('if (atEntry || actor == null) return;'))
  fail('PlanRouteIntoLot hook: begin, take in the finally, end after it and before lotentrypet\'s early return');
const wrap = glue.slice(glue.indexOf('bool UswPlace(RoutePlanResult failed)'), glue.indexOf('RoutePlanResult UswReplan()'));
if (!wrap.includes('if (UswCascadeDefer(failed)) return false;') || wrap.indexOf('UswCascadeDefer') > wrap.indexOf('UswPlaceFor(this, failed)')) fail('Route.Plan side: defer before the decision');
const cbeg = glue.slice(glue.indexOf('static ulong UswCascadeBegin('), glue.indexOf('static bool UswCascadeTake('));
if (!cbeg.includes('IsPlayerSim(actor)) return 0;') || !cbeg.includes('if (Simulator.CurrentTask != actor.ObjectId) return 0;') || !cbeg.includes('sUswTasks.ContainsKey(task))) return 0;'))
  fail('cascade begin: household, other tasks and our own replan stay out');
const cend = glue.slice(glue.indexOf('static void UswCascadeEnd('), glue.indexOf('public partial class RouteBackoffHook'));
if (!cend.includes('if (!UswPlaceFor(r, fin)) return;') || !cend.includes('sUswTasks[task] = true;') || !cend.includes('finally { sUswTasks.Remove(task); }')
  || !cend.includes('sBackoff.Remove(new BackoffKey(') || /catch/.test(cend)) fail('cascade end: same decision, nested mark round the replan, stale backoff dropped, no catch');
const replan = glue.slice(glue.indexOf('RoutePlanResult UswReplan()'), glue.indexOf('public static object UnseenSkipWalkCheck'));
if (!replan.includes('sBackoff.Remove(new BackoffKey(proxy.ObjectId.Value, dest))') || !replan.includes('r = PlanBackoff(marked);') || /catch/.test(replan)) fail('replan: stale backoff entry dropped, PlanBackoff with the mark, no catch');
if (!hh.includes('if (who == null || !ShortcutOn("npcclipgrace")) return HhGraceMin();') || !hh.includes('bool npc = !IsPlayerSim(who);')) fail('npcclipgrace: null Sim and switch off = shared grace; NPC by IsPlayerSim');
// every waiter's grace passes its Sim: only self-checks and log lines may read the plain shared value
const bare = /HhGrace(Min|Ms)\(\)/;
const allow: Record<string, number> = { 'HhShared.cs': 4, 'ClipWait.cs': 1, 'FireClip.cs': 1, 'PetRelax.cs': 1, 'ShareLanes.cs': 1, 'UnseenSkipWalk.cs': 1 };
// combo-1211: the fork's clip sites too: ClipEngine.cs (tendclip and the other ClipEngine users), BlockedUse.cs / ReachAssist.cs (reachuse),
// StandWaitDead.cs (the lane family's unseen clip; standwaitlaneclip itself counts cycles and reads no grace), TendSkip.cs, StandWaitLane.cs
for (const f of ['ClipWait.cs', 'FridgeShare.cs', 'FireReach.cs', 'FireClip.cs', 'PetRelax.cs', 'ReachAssist.cs', 'SeatClash.cs', 'ShareLanes.cs', 'HhShared.cs', 'UnseenSkipWalk.cs',
  'ClipEngine.cs', 'BlockedUse.cs', 'StandWaitDead.cs', 'TendSkip.cs', 'StandWaitLane.cs']) {
  const n = rd(f).split('\n').filter(l => bare.test(l) && !/^\s*\/\//.test(l)).length;
  if (n !== (allow[f] ?? 0)) fail(`${f}: ${n} plain HhGraceMin()/HhGraceMs() uses, expected ${allow[f] ?? 0} (a waiter's grace must pass its Sim)`);
}
const raw = /Instantiator\.kClipGraceMinutes/;
for (const f of ['ClipEngine.cs', 'StandWaitDead.cs', 'TendSkip.cs', 'StandWaitLane.cs', 'ReachAssist.cs', 'BlockedUse.cs'])
  if (rd(f).split('\n').some(l => raw.test(l) && !/^\s*\/\//.test(l))) fail(`${f}: reads kClipGraceMinutes itself (a clip site's grace goes through HhGraceMin(sim) / HhGraceMs(sim))`);
if (!rd('ClipEngine.cs').includes('ms = HhGraceMs(sim);') || !rd('ReachAssist.cs').includes('ms = HhGraceMs(sim);') || rd('StandWaitDead.cs').split('HhGraceMin(sim)').length !== 3)
  fail('ClipEngine / ReachAssist / StandWaitDead: the grace must be the waiting Sim\'s (npcclipgrace)');

// the shipped tuning XML (tools/setup/build-fixes.ts): both switches False, the NPC grace 1, the shared grace 2.5
const xmlProblem = (t: string): string | null =>
  !t.includes('<kUnseenSkipWalk value="False" />') ? 'kUnseenSkipWalk must ship False'
  : !t.includes('<kNpcClipGrace value="False" />') ? 'kNpcClipGrace must ship False'
  : !t.includes('<kUswCascade value="False" />') ? 'kUswCascade must ship False'
  : !t.includes('<kNpcClipGraceMinutes value="1" />') ? 'kNpcClipGraceMinutes must ship 1'
  : !t.includes('<kClipGraceMinutes value="2.5" />') ? 'kClipGraceMinutes must stay 2.5' : null;
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (xmlProblem(bf)) fail('build-fixes.ts: ' + xmlProblem(bf));
const xmlMutants: [string, string][] = [
  ['<kUnseenSkipWalk value="False" />', '<kUnseenSkipWalk value="True" />'],
  ['<kNpcClipGrace value="False" />', '<kNpcClipGrace value="True" />'],
  ['<kNpcClipGraceMinutes value="1" />', '<kNpcClipGraceMinutes value="2.5" />'],
  ['<kClipGraceMinutes value="2.5" />', '<kClipGraceMinutes value="1" />'],
  ['    <kUnseenSkipWalk value="False" />\n', ''],
  ['<kUswCascade value="False" />', '<kUswCascade value="True" />'],
];
for (const [from, to] of xmlMutants) if (!bf.includes(from) || !xmlProblem(bf.replace(from, to))) fail('tuning XML mutant survived: ' + from + ' -> ' + to);
console.log(`tuning XML mutations killed ${xmlMutants.length}/${xmlMutants.length}`);

// hand mutants: each must turn the selftest red
const texts: Record<string, string> = {}; for (const c of cores) texts[c] = rd(c);
const mutants: [string, string, string, string][] = [
  ['household goes', 'UnseenSkipWalkCore.cs', '|| !k.Travel || !k.Npc) return kNone;', '|| !k.Travel) return kNone;'],
  ['seen Sim goes', 'UnseenSkipWalkCore.cs', 'if (k.Why != kWhyUnseen || !k.Standing) return kSeen;', 'if (!k.Standing) return kSeen;'],
  ['held (why 7) counts as unseen', 'UnseenSkipWalkCore.cs', 'if (k.Why != kWhyUnseen || !k.Standing)', 'if ((k.Why != kWhyUnseen && k.Why != 7) || !k.Standing)'],
  ['not standing goes', 'UnseenSkipWalkCore.cs', 'if (k.Why != kWhyUnseen || !k.Standing) return kSeen;', 'if (k.Why != kWhyUnseen) return kSeen;'],
  ['successful plan touched', 'UnseenSkipWalkCore.cs', 'if (!k.Failed || !k.OwnTask', 'if (!k.OwnTask'],
  ['foreign task touched', 'UnseenSkipWalkCore.cs', 'if (!k.Failed || !k.OwnTask || k.Nested', 'if (!k.Failed || k.Nested'],
  ['nested plan places again', 'UnseenSkipWalkCore.cs', '|| k.Nested || !k.Travel', '|| !k.Travel'],
  ['followers ignored', 'UnseenSkipWalkCore.cs', 'if (!k.Plain || k.Followers != 0 || k.HorseLater)', 'if (!k.Plain || k.HorseLater)'],
  ['unknown followers go', 'UnseenSkipWalkCore.cs', 'k.Followers != 0 ||', 'k.Followers > 0 ||'],
  ['horse household goes', 'UnseenSkipWalkCore.cs', '|| k.HorseLater) return kGroup;', ') return kGroup;'],
  ['pets and carriers go', 'UnseenSkipWalkCore.cs', 'if (!k.Plain || k.Followers', 'if (k.Followers'],
  ['active lot / shell taken', 'UnseenSkipWalkCore.cs', 'if (!k.LotKind || k.OnLot || !k.GoalOnLot) return kLot;', 'if (k.OnLot || !k.GoalOnLot) return kLot;'],
  ['Sim on the lot moved', 'UnseenSkipWalkCore.cs', 'if (!k.LotKind || k.OnLot ||', 'if (!k.LotKind ||'],
  ['plan to elsewhere taken', 'UnseenSkipWalkCore.cs', '|| k.OnLot || !k.GoalOnLot) return kLot;', '|| k.OnLot) return kLot;'],
  ['seen lot taken', 'UnseenSkipWalkCore.cs', 'if (!k.LotUnseen) return kDestSeen;', ''],
  ['loop guard off', 'UnseenSkipWalkCore.cs', 'if (k.Loop) return kLoop;', ''],
  ['goal radius unbounded', 'UnseenSkipWalkCore.cs', 'xzDistM <= kGoalMaxM', 'xzDistM <= 1e9f'],
  ['invalid goal accepted', 'UnseenSkipWalkCore.cs', 'if (!goalValid) return false;', ''],
  ['loop window off by one', 'UnseenSkipWalkCore.cs', 'return d >= 0 && d < window;', 'return d >= 0 && d <= window;'],
  ['backward clock holds', 'UnseenSkipWalkCore.cs', 'return d >= 0 && d < window;', 'return d < window;'],
  ['stale case placed', 'UnseenSkipWalkCore.cs', 'if (!s.StillCase) return kSpotStale;', ''],
  ['room spot taken', 'UnseenSkipWalkCore.cs', 'if (!s.OnLot || !s.Ground || s.Water', 'if (!s.OnLot || s.Water'],
  ['pool spot taken', 'UnseenSkipWalkCore.cs', '|| s.Water || s.Hidden', '|| s.Hidden'],
  ['hidden room spot taken', 'UnseenSkipWalkCore.cs', '|| s.Hidden || s.SimThere)', '|| s.SimThere)'],
  ['lands on a Sim', 'UnseenSkipWalkCore.cs', '|| s.Hidden || s.SimThere) return kSpotBad;', '|| s.Hidden) return kSpotBad;'],
  ['off-lot spot taken', 'UnseenSkipWalkCore.cs', 'if (!s.OnLot || !s.Ground', 'if (!s.Ground'],
  ['seen spot taken', 'UnseenSkipWalkCore.cs', 'if (!s.Unseen) return kSpotSeen;', ''],
  ['no spot placed', 'UnseenSkipWalkCore.cs', 'if (!s.Found) return kSpotNone;', ''],
  ['loop counted as lot', 'UnseenSkipWalkCore.cs', 'case kLoop: return kCLoop;', 'case kLoop: return kCLot;'],
  ['cascade: switch off still defers', 'UnseenSkipWalkCore.cs', 'if (!armed || !inCascade) return kStepOutside;', 'if (!inCascade) return kStepOutside;'],
  ['cascade: outside defers', 'UnseenSkipWalkCore.cs', 'if (!armed || !inCascade) return kStepOutside;', 'if (!armed) return kStepOutside;'],
  ['cascade: start side deferred', 'UnseenSkipWalkCore.cs', 'return StartSide(resultType) ? kStepNow : kStepDefer;', 'return kStepDefer;'],
  ['cascade: everything now', 'UnseenSkipWalkCore.cs', 'return StartSide(resultType) ? kStepNow : kStepDefer;', 'return kStepNow;'],
  ['cascade: NoPath is start side', 'UnseenSkipWalkCore.cs', 'return resultType >= 4 && resultType <= 8;', 'return resultType >= 4 && resultType <= 16;'],
  ['cascade: start blocked by a Sim is start side', 'UnseenSkipWalkCore.cs', 'resultType <= 8;', 'resultType <= 9;'],
  ['cascade: walked end decides', 'UnseenSkipWalkCore.cs', 'return deferred && finalFailed;', 'return deferred;'],
  ['cascade: undeferred end decides', 'UnseenSkipWalkCore.cs', 'return deferred && finalFailed;', 'return finalFailed;'],
  ['cascade: slots moved', 'UnseenSkipWalkCore.cs', 'public const int kCascadeSlot = 9540;', 'public const int kCascadeSlot = 9530;'],
  ['household gets the NPC grace', 'HhSharedCore.cs', 'if (!npcOn || !npc || !(npcTunable >= 0f)) return g;', 'if (!npcOn || !(npcTunable >= 0f)) return g;'],
  ['switch off shortens', 'HhSharedCore.cs', 'if (!npcOn || !npc ||', 'if (!npc ||'],
  ['NPC grace can lengthen', 'HhSharedCore.cs', 'return npcTunable < g ? npcTunable : g;', 'return npcTunable;'],
  ['NaN NPC grace used', 'HhSharedCore.cs', '|| !(npcTunable >= 0f)) return g;', ') return g;'],
  ['NPC grace is 2 s', 'HhSharedCore.cs', 'public const float kNpcGraceMin = 1f;', 'public const float kNpcGraceMin = 2f;'],
];
let killed = 0;
for (const [name, file, from, to] of mutants) {
  if (texts[file].split(from).length !== 2) fail('mutant anchor missing or not unique: ' + name);
  const mf = join(out, 'UnseenSkipWalk.mutant.cs'), me = join(out, 'unseenskipwalk-mutant.exe');
  writeFileSync(mf, texts[file].replace(from, to));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf, ...cores.filter(c => c !== file).map(c => join(SRC, c))], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
