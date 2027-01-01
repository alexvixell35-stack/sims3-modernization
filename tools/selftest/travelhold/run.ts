// Offline self-check of the travel save hold (CloudedTravelHoldCore.cs run on model holds, CloudedTravelHold.cs and its call sites by text).
// The mutants are the `// mutant:` lines of both files (gate-check.ts --run-mutants). Windows (.NET Framework csc).
//   node tools/selftest/travelhold/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
{   // on-proof line (docs/handoff/proof-lines-1231.md): it must stay in the gated branch
  const { readFileSync: rd } = await import('node:fs');
  const src = rd(new URL('../../../mods/ts3fixes/src/CloudedTravelHold.cs', import.meta.url), 'utf8');
  if (!/ThHooks\.ThHomeGo\(traveler\); ok = true; \}\r?\n[^\n]*\n\s*if \(traveler\) ThLog\("traveler home released"\);/.test(src)) { console.log('FAIL proof line missing or ungated in CloudedTravelHold.cs'); process.exit(1); }
}
{   // on-proof line (docs/handoff/proof-lines-1231.md): it must stay in the gated branch
  const { readFileSync: rd } = await import('node:fs');
  const src = rd(new URL('../../../mods/ts3fixes/src/CloudedTravelHoldTraveler.cs', import.meta.url), 'utf8');
  if (!/bool work = ThWork\(\);[\s\S]*?ThWaitTry\("travel", fare\);[\s\S]*?if \(work\) ThLog\("traveler released sims=/.test(src)) { console.log('FAIL proof line missing or ungated in CloudedTravelHoldTraveler.cs'); process.exit(1); }
}

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'travelhold-test.exe');
// CloudedCore.cs does not compile alone: its save-retry block only
const block = /public const int kSaveRetryMs = [^]*?public static bool TripMore[^]*?\n        }/.exec(readFileSync(join(SRC, 'CloudedCore.cs'), 'utf8'));
if (!block) throw new Error('CloudedCore.cs: save-retry block not found');
const trip = join(out, 'travelhold-trip.cs');
writeFileSync(trip, `using System; namespace Ts3Fixes { public static class CloudedCore { ${block[0]} } }`);
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'TravelHoldTest.cs'), join(SRC, 'CloudedTravelHoldCore.cs'), trip], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit', timeout: 300000 });

const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n').replace(/^\/\/ mutant:.*\n/gm, '');
const th = rd('CloudedTravelHold.cs'), sb = rd('CloudedSaveBarrier.cs'), core = rd('CloudedSaveGuardCore.cs'), tr = rd('CloudedTravelHoldTraveler.cs');
// the Traveler file and the trip-home / no-wait methods against model game types; the *Orig stubs count the calls
const cut = (from: string, to: string) => {
  const i = th.indexOf(from), j = th.indexOf(to, i);
  if (i < 0 || j < 0) throw new Error(`CloudedTravelHold.cs: ${from} not found`);
  return th.slice(i, j);
};
const parts = join(out, 'travelhold-parts.cs'), trav = join(out, 'travelhold-traveler.cs'), texe = join(out, 'travelhold-traveler.exe');
writeFileSync(parts, `using System; using Sims3.Gameplay.CAS; using Sims3.Gameplay.Actors; using Sims3.SimIFace; using Sims3.UI; namespace Ts3Fixes { public static partial class Fixes {
${cut('static void ThHomeTask()', 'static void ThDaysApply(')}
${cut('static bool ThOnce(string why)', '// The hold runs in a task')}
${cut('static void ThCut()', '// No frames to wait in')}
static class ThHooks { ${cut('public static void ThHomeAsk(bool traveler)', 'public static void HomeOrig()')} static void HomeOrig() { } } } }`);
let model = tr;
for (const [stub, body] of [
  ['BoardOrig(Household household, List<Sim> sims, WorldName world, bool move, ref string reason) { return false; }', 'BoardOrig(Household household, List<Sim> sims, WorldName world, bool move, ref string reason) { return true; }'],
  ['GoOrig(WorldName world, List<ulong> ids, int length, int days) { }', 'GoOrig(WorldName world, List<ulong> ids, int length, int days) { sGo++; }'],
  ['public static void HomeOrig() { }', 'public static void HomeOrig() { if (sHomeThrows > 0) { sHomeThrows--; throw new InvalidOperationException(); } sBack++; }'],
]) {
  if (!model.includes(stub)) throw new Error(`CloudedTravelHoldTraveler.cs: ${stub} not found`);
  model = model.replace(stub, body);
}
writeFileSync(trav, model);
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/nowarn:649,414,169', `/out:${texe}`, join(import.meta.dirname, 'TravelerStubs.cs'), trav, parts], { stdio: 'inherit' });
execFileSync(texe, [], { stdio: 'inherit', timeout: 300000 });

