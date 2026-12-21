// Offline self-check of unseenskipmeet (docs/2002 §2): the game-independent rules (mods/ts3fixes/src/UnseenSkipMeetCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/unseenskipmeet/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'UnseenSkipMeetTest.cs');
const exe = join(out, 'unseenskipmeet-test.exe');
const core = 'UnseenSkipMeetCore.cs';
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, join(SRC, core)], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('UnseenSkipMeet.cs'), plan = rd('RouteBackoff.cs'), fixes = readFileSync(join(SRC, 'Fixes.cs'), 'latin1');
if (!inst.includes('[Tunable] public static bool kUnseenSkipMeet = false;')) fail('kUnseenSkipMeet must exist, default off');
if (!fixes.includes('case "unseenskipmeet": return Instantiator.kUnseenSkipMeet;')) fail('switch default not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyUnseenSkipMeet();')) fail('ApplyUnseenSkipMeet must be called from ApplyTuned (tuning-gated)');
if (!glue.includes('if (sUsmInstalled || !Instantiator.kUnseenSkipMeet) return;')) fail('default off must arm nothing');
if (!plan.includes('else if (sUsmInstalled && r.mType != RoutePlanResultType.Succeeded && UsmPlace(r))')
  || !plan.includes('r = UswReplan(UnseenSkipMeetCore.kSlot + UnseenSkipMeetCore.kCReplanOk, UnseenSkipMeetCore.kSlot + UnseenSkipMeetCore.kCReplanFail);'))
  fail('the pass must sit behind the armed flag and a failed plan, and replan with its own counters');
