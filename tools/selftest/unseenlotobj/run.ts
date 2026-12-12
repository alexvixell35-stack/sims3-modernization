// Offline self-check of unseenlotobj (docs/2005 §2): the game-independent rules (mods/ts3fixes/src/UnseenLotObjCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/unseenlotobj/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'UnseenLotObjTest.cs');
const exe = join(out, 'unseenlotobj-test.exe');
const core = 'UnseenLotObjCore.cs';
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, join(SRC, core)], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'latin1');
const inst = rd('Instantiator.cs'), glue = rd('UnseenLotObj.cs'), uf = rd('UnseenFallback.cs'), fixes = rd('Fixes.cs'), hr = rd('HiddenRoom.cs');
if (!inst.includes('[Tunable] public static bool kUnseenLotObj = false;')) fail('kUnseenLotObj must exist, default off');
if (!fixes.includes('case "unseenlotobj": return Instantiator.kUnseenLotObj;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyUnseenLotObj();')) fail('ApplyUnseenLotObj must be called from ApplyTuned (tuning-gated)');
if (!glue.includes('if (sUloArmed || !Instantiator.kUnseenLotObj) return;')) fail('default off must arm nothing');
if (/Patch\(/.test(glue)) fail('unseenlotobj must not swap a method of its own');
if (!uf.includes('bool placed = UloPlace(sim, dest, out tr) || (recover && UfCutRecover(sim, dest, out tr));')
  || !uf.includes('if (kind == 0 && (recover || sUloArmed) && Simulator.CurrentTask == sim.ObjectId)')) fail('the cut branch must ask UloPlace first, kind 0, own task');
const place = glue.slice(glue.indexOf('bool UloPlace('), glue.indexOf('public static object UnseenLotObjCheck'));
const order = ['IsPlayerSim(sim)) return false;', 'ShortcutOn("unseenlotobj")', 'UnseenLotObjCore.Decide(k)', 'FindGoodLocationNearbyOnLevel(sim, t.Level', 'UnseenLotObjCore.Spot(s)', 'PlaceSim(sim, pos, fwd', 'r = PlanBackoff(marked);'];
let at = -1;
for (const o of order) { const i = place.indexOf(o); if (i < 0 || i < at) fail('UloPlace order: ' + o); at = i; }
if (!place.includes('k.Why = UfWhy(sim);') || !place.includes('TownieUnseen(sim, null)')) fail('the Sim must be judged by UfWhy and TownieUnseen');
if (!place.includes('lot != Household.ActiveHouseholdLot') || !place.includes('!UfLotSeen(lot)') || !place.includes('s.Unseen = UfGoalUnseen(pos);')) fail('active lot, lot in view and spot in view must be refused');
if (!place.includes('s.Reach = ') || !place.includes('UloReach(lot, sim, sim.RoomId, spotRoom)') || !place.includes('s.Private = !spotOut && lot.HasPrivacySituation;')) fail('locks and privacy must be asked');
if (!place.includes('TombRoomManager.IsPointInATombOrHiddenRoom(pos)') || !place.includes('s.SimThere = UloSimAt(pos, sim);') || !place.includes('BelowGroundOutdoors(pos)')) fail('spot checks missing (hidden, Sim, pool)');
if (!place.includes('!IsPlayerSim(sim) && ReferenceEquals(sim.CurrentInteraction, ii)')) fail('the case must be asked again after the spot search');
if (!place.includes('catch (ResetException) { throw; }')) fail('a reset must pass through');
if (!place.includes('k.Memo = UloRecent(sUloNoSpot, t.ObjectId.Value, now, UloMemoTicks(t.ObjectId.Value));')
  || !place.includes('UloReplanNote(t, ok, now);') || place.indexOf('UloReplanNote(t, ok, now);') < place.indexOf('r = PlanBackoff(marked);'))
  fail('the failed-replan memo must be asked before the spot search and noted after the replan');
const note = glue.slice(glue.indexOf('static void UloReplanNote('), glue.indexOf('static bool UloOutdoorGateClosed('));
if (!note.includes('UnseenLotObjCore.Fails(') || !note.includes('UloNote(sUloNoSpot, id, now);') || !note.includes('sUloFails.Remove(id); return;')
  || !note.includes('if (sUloFails.Count >= kUloMax) sUloFails.Clear();')) fail('UloReplanNote: count, memoise, clear on success, bounded');
if (!glue.includes('sUloNoSpot.Clear(); sUloFails.Clear();')) fail('the failure counts must be cleared at world quit');
const reach = glue.slice(glue.indexOf('static int UloReach('), glue.indexOf('public partial class RouteBackoffHook'));
if (!reach.includes('p.IsAllowedThrough(from, to, sim) == PortalRestriction.None') || !reach.includes('p.IsAllowedThrough(to, from, sim) == PortalRestriction.None')
  || !reach.includes('UloOutdoorGateClosed(lot, sim) ? 0 : 1')) fail('room walk: own door rights both ways, outdoor gates');
if (!hr.includes('return HrWalkTo(lot, room, LotManager.RoomIdIsOutside, open, out rooms);') || !hr.includes('if (goal(r)) return true;')) fail('HrWalkOut must stay the outside walk through HrWalkTo');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kUnseenLotObj value="False" />')) fail('build-fixes.ts: kUnseenLotObj must ship False');
if (bf.replace('<kUnseenLotObj value="False" />', '<kUnseenLotObj value="True" />').includes('<kUnseenLotObj value="False" />')) fail('tuning XML mutant survived');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['uncut plan taken', 'if (!k.Cut || !k.OwnTask', 'if (!k.OwnTask'],
  ['foreign task taken', 'if (!k.Cut || !k.OwnTask || !k.Npc', 'if (!k.Cut || !k.Npc'],
  ['household goes', '|| !k.Npc || !k.Object) return kNone;', '|| !k.Object) return kNone;'],
  ['Sim/Terrain/Lot target taken', '|| !k.Npc || !k.Object) return kNone;', '|| !k.Npc) return kNone;'],
  ['seen Sim goes', 'if (k.Why != kWhyUnseen || !k.Standing) return kSeen;', 'if (!k.Standing) return kSeen;'],
  ['not standing goes', 'if (k.Why != kWhyUnseen || !k.Standing) return kSeen;', 'if (k.Why != kWhyUnseen) return kSeen;'],
  ['pets go', 'if (!k.Plain) return kGroup;', ''],
  ['other lot goes', 'if (!k.SameLot || !k.LotKind) return kLot;', 'if (!k.LotKind) return kLot;'],
  ['active lot goes', 'if (!k.SameLot || !k.LotKind) return kLot;', 'if (!k.SameLot) return kLot;'],
  ['lot in view goes', 'if (!k.LotUnseen) return kSeen;', ''],
  ['far goal goes', 'if (!k.GoalNear || !k.FarEnough) return kNear;', 'if (!k.FarEnough) return kNear;'],
  ['near Sim moved', 'if (!k.GoalNear || !k.FarEnough) return kNear;', 'if (!k.GoalNear) return kNear;'],
  ['loop guard off', 'if (k.Loop) return kLoop;', ''],
  ['no-spot memo off', 'if (k.Memo) return kMemo;', ''],
  ['no spot placed', 'if (!s.Found) return kSpotNone;', ''],
  ['off-lot spot', 'if (!s.OnLot || !s.Near', 'if (!s.Near'],
  ['far spot', '|| !s.Near || !s.SameRoom', '|| !s.SameRoom'],
  ['other room spot', '|| !s.SameRoom || s.Hidden', '|| s.Hidden'],
  ['hidden room spot', '|| s.Hidden || s.Water', '|| s.Water'],
  ['pool spot', '|| s.Water || s.SimThere', '|| s.SimThere'],
  ['lands on a Sim', '|| s.SimThere) return kSpotBad;', ') return kSpotBad;'],
  ['privacy ignored', 'if (s.Private || s.Reach != 1) return kSpotClosed;', 'if (s.Reach != 1) return kSpotClosed;'],
  ['locked room taken', 'if (s.Private || s.Reach != 1) return kSpotClosed;', 'if (s.Private) return kSpotClosed;'],
  ['unknown walk taken', 's.Reach != 1) return kSpotClosed;', 's.Reach == 0) return kSpotClosed;'],
  ['seen spot taken', 'if (!s.Unseen || !s.StillCase) return kSpotSeen;', 'if (!s.StillCase) return kSpotSeen;'],
  ['stale case placed', 'if (!s.Unseen || !s.StillCase) return kSpotSeen;', 'if (!s.Unseen) return kSpotSeen;'],
  ['outside Sim walks from his room', 'return simOutside ? kWalkFromSpot : kWalkFromSim;', 'return kWalkFromSim;'],
  ['outdoor pair walks', 'if (simOutside && spotOutside) return kWalkNone;', ''],
  ['any outside room is an indoor goal', 'return room == spotRoom || (spotOutside && roomOutside);', 'return room == spotRoom || roomOutside;'],
  ['window off by one', 'now - last < window;', 'now - last <= window;'],
  ['backward clock holds', 'return have && now >= last && now - last < window;', 'return have && now - last < window;'],
  ['failed replan not counted', 'return fails < 0 ? 1 : fails >= kFailMax ? kFailMax : fails + 1;', 'return fails < 0 ? 1 : fails;'],
  ['success keeps failures', 'if (replanOk) return 0;', ''],
  ['count uncapped', 'fails >= kFailMax ? kFailMax : fails + 1;', 'fails + 1;'],
  ['long memo from the first failure', 'return fails >= kFailLong;', 'return fails >= 1;'],
  ['long memo never', 'return fails >= kFailLong;', 'return false;'],
  ['slots moved', 'public const int kSlot = 9640;', 'public const int kSlot = 9630;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (text.split(from).length !== 2) fail('mutant anchor missing or not unique: ' + name);
  const mf = join(out, 'UnseenLotObj.mutant.cs'), me = join(out, 'unseenlotobj-mutant.exe');
  writeFileSync(mf, text.replace(from, to));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