// the town move: MoveHook and its second save
const move = join(out, 'travelhold-move.cs'), mexe = join(out, 'travelhold-move.exe');
writeFileSync(move, `using System; using Sims3.Gameplay.Actors; using Sims3.SimIFace; using Sims3.UI; namespace Ts3Fixes { public static partial class Fixes {
public static class ThHooks { ${cut('public static void MoveHook(', 'public static void MoveOrig(')} static void MoveOrig(Sim sim, IMovingWorldsModel info, bool saved) { sMoved = true; sSaved = saved; } } } }`);
execFileSync(CSC, ['/nologo', '/platform:x86', '/nowarn:649,414,169', `/out:${mexe}`, join(import.meta.dirname, 'MoveStubs.cs'), move, join(SRC, 'CloudedSaveGuardCore.cs')], { stdio: 'inherit' });
execFileSync(mexe, [], { stdio: 'inherit', timeout: 300000 });

const shape: [string, boolean][] = [
  ['a stuck trip is EA\'s own cancel, before its boarding check', /try \{ held = ThWaitTry\("travel", fare\); \} finally \{ if \(!was\) sThOut = false; \}\n\s*if \(!held\)\n\s*\{[^]*?\}\n\s*else\n\s*\{\n\s*SaveFreeze\("travel"\);[^]*?go = BoardOrig\(/.test(th)],
  ['a trip EA cancels thaws re-clouding', /finally \{ if \(!go && !SbBusy\(\)\) SaveThaw\(\); \}/.test(th)],
  ['a town move is never cancelled', !/town move cancelled/.test(th) && /MoveOrig\(sim, info, saved\);\n\s*}/.test(th)],
  ['a trip home goes only after a good hold', /go = ThHomeHold\(\); \}\n[^\n]*\n\s*if \(!go\) return;\n[^\n]*\n\s*if \(traveler && !ThReselectTwice\(GameStates\.TravelHousehold\)\)\n\s*\{[^{}]*ThHomeOff\(\); if \(!SbBusy\(\)\) SaveThaw\(\);[^{}]*ThSay\("[^{}]*return;\n\s*\}\n\s*SaveFreeze\("travel home"\);\n\s*bool ok = false;\n\s*ThDaysApply\(sThHeld, 1\);\n\s*try \{ ThHooks\.ThHomeGo\(traveler\);/.test(th) && !/HomeWaitMs|HomeAgain|round/.test(th.slice(th.indexOf('static bool ThHomeHold'), th.indexOf('static void ThHomeTask')).replace('further rounds', ''))],
  ['the one hold of the trip home loads beside, and only that hold', /sThLast = sThOut = sThBack = true;\n\s*try \{ ThTry\("travel home"\); \} finally \{ sThLast = sThOut = sThBack = false; \}/.test(th) && /\(travel \|\| sSgMove \|\| sThLast\)\) left = SgLastTry/.test(rd('CloudedSaveGuard.cs'))],
  ['the wait watches steps, flights, settles and loaded objects', /static void ThTripSign\([^]*?sSpiFlightRec\.Ticks[^]*?sSpiFlight \* 31 \^ sCbNow[^]*?CloudedIc\.LotCount[^]*?kFlushSettleUs\) stamp/.test(th) && (th.match(/CloudedCore\.TripSign = ThTripSign; CloudedCore\.TripStart\(\);/g) ?? []).length === 2],
  ['the short wait is on for the hold, stays after a stuck one, ends with the trip', /CloudedCore\.TripStart\(\);[^]*?if \(step == CloudedTravelHoldCore\.kGo\) CloudedCore\.TripWait = false;/.test(th) && /if \(!go\) \{ BuUnmark\(\); CloudedCore\.TripWait = false; \}/.test(th) && /sThFares\.Clear\(\); CloudedCore\.TripWait = false;/.test(th)],
  ['only the hold and the trip\'s own saves read the short wait', /bool trip = travel \|\| ownMove \|\| kind == CloudedSaveGuardCore\.kHold \|\| sThEdit;/.test(sb) && (sb.match(/sSgMove = ownMove; sSgTrip = trip;/g) ?? []).length === 2 && /if \(CloudedCore\.TripStop\(sSgTrip, left, /.test(rd('CloudedSaveGuard.cs'))],
  ['a dropped object the game still lets go of is progress', /if \(RcDropPending\(id\) && !RcDropStuck\(id\)\) stamp = CbNowUs\(\);/.test(th)],
  ['a swept or thrown trip ends the short wait', /SaveThaw\(\); sSbSwept\+\+;\n(?:[^\n]*SgReplacedDone[^\n]*\n)?\s*CloudedCore\.TripWait = false;/.test(sb) && /if \(froze && !ok\) \{ CloudedCore\.TripWait = false;/.test(th)],
  ['edit town is held before its state is set and stays open when stuck', /"EditWorld", new Type\[\]/.test(th) && /if \(!ThWaitTry\("edit other town", 0\)\) \{ ThEditStays\(\); return; \}/.test(th) && /h\.SetValue\(null, true\)/.test(th) && /m\.Invoke\(puck, new object\[\] \{ false \}\)/.test(th)],
  ['edit town waits for a queued save', /if \(SbHold\(delegate \{ GameStates\.EditWorld\(world, back\); \}, ThEditRestore\)\) return;\s*bool froze/.test(th)],
  ['the dry run never commits', /const uint kThDry = 0xFFFFFFFE;/.test(th) && /delegate \{ return kThDry; \}/.test(th)],
  ['one hold is one save for "asked before", nothing carried', /sCarryRedo = true;[^]*?finally \{ sCarryRedo = false; SaveGate\.Leave\(token\); \}/.test(th)],
  ['the switch is read at the call', /static bool ThOn\(\) \{ return sThIn && Instantiator\.kCloudedTravelHold && /.test(th)],
  ['the trip home task carries whose trip it is', /static void ThHomeTask\(\) \{ ThHomeRun\(false\); \}\s*static void ThHomeTrTask\(\) \{ ThHomeRun\(true\); \}/.test(th) && /traveler \? new Sims3\.Gameplay\.OneShotFunctionTask\(ThHomeTrTask\)/.test(th)],
  ['a trip with a known loss warns before it goes', /ThLotNotice\(\); \}[^\n]*\n\s*SgTripLoss\(\);[^\n]*\n\s*return true;/.test(th)],
  ['a quit during either hold clears the request', /static void ThReset\(\) \{ if \(sThBusy \|\| sThHomeHolding\) TravelUtil\.PlayerMadeTravelRequest = false;/.test(th) && /sThHomeHolding = true;\n\s*try \{ go = ThHomeHold\(\); \}\n\s*finally \{ sThHomeHolding = false;/.test(th)],
  ['Traveler trips get the page-in and are never refused', /ThTrHold\(Household\.ActiveHousehold, ids\);\n\s*SaveFreeze\("travel"\);\n\s*bool ok = false;\n\s*try \{ GoOrig\(world, ids, length, days\); ok = true; \}\n\s*finally \{ if \(!ok\) \{ CloudedCore\.TripWait = false; if \(!SbBusy\(\)\) SaveThaw\(\); \} \}/.test(tr) && !/ThPay|TravelCost|CanceledByScript|ToggleMapView/.test(tr)],
  ['a household change during a Traveler hold is selected back, else warns and goes', /ThWaitTry\("travel", fare\);\n[^\n]*\n\s*if \(h != null && !ThReselect\(h\)\) ThWarnChanged\(\);/.test(tr)],
  ['Traveler is hooked once, by name, a missing hook starts the fallback', /sThTrDone = true;/.test(tr) && /sThTrGap \|= !ok;/.test(tr) && /ThTraveler\(names, asms\);/.test(rd('CompatResolve.cs')) && /ThFallback\(\);/.test(rd('CloudedBorn.cs'))],
  ['the Traveler switch is read and ships on', /ThOn\(\) && Instantiator\.kCloudedTravelHoldTraveler/.test(tr) && /bool kCloudedTravelHoldTraveler = true;/.test(rd('Instantiator.cs'))],
  ['the fallback runs on a new request only', /if \(rose && sThBoarded\) \{ sThBoarded = false; return; \}[^\n]*\n\s*if \(!rose \|\| !ThOn\(\) \|\| !\(sThTrGap && ThTrOn\(\)\)/.test(tr)],
  ['all hooks or none', (th.match(/ok = ok && Patch\(/g) ?? []).length === 5 && /sThIn = ok;/.test(th)],
  ['the town move save is refusable only while the move hook is in', /bool move = kind == CloudedSaveGuardCore\.kMove && ThOn\(\);/.test(sb) && /CloudedSaveGuardCore\.MoveCancels = move;\n\s*if \(name != null\)[^\n]*\n\s*int token = SaveGate\.Enter/.test(sb) && /Ignored\(travel, kind\) && \(travel \|\| !MoveCancels\);/.test(core)],
  ['a refused town move save stops the move', /run\.MoveBegin\(Simulator\.CurrentTask\.Value\);/.test(sb) && /if \(move\) run\.MoveCancel = r != 0;/.test(sb) && /if \(move && !ThTry\(kind\) && !gone\)/.test(sb) && /SaveRun\.MoveTake\(Simulator\.CurrentTask\.Value\)/.test(rd('CloudedTravelHold.cs'))],
  ['only the dry write with every lot in counts as a good attempt, a throw as one without progress', /delegate \{ return kThDry; \}, out carried\) == kThDry && ThLeft\(\) == 0; \}[^\n]*\n\s*catch \(Sims3\.SimIFace\.ResetException\) \{ throw; \}\s*catch \(Exception x\) \{ ThLog\([^\n]*return false; \}/.test(th)],
  ['a hold that throws never holds the trip', (th.match(/catch \(Exception x\) \{ ThLog\("STUCK "[^\n]*return true; \}/g) ?? []).length === 2 && /sThOk = ThTry\("travel"\);/.test(th)],
  ['a caller that cannot wait gets one attempt', /int held = SaveRun\.Hold\(\);\s*try\s*\{[^{}]*SgTripCheck\(\);\s*CloudedCore\.TripSign = ThTripSign; CloudedCore\.TripStart\(\);\s*ok = !SbBusy\(\) && ThAttempt\(\);\s*CloudedCore\.TripWait = !ok;\s*\}\s*finally \{ SaveRun\.Back\(held\); \}\s*SgTripLoss\(\);[^]{0,200}return true;/.test(th)],
  ['a thrown trip home with the hold off ends the request and thaws', /ok = true; \} finally \{ if \(!ok\) \{ ThHomeOff\(\); if \(!SbBusy\(\)\) SaveThaw\(\); \} \}/.test(th)],
  ['a refused trip home can be asked for again', /static void ThHomeOff\(\) \{ TravelUtil\.PlayerMadeTravelRequest = false; \}/.test(th) && /finally \{ sThHomeHolding = false; if \(!go\) ThHomeOff\(\); \}/.test(th)],
  ['a throw on the way home warns and goes anyway', /catch \(Exception x\)[^\n]*\n\s*\{\n\s*ThLog\("STUCK travel home threw "[^\n]*\n[^\n]*\n[^\n]*\n\s*ThSay\("[^\n]*\n\s*\}\n\s*ThHomeGo\(traveler\);/.test(th)],
  ['reset at world quit', /static void SbReset\(\) \{[^\n]*ThReset\(\);/.test(sb)],
  ['a lot without its saved scripts runs the hold (SgOutRefuse never refuses the hold for it) and is counted as left', /static bool ThWork\(\)\s*\{\s*return SgOutCount\(\) != 0 \|\| sSgNoScript\.Count > 0 \|\|/.test(th) && /static int ThLeft\(\) \{ try \{ return [^\n]*\+ sSgNoScript\.Count \+/.test(th)],
  ['the trip logs its state after the hold and EA\'s answer, a throw is logged and rethrown', /ThLog\("board after hold " \+ BoardState\(household, sims\)\);[^]*?catch \(Exception x\) \{ ThLog\("board threw "[^\n]*throw; \}\n\s*finally \{ if \(!go && !SbBusy\(\)\) SaveThaw\(\); \}\n\s*ThLog\("board " \+ \(go \? "ok" : "refused " \+ BoardRefusal\(sims, world\)\)/.test(th)],
  ['a stuck lot or a parked urn warns and goes', /BuUnmark\(\); ThLotNotice\(\); \}[^\n]*\n\s*SgTripLoss\(\);[^\n]*\n\s*return true;/.test(th) && /SgTripCheck\(\);/.test(th) && !/sThWhy/.test(th) && /static bool BuTripRefuse\(\)[^]*?\n\s*return false;\s*\}/.test(rd('CloudedBornUrn.cs'))],
  ['no wall clock limit in the hold', !/kSaveRetry|>= ?\d{4,}/.test(th)],
];
const bad = shape.filter(s => !s[1]);
for (const [n] of bad) console.log(`FAIL shape: ${n}`);
if (bad.length) process.exit(1);
console.log(`travelhold source shape ok (${shape.length} checks)`);