if (/Patch\(/.test(glue)) fail('unseenskipmeet must not swap a method of its own');
const place = glue.slice(glue.indexOf('static bool UsmPlaceFor('), glue.indexOf('public static object UnseenSkipMeetCheck'));
const order = ['IsPlayerSim(sim)) return false;', 'UsmGroup(ii, out k.Special)', 'k.PlayerInGroup = UsmPlayerInGroup(g, sim);', 'UnseenSkipMeetCore.Decide(k)',
  'p.MaximumSearchRadius = UnseenSkipMeetCore.kMeetMaxM;', 'GlobalFunctions.FindGoodLocation(sim, p, out pos, out fwd)', 'UnseenSkipMeetCore.Spot(sc)', 'PlaceSim(sim, pos, fwd'];
let at = -1;
for (const o of order) { const i = place.indexOf(o); if (i < 0 || i < at) fail('UsmPlaceFor order: ' + o); at = i; }
if (!place.includes('k.Why = UfWhy(sim);') || !place.includes('TownieUnseen(sim, null)')) fail('the Sim must be judged by UfWhy and TownieUnseen');
if (!place.includes('k.GoalUnseen = k.GoalValid && FarFromViewers(goal) && UfGoalUnseen(goal);') || !place.includes('sc.Unseen = FarFromViewers(pos) && UfGoalUnseen(pos);'))
  fail('the meeting point and the spot must both be unseen');
if (!place.includes('sc.Ground = UfOutdoorGround(pos);') || !place.includes('sc.Water = BelowGroundOutdoors(pos);') || !place.includes('sc.SimThere = UswSimAt(pos, sim);')
  || !place.includes('TombRoomManager.IsPointInATombOrHiddenRoom(pos)') || !place.includes('spotLot == Household.ActiveHouseholdLot')) fail('spot checks missing');
if (!place.includes('!IsPlayerSim(sim) && ReferenceEquals(sim.CurrentInteraction, ii) && g.IsRunning')) fail('the case must be asked again after the spot search');
if (!place.includes('k.Nested = sUswTasks.Count > 0 && sUswTasks.ContainsKey(')) fail('our own replan (unseenskipwalk\'s mark) must not place again');
if (!place.includes('catch (ResetException) { throw; }')) fail('a reset must pass through');
// compare mode (forced repro unseenskipmeet-force, off arm, docs/2002 §2): off counts the spot (9830) and returns before any move
const offAt = place.indexOf('if (!on)'), offEnd = place.indexOf('return false;', offAt), moveAt = place.indexOf('PlaceSim(sim, pos, fwd');
if (offAt < 0 || moveAt < 0 || offEnd > moveAt || !place.slice(offAt, offEnd).includes('c[UnseenSkipMeetCore.kWouldSlot]++;')) fail('off must count would place and return before PlaceSim');
if (!glue.includes('return UsmPlaceFor(this, failed, ShortcutOn("unseenskipmeet"));')) fail('the hook must pass the live switch');
if (!plan.includes('UsmNoteReplan(this, r);')) fail('the replan result must be recorded for the did: check');
const grp = glue.slice(glue.indexOf('static GoHereWithSituation UsmGroup('), glue.indexOf('static bool UsmPlayerInGroup('));
if (!grp.includes('!(radius is bool) || !(bool)radius') || !grp.includes('!(hover is bool) || (bool)hover') || !grp.includes('g.BoatWillBeUsed') || !grp.includes('is SwimHereWith'))
  fail('special legs (non-radius, unread flags, hover, boat, swim) must be kept');
const pig = glue.slice(glue.indexOf('static bool UsmPlayerInGroup('), glue.indexOf('public partial class RouteBackoffHook'));
if (!pig.includes('if (g.Leader == null ||') || !pig.includes('if (fs == null) return true;')) fail('a group that cannot be read counts as having a player Sim');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kUnseenSkipMeet value="False" />')) fail('build-fixes.ts: kUnseenSkipMeet must ship False');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['household goes', '|| !k.Meet || !k.Npc) return kNone;', '|| !k.Meet) return kNone;'],
  ['successful plan touched', 'if (!k.Failed || !k.OwnTask', 'if (!k.OwnTask'],
  ['foreign task touched', 'if (!k.Failed || !k.OwnTask || k.Nested', 'if (!k.Failed || k.Nested'],
  ['nested plan places again', '|| k.Nested || !k.Meet', '|| !k.Meet'],
  ['not a meet-up', '|| !k.Meet || !k.Npc', '|| !k.Npc'],
  ['seen Sim goes', 'if (k.Why != kWhyUnseen || !k.Standing) return kSeen;', 'if (!k.Standing) return kSeen;'],
  ['not standing goes', 'if (k.Why != kWhyUnseen || !k.Standing) return kSeen;', 'if (k.Why != kWhyUnseen) return kSeen;'],
  ['pets go', 'if (!k.Plain || k.PlayerInGroup) return kGroup;', 'if (k.PlayerInGroup) return kGroup;'],
  ['player group goes', 'if (!k.Plain || k.PlayerInGroup) return kGroup;', 'if (!k.Plain) return kGroup;'],
  ['special legs go', 'if (k.Special) return kKind;', ''],
  ['unread point goes', 'if (!k.GoalValid || k.GoalActiveLot) return kGoal;', 'if (k.GoalActiveLot) return kGoal;'],
  ['active lot point goes', 'if (!k.GoalValid || k.GoalActiveLot) return kGoal;', 'if (!k.GoalValid) return kGoal;'],
  ['seen point goes', 'if (!k.GoalUnseen) return kDestSeen;', ''],
  ['loop guard off', 'if (k.Loop) return kLoop;', ''],
  ['radius past EA', 'public const float kMeetMaxM = 3f;', 'public const float kMeetMaxM = 4f;'],
  ['no spot placed', 'if (!s.Found) return kSpotNone;', ''],
  ['stale case placed', 'if (!s.StillCase) return kSpotStale;', ''],
  ['far spot taken', 'if (!(s.DistM >= 0f && s.DistM <= kMeetMaxM) ||', 'if ('],
  ['NaN distance taken', '!(s.DistM >= 0f && s.DistM <= kMeetMaxM)', '(s.DistM > kMeetMaxM)'],
  ['room spot taken', '|| !s.Ground || s.Water', '|| s.Water'],
  ['pool spot taken', '|| s.Water || s.Hidden', '|| s.Hidden'],
  ['hidden spot taken', '|| s.Hidden || s.ActiveLot', '|| s.ActiveLot'],
  ['active lot spot taken', '|| s.ActiveLot || s.SimThere', '|| s.SimThere'],
  ['lands on a Sim', '|| s.SimThere) return kSpotBad;', ') return kSpotBad;'],
  ['seen spot taken', 'if (!s.Unseen) return kSpotSeen;', ''],
  ['loop window off by one', 'return d >= 0 && d < window;', 'return d >= 0 && d <= window;'],
  ['backward clock holds', 'return d >= 0 && d < window;', 'return d < window;'],
  ['loop counted as kind', 'case kLoop: return kCLoop;', 'case kLoop: return kCKind;'],
  ['slots moved', 'public const int kSlot = 9600;', 'public const int kSlot = 9590;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (text.split(from).length !== 2) fail('mutant anchor missing or not unique: ' + name);
  const mf = join(out, 'UnseenSkipMeet.mutant.cs'), me = join(out, 'unseenskipmeet-mutant.exe');
  writeFileSync(mf, text.replace(from, to));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
