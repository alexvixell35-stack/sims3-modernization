// Offline self-check of the clouded teleport gate (mods/ts3fixes/src/CloudedTeleportGateCore.cs + CloudedTeleportGate.cs, docs/370 §136).
// Windows (.NET Framework csc).
//   node tools/selftest/tpgate/run.ts            rules + source shape
//   node tools/selftest/tpgate/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, tag: string): boolean {
  const c = join(out, `tpgate-core${tag}.cs`), exe = join(out, `tpgate-test${tag}.exe`);
  writeFileSync(c, core);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'TpGateTest.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill
}

const core = readFileSync(join(SRC, 'CloudedTeleportGateCore.cs'), 'utf8').replace(/^[ \t]*\/\/ mutant:.*\r?\n/gm, '');   // the marker lines of run-mutants.ts repeat the anchors (LF and CRLF)
const rd = (f: string) => readFileSync(join(SRC, f), 'latin1');
const tg = rd('CloudedTeleportGate.cs'), fx = rd('Fixes.cs'), uf = rd('UnseenFallback.cs'), vn = rd('CloudedVenues.cs'), bu = rd('BlockedUse.cs');
// every placement site of ours that lands at a destination goes through TgRefuse (docs/370 §136 inventory)
const sites: [string, string][] = [
  ['UnseenFallback.cs', '"unseenroute repair"'], ['UnseenFallback.cs', '"unseenfbghost step"'], ['UnseenFallback.cs', '"unseenfbghost snap"'],
  ['UnseenFallback.cs', '"unseenfbpre route goal"'], ['UnseenFallback.cs', '"unseenfbarrive hand-off"'], ['UnseenFallback.cs', '"unseenfbleave route goal"'],
  ['UnseenFallback.cs', '"unseenfbghost hand-off"'], ['UnseenFallback.cs', '"unseenfb route goal"'],
  ['Fixes.cs', '"home", Target.Name'], ['Fixes.cs', '"homeshell", Target.Name'], ['Fixes.cs', '"building", proxy.CatalogName'], ['Fixes.cs', 'name, lot.Name'],
  ['UnseenFallbackFinish.cs', '"unseenfbfinish route end"'], ['UnseenVisitTrip.cs', '"visitwalkfinish", lot.Name'], ['TripStage.cs', '"staged", kind'],
  ['PetLongHome.cs', '"petlonghome", lot.Name'], ['RabbitHoleDirect.cs', '"rabbithole direct"'], ['RabbitHoleDirect.cs', '"rhoutside"'],
  ['RouteSources.cs', '"legsnap"'], ['RouteSources.cs', '"bouncerplace"'], ['AlibiWalk.cs', '"alibiwalk", name'], ['BoatTrip.cs', '"boattrip shore"'],
  ['UnseenBoat.cs', '"unseenboat houseboat"'], ['UnseenBoat.cs', '"unseenboat route goal"'], ['HouseboatGangwayRescue.cs', '"houseboatgangwayrescue"'],
];
const shape: [string, boolean][] = [
  ...sites.map(([f, w]) => [`gate at ${f} ${w}`, rd(f).includes(`TgRefuse(`) && new RegExp(`TgRefuse\\([^;]*${w.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}`).test(rd(f))] as [string, boolean]),
  ['unseen traffic legs gated', /if \(TgCarRefuse\(spot\)\) return 0;/.test(rd('UnseenTraffic.cs'))],
  ['PlaceSim backstop (must 0)', /string what\)\s*\{\s*TgBackstop\(sim, pos, what\);/.test(fx)],
  ['one state helper: unloading, loading, clouded', /TpGateCore\.State\(RcSlicing\(id\) \|\| FpoFrozen\(id\) \|\| \(sRcJob != null && sRcClearLot == id\), SpiLoading\(id\), CbIndex\(id\) >= 0 \|\| RcIsOut\(id\)\)/.test(tg)],
  ['re-cloud route side marks its lot', /sRcClearLot = lot\.LotId;/.test(rd('CloudedRecloud.cs'))],
  ['hold only in a yielding context', /!Simulator\.CheckYieldingContext\(false\)\) return st;/.test(tg)],
  ['hold counts unpaused time only', /GameSpeed\.Pause\) waited \+=/.test(tg)],
  ['re-check unseen after a hold', /st = TpGateCore\.AfterHold\(was, st, TownieUnseen\(sim, null\) && UfGoalUnseen\(pos\)\);/.test(tg)],
  ['far arm: household / unknown never (UdPlayer)', /if \(!UhOn\(\) \|\| !TpGateCore\.FarScope\(true, UdPlayer\(sim\), false\)\) return false;/.test(tg) && /!TpGateCore\.FarScope\(true, UdPlayer\(a\), a\.LotCurrent == lot\)\) return true;/.test(tg) && /TpGateCore\.TripTake\(true, !UdPlayer\(a\),/.test(tg) && /!UhOn\(\) \|\| !TpGateCore\.FarScope\(true, UdPlayer\(s\), false\)\) return false;/.test(tg) && /!UhOn\(\) \|\| !TpGateCore\.FarScope\(true, UdPlayer\(a\), a\.LotCurrent == lot\)\) return false;/.test(tg)],
  ['far arm: seen at start never faded', /if \(!TownieUnseen\(a, null\)\) return true;/.test(tg)],
  ['far take: no lot held, no walk-off lot', /x\.Lot = 0; x\.L = null;/.test(tg)],
  ['H1 trip start before page-in', /Lot vl = VnLotOf\(ii\.Target\);[^\n]*RcSliceFlushLot\(vl, "run"\); if \(!TgTripStart\(ii, vl\)\) return false; if \(!SpiRunHook/.test(vn)],
  ['H2 skips the page-in for a far candidate', /Lot vl = VnLotOf\(entry\.Target\);[^\n]*!TgFarCandidate\(entry\.InstanceActor as Sim, vl\)\) VnDest/.test(vn)],
  ['born scan leaves a queued far trip to H1', /if \(a == UnloadDesimCore\.kPageIn && TgTripQueued\(s, lot\)\) continue;[^\n]*\n\s*acts\.Add\(a\);/.test(rd('UnloadDesim.cs')) && /if \(!TgFarCandidate\(s, lot\)\) return false;/.test(tg)],
  ['DoRoute catch-all before the walk', /if \(TgRouteStart\(OwnerSim, r\)\) return false;[^\n]*\n\s*SpiRouteHook/.test(bu)],
  ['visits arrive each frame', /TgTick\(\);/.test(rd('UnloadDesim.cs'))],
  ['R1 early-out before the lot lookup', /static bool TgRefuse\(Sim sim, Vector3 pos, string what\)\s*\{\s*if \(sim == null \|\| TgIdle\(\)\) return false;/.test(tg) && /static bool TgCarRefuse\(Vector3 spot\)\s*\{\s*if \(TgIdle\(\)\) return false;/.test(tg) && /static void TgBackstop\([^)]*\)\s*\{\s*if \(TgIdle\(\)\) return;/.test(tg)],
  ['reason joined only after the early-out', /string tag, string who\)\s*\{\s*if \(sim == null \|\| TgIdle\(\)\) return false;\s*return TgRefuseFull\(sim, pos, tag \+ " " \+ who\);/.test(tg)],
  ['idle uses every fact incl. index count', /TpGateCore\.Idle\(on, on && quiet \? CbCount\(\) : 1, sRcSlice != null, sRcJob != null, sSpiLoading\.Count, sSpiFlight != 0, sRcLots\.Count\)/.test(tg)],
  ['hold asks the state every 4th frame', /\(\+\+polls & 3\) == 0\) st = TgState\(lot\)/.test(tg)],
  ['cost line', tg.includes('clouded: cost tpgate lot=0x0')],
  ['log lines', ['clouded-tpgate: refused sim=', 'clouded-tpgate: held sim=', 'clouded-tpgate: ceiling sim=', 'clouded-tpgate: far-take sim=', 'clouded-tpgate: far-declined sim=', 'clouded-tpgate: backstop sim=', 'clouded-tpgate: far-arrive sim='].every(x => tg.includes(x))],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string][] = [
    ['unloading first', 'if (unloading) return kUnloading;', ''],
    ['loading before clouded', 'if (loading) return kLoading;', ''],
    ['holds', 'return st == kLoading || st == kUnloading;', 'return st == kLoading;'],
    ['ceiling', 'return waitedMs >= kHoldCeilingMs;', 'return false;'],
    ['clouded far first only with far on', 'if (st == kClouded && farOn) return kFarFirst;', 'if (st == kClouded) return kFarFirst;'],
    ['trip: seen never', 'return farOn && npc && unseen && !sameLot && st == kClouded;', 'return farOn && npc && !sameLot && st == kClouded;'],
    ['queued trip: far rule', 'return farTakes && !started;', 'return !started;'],
    ['queued trip: started', 'return farTakes && !started;', 'return farTakes;'],
    ['idle: nothing clouded', 'return !cloudedBorn || (cbCount <= 0 &&', 'return !cloudedBorn || (false &&'],
    ['idle: flight counts', '!inFlight && outLots == 0', 'outLots == 0'],
    ['trip: npc only', 'return farOn && npc && unseen && !sameLot && st == kClouded;', 'return farOn && unseen && !sameLot && st == kClouded;'],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => {
    if (isKilled(n, () => run(once(core, a, b), `-m${i}`))) console.log(`killed mutation: ${n}`); else survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (!run(core, '') || bad) process.exit(1);
console.log(`tpgate source shape ok (${shape.length} checks)`);
