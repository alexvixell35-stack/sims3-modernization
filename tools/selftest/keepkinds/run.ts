// Offline glue scenarios of docs/990 keep kinds (docs/370 §217): EA's away readers answer the same on a world clouded with
// CloudedCore.KeepPlan / KeepVehicle as on the vanilla world, plus mutants of the core that must fail, plus the hook shape in
// CloudedBorn.cs (the game DLLs are not loadable here, so the glue is pinned by text).
//   node tools/selftest/keepkinds/run.ts [--self-check]
import { execFileSync, CSC } from '../csc-shim.ts';
import { spawn } from 'node:child_process';
import { mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
// 2026-12-20: own folder per process and own files per mutant (concurrent runs of one tree shared keepkinds-mutant.cs/.exe: csc
// errors; a scanner can hold a just-run exe) and the cloudinggates retry of transient csc-write / exe-start failures (status null,
// CS0016), without a wait (PURE: no clock); a real compile error or a test exit never retries.
// The mutants run in SHARDS child processes beside the real-core run (one csc per mutant was ~35-78 s in one process).
const out = join(ROOT, 'build', 'selftest', `keepkinds-${process.pid}`);
mkdirSync(out, { recursive: true });
process.on('exit', () => { try { rmSync(out, { recursive: true, force: true }); } catch { /* a scanner still holds a file: build/ is ignored */ } });
const transient = (e: any) => e?.status == null || /CS0016|being used by another process|cannot access the file/i.test(String(e?.stderr ?? '') + String(e?.stdout ?? ''));
function retrying<T>(f: () => T, tries = 4): T {
  for (let i = 1; ; i++) {
    try { return f(); } catch (e) { if (i >= tries || !transient(e)) throw e; }
  }
}
const test = join(import.meta.dirname, 'KeepKindsTest.cs');
const deps = ['UnloadDesimCore.cs', 'CloudedHouseboatsCore.cs', 'CloudedWorldTypesCore.cs', 'CloudedSlicedCore.cs'].map(f => join(SRC, f));
// true = every case passed, false = the test's own FAIL; a compile error, start failure (after the retries), crash or hang throws
// and is never a kill (tools/selftest/mutant.ts)
const run = (core: string, exe: string, quiet: boolean): boolean => {
  retrying(() => execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core, ...deps], { stdio: quiet ? 'pipe' : 'inherit' }));
  return retrying(() => testPasses(exe, quiet ? '-mut' : '', 60000));
};

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const coreSrc = readFileSync(join(SRC, 'CloudedCore.cs'), 'utf8');
const SHARDS = 4;
const shard = process.argv.find(a => a.startsWith('--shard='))?.slice(8).split('/').map(Number);   // child: [index, count]
const kids = shard ? [] : Array.from({ length: SHARDS }, (_, k) => new Promise<number>(done =>
  spawn(process.execPath, [...process.execArgv, import.meta.filename, `--shard=${k}/${SHARDS}`], { windowsHide: true, stdio: 'inherit' }).on('error', () => done(-1)).on('close', c => done(c ?? -1))));
if (!shard) must(run(join(SRC, 'CloudedCore.cs'), join(out, 'keepkinds-test.exe'), false), 'glue scenarios on the real core');

const mutants: [string, string, string][] = [
  ['no parent closure (holder clouded)', 'if (keep[i] && !keep[p]) { keep[p] = true; grew = true; }', ''],
  ['vehicle kind never applies', 'return switchOn && isVehicle && residentHome && !hhExempt;', 'return false;'],
  ['vehicle kind ignores the switch', 'return switchOn && isVehicle && residentHome && !hhExempt;', 'return isVehicle && residentHome && !hhExempt;'],
  ['urn kind never applies', 'return switchOn && isUrn && !hhExempt;', 'return false;'],
  ['urn kind ignores the switch', 'return switchOn && isUrn && !hhExempt;', 'return isUrn && !hhExempt;'],
  ['urn kind ignores the household rule', 'return switchOn && isUrn && !hhExempt;', 'return switchOn && isUrn;'],
  ['role sets: partners never kept', 'if (lotPartners != null) foreach (string t in chain) if (lotPartners.Contains(t)) return "role set";', ''],
  ['role sets ignore the switch', 'if (!setsOn || hhExempt) return null;', 'if (hhExempt) return null;'],
  ['M5 giver never kept', 'if (isGiver) return "role set";', 'if (isGiver) return null;'],
  ['gangway kind never applies', 'return switchOn && isGangway && !hullBound && portWorld && !hhExempt;', 'return false;'],
  ['gangway kind ignores the switch', 'return switchOn && isGangway && !hullBound && portWorld && !hhExempt;', 'return isGangway && !hullBound && portWorld && !hhExempt;'],
  ['gangway kind keeps a bound gangway', 'return switchOn && isGangway && !hullBound && portWorld && !hhExempt;', 'return switchOn && isGangway && portWorld && !hhExempt;'],
  ['gangway kind ignores the household rule', 'return switchOn && isGangway && !hullBound && portWorld && !hhExempt;', 'return switchOn && isGangway && !hullBound && portWorld;'],
  ['gangway kind ignores the world', 'return switchOn && isGangway && !hullBound && portWorld && !hhExempt;', 'return switchOn && isGangway && !hullBound && !hhExempt;'],
  ['named warp: names ignored (targets cloud)', 'return warp && (!narrowOn || named || hhExempt);', 'return warp && !narrowOn;'],
  ['named warp ignores the switch', 'return warp && (!narrowOn || named || hhExempt);', 'return warp && (named || hhExempt);'],
  ['keep re-cloud: household lot re-clouded', 'return switchOn && nativeOk && hhKnown && !hhLot && !exemptSimOn && RecloudKeepKinds(kinds);', 'return switchOn && nativeOk && hhKnown && !exemptSimOn && RecloudKeepKinds(kinds);'],
  ['keep re-cloud: unknown-household lot re-clouded', 'return switchOn && nativeOk && hhKnown && !hhLot && !exemptSimOn && RecloudKeepKinds(kinds);', 'return switchOn && nativeOk && !hhLot && !exemptSimOn && RecloudKeepKinds(kinds);'],
  ['keep re-cloud: household Sim on the lot ignored', 'return switchOn && nativeOk && hhKnown && !hhLot && !exemptSimOn && RecloudKeepKinds(kinds);', 'return switchOn && nativeOk && hhKnown && !hhLot && RecloudKeepKinds(kinds);'],
  ['keep re-cloud: kept object destroyed', 'foreach (ulong id in vector) if (kept == null || !kept.ContainsKey(id)) r.Add(id);', 'foreach (ulong id in vector) r.Add(id);'],
  ['keep re-cloud: persisted row written', 'public static int SecondKeepAction(bool gateOk, int pass) { return gateOk && pass == 2 ? kKeepFeed : kKeepNone; }', 'public static int SecondKeepAction(bool gateOk, int pass) { return gateOk ? kKeepRow : kKeepNone; }'],
  ['keep re-cloud: other kinds kept', 'foreach (string k in kinds.Split(\'+\')) if (k != "vehicle" && k != "urnstone" && k != "gangway" && k != "weather stone") return false;', ''],
  ['stone recloud: stone destroyed by the re-cloud', 'foreach (ulong id in vector) if (kept == null || !kept.ContainsKey(id)) r.Add(id);', 'foreach (ulong id in vector) if (kept == null || !kept.ContainsKey(id) || id == 201) r.Add(id);'],
  ['stone recloud: busy stone re-clouded', 'return switchOn && isStone && calm && !hhExempt;', 'return switchOn && isStone && !hhExempt;'],
  ['stone retry: never retries', 'return !t ? -1 : tries <= 1 ? kStRcFirstUs : kStRcNextUs;', 'return -1;'],
  ['stone retry: no cap', 'if (answer == null || tries >= kStRcTries || answer.IndexOf("recloud refused") < 0) return -1;', 'if (answer == null || answer.IndexOf("recloud refused") < 0) return -1;'],
  ['stone retry: every refusal retried (household home too)', 'return !t ? -1 : tries <= 1 ? kStRcFirstUs : kStRcNextUs;', 'return tries <= 1 ? kStRcFirstUs : kStRcNextUs;'],
  ['stone retry: in-flight answers final', 'bool t = answer.Contains("(retry)") || answer.Contains(" in flight");', 'bool t = false;'],
  ['stone retry: household Sim near final', '{ kActive, kSimsOn, kHouseholdNear, kCameraNear,', '{ kActive, kSimsOn, kCameraNear,'],
  ['stone retry: no backoff (60 s first)', 'return !t ? -1 : tries <= 1 ? kStRcFirstUs : kStRcNextUs;', 'return !t ? -1 : kStRcNextUs;'],
  ['stone recloud: step feeds a paged lot', 'return on && lotLoaded && StoneKeptLift(kYes, kinds) == kNo && RecloudKeepKinds(kinds);', 'return on && StoneKeptLift(kYes, kinds) == kNo && RecloudKeepKinds(kinds);'],
  ['stone recloud: household lot re-clouded', 'return stoneKept ? StoneKeptLift(stoneLot, kinds) : stoneLot;', 'return kNo;'],
  ['stone recloud: stone lot re-clouded without the keep', 'return stoneKept ? StoneKeptLift(stoneLot, kinds) : stoneLot;', 'return StoneKeptLift(stoneLot, kinds);'],
  ['stone recloud: stone kind not a re-cloud kind (row never real)', 'k != "gangway" && k != "weather stone") return false;', 'k != "gangway") return false;'],
  ['stone recloud: RecloudDecide ignores the stone lot', 'if (f.StoneLot == kYes) return kWeatherStoneLot;   // re-cloud: refused unless', 'if (false) return kWeatherStoneLot;   // re-cloud: refused unless'],
  ['stone row: kept stone pages its lot back in (r4)', 'return keepsRow && calm ? kNo : stoneLot;', 'return stoneLot;'],
  ['stone row: busy stone stays out', 'return keepsRow && calm ? kNo : stoneLot;', 'return keepsRow ? kNo : stoneLot;'],
  ['stone row: plain row stays out', 'return keepsRow && calm ? kNo : stoneLot;', 'return calm ? kNo : stoneLot;'],
  ['stone row: always lifted', 'return keepsRow && calm ? kNo : stoneLot;', 'return kNo;'],
  ['keep re-cloud: OutWrite keep bit lost', 'public static int RecloudOutSame(bool same, bool keeps) { return (same ? 1 : 0) | (keeps ? 2 : 0); }', 'public static int RecloudOutSame(bool same, bool keeps) { return same ? 1 : 0; }'],
  ['stone kind never applies (stone clouded, second stone)', 'return switchOn && isStone && calm && !hhExempt;', 'return false;'],
  ['stone row never lifts the stone lot (rest not clouded)', 'foreach (string k in kinds.Split(\'+\')) if (k == "weather stone") return kNo;', ''],
  ['stone kind ignores the household rule', 'return switchOn && isStone && calm && !hhExempt;', 'return switchOn && isStone && calm;'],
  ['stone kind ignores busy', 'return switchOn && isStone && calm && !hhExempt;', 'return switchOn && isStone && !hhExempt;'],
  ['stone spawn: failed page-in lot used', 'public static bool StoneSpawnLotOk(bool born, bool pagedIn) { return !born || pagedIn; }', 'public static bool StoneSpawnLotOk(bool born, bool pagedIn) { return true; }'],
  ['stone spawn: never held (second stone)', 'return pinLot != 0 && !stoneBound && pinLotOut; }', 'return false; }'],
  ['stone spawn: held with a bound stone', 'return pinLot != 0 && !stoneBound && pinLotOut; }', 'return pinLot != 0 && pinLotOut; }'],
  ['stone spawn: held with the pin lot loaded', 'return pinLot != 0 && !stoneBound && pinLotOut; }', 'return pinLot != 0 && !stoneBound; }'],
  ['house ref: any reached object counts as kept', 'foreach (ulong id in via) if (id == 0 || !kept.ContainsKey(id)) return false;', 'foreach (ulong id in via) if (id == 0) return false;'],
  ['house ref: wish lot lifted', 'foreach (ulong id in via) if (id == 0 || !kept.ContainsKey(id)) return false;', 'foreach (ulong id in via) if (id != 0 && !kept.ContainsKey(id)) return false;'],
  ['house ref: empty via lifts', 'if (via == null || via.Count == 0 || kept == null) return false;', 'if (via == null || kept == null) return false;'],
  ['house ref: never lifts (stone lot held forever)', 'if (via == null || via.Count == 0 || kept == null) return false;', 'return false;'],
  ['named warp ignores the household rule', 'return warp && (!narrowOn || named || hhExempt);', 'return warp && (!narrowOn || named);'],
];
if (shard) {
  mutants.forEach(([name, from, to], i) => {
    if (i % shard[1] !== shard[0]) return;
    const f = join(out, `keepkinds-mutant-${i}.cs`);
    if (!isKilled(name, () => { writeFileSync(f, once(coreSrc, from, to)); return run(f, join(out, `keepkinds-mutant-${i}.exe`), true); })) fails++;
  });
  process.exit(fails === 0 ? 0 : 1);
}

// hook shape: the mark builds the kind from KeepVehicle with its own switch and a household gate, pins include the §50 hold,
// a vehicle row keeps the de-sim lift, one keepkind line per row, the hover replay never doubles a kept vehicle's helper
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const tuning = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const replay = readFileSync(join(SRC, 'CloudedReplay.cs'), 'utf8');
// docs/370 §217.5 (a) / §217.6 hook shape: switch on with clouding, second pass feeds keep lots (no row), the op re-reads the set,
// kept objects stay off the drop and the objects refusal, native ids before the cycle opens, the keepkind recloud line
const rk = readFileSync(join(SRC, 'CloudedRecloudKeep.cs'), 'utf8');
const rc = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8');
const sm = readFileSync(join(SRC, 'CloudedSecondMark.cs'), 'utf8');
must(/kCloudedRecloudKeep = true;/.test(inst) && tuning.includes('<kCloudedRecloudKeep value="True" />'), 'kCloudedRecloudKeep on with clouding (switch + tuning XML)');
must(rk.includes('static bool RkOn() { return Instantiator.kCloudedRecloudKeep && CbKeepOn() && Cb2On() && RecloudOn(); }'), 'keep re-cloud needs its switch, keep objects, the second pass and the re-cloud');
must(rk.includes('if (HouseholdExempt(s) || IsPlayerSim(s) || s == Sim.ActiveActor) return true;') && rk.includes('catch (Exception) { return true; }'), 'household / selected / unknown-scope Sim exempts the lot');
must(rk.includes('if (hh == null) return true;') && rk.includes('return CldHeld(lot, hh) != CloudedCore.kNo;'), 'household lot (home, property, held, unknown) exempt');
must(sm.includes('if (feed && keepKinds != null) sRcKeepWant[lot.LotId] = keepKinds;') && !/Mark\(1,/.test(sm), 'second pass feeds keep lots and writes no row');
must(born.includes('else if (r == CloudedCore.kPinned && hbUnit == 0 && markHh == null && RkOn()) Cb2Defer(lot, markSp);'), 'pinned lots of an unknown-household mark offered to the second pass');
must(rc.includes('try { kpWhy = RkPlan(lot, vector, out rkKept, out rkKinds); }'), 'the op re-reads the keep set live');
must(rc.includes('RcObjectsRefusal(lot, rkDrop)') && rc.includes('sl.Vector = ShortcutOn("cloudedrecloudmarkerlast") ? RecloudCore.MoveLast(rkDrop, RcIsMarker) : rkDrop;') && rc.includes('AcCapture(lot, id, rkDrop);'), 'kept objects stay off the refusal, the drop and the alarm capture');
must(rc.indexOf('RkRegister(id, rkDrop, rkKept.Count)') > 0 && rc.indexOf('RkRegister(id, rkDrop, rkKept.Count)') < rc.indexOf('int rc = CloudedIc.OutBegin(lo, hi);'), 'native keep ids before OutBegin');
must(rc.includes('CloudedCore.RecloudOutSame(same, rkKept != null)'), 'OutWrite carries the keep bit');
must(rc.includes('CbDiag(CloudedCore.KeepKindLine(id, rkKinds, rkKept.Count, rkDrop.Count) + " recloud");'), 'one keepkind recloud line per keep re-cloud');
must(rc.includes('FAIL keep set lost'), 'a lost kept object fails the drop');
must(/kCloudedKeepVehicles = true;/.test(inst) && tuning.includes('<kCloudedKeepVehicles value="True" />'), 'kCloudedKeepVehicles on with clouding (switch + tuning XML)');
must(born.includes('static bool CbKeepVehOn() { return CbKeepOn() && Instantiator.kCloudedKeepVehicles; }'), 'vehicle kind needs kCloudedKeepObjects and its own switch');
must(born.includes('bool hhExempt = Household.ActiveHousehold == null || lot.Household == Household.ActiveHousehold;'), 'household / unknown-scope home exempt');
must(born.includes('CloudedCore.KeepVehicle(CbKeepVehOn(), g is Sims3.Gameplay.Objects.Vehicles.Vehicle, lot.Household != null && !lot.IsWorldLot, hhExempt)'), 'kind from KeepVehicle');
must(born.includes('key = CloudedCore.OwnableHold(lot.Household != null') && born.includes('pins[i] = key != null;'), 'keep plan pins include the §50 vehicle hold');
must(born.includes('if (!CloudedCore.KeepDesim(sCbKeepKinds)) f.DesimClear = CloudedCore.kUnknown;'), 'vehicle row keeps the de-sim lift');
must(born.includes('CbDiag(CloudedCore.KeepKindLine(lot.LotId, sCbKeepKinds, st.Count - ok, ok));'), 'one keepkind line per keep row');
must(/r = CbHomeGate\(lot, r, markHh/.test(born), 'household home gate still runs after the keep decision');
must(replay.includes('hoverHelper.GetValue(v) == null'), 'replay does not double a kept vehicle\'s hover helper');
// docs/990 §3.5 urnstone kind: own switch, household gate, replaces the born-urn park path while on
const bornUrn = readFileSync(join(SRC, 'CloudedBornUrn.cs'), 'utf8');
must(/kCloudedKeepUrns = true;/.test(inst) && tuning.includes('<kCloudedKeepUrns value="True" />'), 'kCloudedKeepUrns on with clouding (switch + tuning XML)');
must(born.includes('static bool CbKeepUrnOn() { return CbKeepOn() && Instantiator.kCloudedKeepUrns; }'), 'urn kind needs kCloudedKeepObjects and its own switch');
must(born.includes('CloudedCore.KeepUrn(CbKeepUrnOn(), g is Sims3.Gameplay.Objects.Urnstone, hhExempt)'), 'urn kind from KeepUrn with the household gate');
must(bornUrn.includes('Instantiator.kCloudedBornUrns && !CbKeepUrnOn()'), 'urn kind turns the born-urn park path off');
// docs/990 §3.2 role sets: own switch, community lots and household gate, partners collected before the kinds
must(/kCloudedKeepRoleSets = true;/.test(inst) && tuning.includes('<kCloudedKeepRoleSets value="True" />'), 'kCloudedKeepRoleSets on with clouding (switch + tuning XML)');
must(born.includes('static bool CbKeepSetsOn() { return CbKeepOn() && Instantiator.kCloudedKeepRoleSets; }'), 'role sets need kCloudedKeepObjects and their own switch');
must(born.includes('if (CbKeepSetsOn() && !hhExempt && lot.IsCommunityLot) foreach (GameObject g in objs) if (g is Sims3.Gameplay.Interfaces.IRoleGiver) CloudedCore.KeepAddPartners(CbChain(g), partners);'), 'partners from the lot\'s givers (community, not exempt)');
must(born.includes('partners, hhExempt || !lot.IsCommunityLot)'), 'role kind gets the household / community gate');
// docs/990 §3.4 gangway kind: own switch, hull-bound / Isla Paradiso / household + houseboat gate, port page-in trigger after world start
must(/kCloudedKeepGangways = true;/.test(inst) && tuning.includes('<kCloudedKeepGangways value="True" />'), 'kCloudedKeepGangways on with clouding (switch + tuning XML)');
must(born.includes('static bool CbKeepGwOn() { return CbKeepOn() && Instantiator.kCloudedKeepGangways; }'), 'gangway kind needs kCloudedKeepObjects and its own switch');
must(born.includes('CloudedCore.KeepGangway(CbKeepGwOn(), true, gw.GetHouseboat() != null, GameUtils.GetCurrentWorld() == WorldName.IslaParadiso, hhExempt || HbHouseholdSails())'), 'gangway kind: hull-bound, Isla Paradiso, household and houseboat gate');
must(born.includes('"SetPortGangway", new Type[] { typeof(Sims3.Gameplay.Objects.Island.Gangway) }, typeof(CbPortHook), "PortHook", "PortOrig")'), 'hull-to-port trigger patched');
must(born.includes('if (CbKeepGwOn() && sCbWorldStarted && gangway != null && gangway.LotCurrent != null) CbFirst(gangway.LotCurrent, "hull to port");'), 'hull-to-port pages the port in (switch, live only)');
must(born.includes('if ((r == CloudedCore.kPinned || r == CloudedCore.kWeatherStoneLot) && hbUnit == 0 && CbKeepOn())'), 'houseboat unit lots never become keep rows (§174)');
// docs/414 / docs/370 §215 stone kind: own switch, calm + household gate, the lift after the keep plan
const stone = readFileSync(join(SRC, 'CloudedWeatherStone.cs'), 'utf8');
must(/kCloudedKeepWeatherStone = true;/.test(inst) && tuning.includes('<kCloudedKeepWeatherStone value="True" />'), 'kCloudedKeepWeatherStone on with clouding (switch + tuning XML)');
must(born.includes('static bool CbKeepStoneOn() { return CbKeepOn() && Instantiator.kCloudedKeepWeatherStone; }'), 'stone kind needs kCloudedKeepObjects and its own switch');
must(born.includes('CloudedCore.KeepStone(CbKeepStoneOn(), true, StoneCalmNow(ws), hhExempt)) return "weather stone";'), 'stone kind from KeepStone with the busy + household gate');
must(born.includes('f.StoneLot = CloudedCore.StoneKeptLift(f.StoneLot, sCbKeepKinds);'), 'stone lot lifted only by a row that keeps the stone');
must(stone.includes('CloudedCore.StoneCalm(s == WeatherStone.WeatherStoneState.ReadyForSummoning || s == WeatherStone.WeatherStoneState.Resting, n)') && stone.includes('catch (Exception) { return false; }'), 'busy read fails closed');
must(stone.includes('(bnd == null || bnd.HasBeenDestroyed) && CbIndex(pin) >= 0'), 'live-mode settle pages the stone lot in only when no stone is bound');
// docs/370 §215.3 stone keep re-cloud: once-per-load step after the §187 pass, only through the keep op, StoneLot lift by kept stone
const strc = readFileSync(join(SRC, 'CloudedStoneRecloud.cs'), 'utf8');
must(strc.includes('static bool StRcOn() { return CbKeepStoneOn() && RkOn() && StonePinOn(); }'), 'stone recloud needs the stone switch, the keep re-cloud and clouding');
must(strc.includes('if (!CloudedCore.StoneRecloudWant(StRcOn(), loaded, k))') && strc.includes('sRcKeepWant[id] = k;'), 'stone step feeds only a loaded lot whose plan keeps the stone, through the keep op');
// gap2-festival rerun9: a harness kind pick that is the stone lot gets the same keep (else refused "holds the world's WeatherStone")
must(strc.includes('if (id == 0 || id != sStonePin || !StRcOn() || sRcKeepWant.ContainsKey(id)) return;') && strc.includes('if (!CloudedCore.StoneRecloudWant(true, loaded, k)) return;') && rc.includes('if (op.StartsWith("recloud-kind:")) StRcHarnessKeep(id);'), 'harness kind pick on the stone lot is fed the K3 keep, only with the stone switches on');
must(strc.includes('sStRcEpoch = sCbEpoch;') && strc.includes('!sCb2Pending && sCb2Feed.Count == 0'), 'stone step once per load, after the §187 pass and feed');
must(born.includes('StRcStep();'), 'stone step runs in the born tick');
must(strc.includes('if (sStRcLot == 0) StRcRetry(r);') && strc.includes('                StRcRetry(ans);') && strc.includes('long w = CloudedCore.StoneRecloudRetryUs(answer, sStRcTries);'), 'stone step retries transient refusals, answered at once or by the op (§215.6)');
must(strc.includes('if (sStRcClockUs != 0 && !RcPaused()) sStRcWaitUs -= now - sStRcClockUs;') && strc.includes('if (!due) { sStRcDueAt = 0; sStRcClockUs = 0; return; }'), 'retry wait counts unpaused due time only, every retry passes the due check again');
must(strc.includes('sStRcTries = 0; sStRcWaitUs = 0; sStRcRuns++;') && strc.includes('&& sStRcWaitUs == 0) + " on=" + StRcOn() + " runs=" + sStRcRuns'), 'tries + wait reset per load; status done only with no retry waiting, runs counts loads');
must(rc.includes('CloudedCore.LotFacts rf = RcFacts(lot, vector, RkStoneOnly(rkKept));') && strc.includes('if (!RkStoneKept(kept)) return null;') && strc.includes('r[WeatherStone.Instance.ObjectId.Value] = true;') && rc.includes('bool house = !w.HouseComplete || (w.House.ContainsKey(lot) && !CloudedCore.HouseRefKeptOnly(via, kept));'), 'keep op: household reach only through kept objects lifts (docs/370 §215.7), walk incomplete still holds');
must(rc.includes('complete = RcReach(roots, 6, kRcHouseCap, false, lots, via);') && rc.includes('if (l != null) { lots[l] = true; RcVia(via, l, gid); }') && rc.includes('cur = new RcReacher(roots, 6, kRcHouseCap, false, W.House, W.HouseVia);'), 'house walk records the object per lot (plain and sliced walk); an unread id is 0 and never kept');
must(stone.includes('sStoneSideAsked = false; sStRcLot = 0; }'), 'a stone op cut off by a world change is dropped at the reset');
must(rc.includes('if (r == CloudedCore.kSimRefers || (r == CloudedCore.kCloudable && RkStoneKept(rkKept))) DiagLine(RcRefersLine(id));'), 'refers refusal and the stone keep success log npc / walk / via');
// docs/370 §215.8 CbScan lift: before Decide, only for a keep row with a calm, idle, unclaimed stone; the back line counts exempt Sims
must(/if \(f\.StoneLot == CloudedCore\.kYes\) f\.StoneLot = CloudedCore\.StoneRowFact\(f\.StoneLot, keeps, StoneRowCalm\(lot\)\);[^\n]*\r?\n\s+r = CloudedCore\.Decide\(f, vac, VnOn\(\)\);/.test(born), 'must-load scan lifts the stone fact of a calm keep row before Decide');
must(stone.includes('if (!CbKeepStoneOn() || StoneLotScope(lot) != CloudedCore.kNo) return false;') && stone.includes('if (!StoneCalmNow(w) || !StoneIdle(w)) return false;'), 'stone row calm: household / selected / unknown scope, busy or used stone never');
must(strc.includes('if (HouseholdExempt(s) || IsPlayerSim(s)) exempt++; else npc++;') && strc.includes('catch (Exception) { exempt = -1; }') && rc.includes('StRcBack(k.Id, k.Why);'), 'stone back line: household Sims and unread counted apart');
must(strc.includes('if (stones > 1) ShortcutLog("stonercl: ERROR " + stones + " weather stones after the page-in of lot 0x"'), 'a second stone after the page-in of the stone lot is reported');
must(rc.includes('if (rkKept != null) rf.StoneLot = CloudedCore.RecloudStoneFact(rf.StoneLot, RkStonesKept(lot, rkKept), rkKinds);') && rc.includes('if (sRcKeepWant.ContainsKey(id) || !sHsKeepPort.ContainsKey(id) && StRcKeepLot(lot))'), 'StoneLot lifted only by a keep op holding every live stone; a stone lot asks the keep plan unless it is a sail port');
// a sail port keeps its hull / gangway plan; that plan names no stone kind, so a stone on the port lot keeps the whole lot in
must(rc.includes('else if (sHsKeepPort.ContainsKey(id))') && rc.includes('rkKinds = "sail";') && rc.includes('rkWhy = HsKeepPlan(id, vector, out rkKept);'), 'a sail port with a stone still takes HsKeepPlan');
must(/if \(!CloudedCore\.StoneSpawnLotOk\(born, inNow\)\)\s*\{[^}]*list\.Remove\(lot\);\s*continue;/.test(stone) && stone.includes('bool born = CbIndex(lot.LotId) >= 0, inNow = born && CbPageIn(lot.LotId, "weather stone");'), 'stone spawn skips a drawn lot whose page-in failed (before FindGoodLocation)');
must(/CloudedCore\.StoneSpawnHold\(sStonePin, bound, sStonePin != 0 && CbCount\(\) > 0 && CbIndex\(sStonePin\) >= 0\)\)\s*\{[^}]*return;/.test(stone) && stone.indexOf('CloudedCore.StoneSpawnHold(') < stone.indexOf('SpawnOrig();') && stone.indexOf('StoneSettle(); }') < stone.indexOf('CloudedCore.StoneSpawnHold(')
  // the original spawn sits inside the !done branch; the lazy match stops at SpawnHook's end (before SpawnOrig's declaration)
  && /if \(!done\)\s*\{(?:(?!public static void)[\s\S])*?SpawnOrig\(\);(?:(?!public static void)[\s\S])*?sStoneMade\.Add/.test(stone) && stone.split('SpawnOrig();').length === 2, 'no spawn (ours or EA\'s) while the pinned stone lot is out, decided after the settle');
// our own spawn notes its stone (the cleanup's only destroy proof); the household line is its own reason
must(/s\.AddToWorld\(\);\s*sStoneMade\.Add\(s\.ObjectId\.Value\);/.test(stone), 'our own spawned stone is noted as made');
must(stone.includes('scope[i] == CloudedCore.kYes && idle[i] && proven ? "household-lot"'), 'household-lot reason only when the scope check alone keeps the stone');
must(stone.includes('bool home = lot.Household != null || a.LotHome == lot || lot == LotManager.ActiveLot;'), 'stone lot scope: a household lot, the active home and the active lot count as household');
// docs/990 §3.6 named-warp step 1: own switch, named check, household gate, one keepkind line per warp lot
const special = readFileSync(join(SRC, 'CloudedSpecial.cs'), 'utf8');
must(/kCloudedNamedWarpTargets = true;/.test(inst) && tuning.includes('<kCloudedNamedWarpTargets value="True" />'), 'kCloudedNamedWarpTargets on with clouding (switch + tuning XML)');
must(special.includes('static bool CbWarpNarrowOn() { return CbKeepOn() && Instantiator.kCloudedNamedWarpTargets; }'), 'named warp needs kCloudedKeepObjects and its own switch');
must(special.includes('return CloudedCore.WarpHolds(CbWarpNarrowOn(), warp, warp && CbWarpNamed(g), CbWarpExempt(g.LotCurrent));'), 'named warp hold from WarpHolds with the household gate');
const warpExempt = 'static bool CbWarpExempt(Lot lot) { return Household.ActiveHousehold == null || lot == null || lot.Household == Household.ActiveHousehold; }';
must(special.includes(warpExempt), 'household / unknown-scope lot exempt (null household, null lot, household lot)');
// mutants of the predicate (null lot not exempt, no household compare, no null-household clause): the same check must fail on each
let warpKilled = 0;
for (const m of [warpExempt.replace('|| lot == null ', '|| (lot != null) '), warpExempt.replace(' || lot.Household == Household.ActiveHousehold', ''), warpExempt.replace('Household.ActiveHousehold == null || ', '')]) { const dead = m !== warpExempt && !special.replace(warpExempt, m).includes(warpExempt); must(dead, 'warp exempt mutant survives: ' + m); if (dead) warpKilled++; }
console.log('warp exempt mutations killed ' + warpKilled + '/3');
must(special.includes('bool warp = CbWarpHolds(g);') && special.includes('CbWarpLines();'), 'mark hold and keepkind lines use the narrowed rule');

if (process.argv.includes('--self-check')) must(mutants.length >= 3, 'self-check: mutants listed');
for (const [k, c] of (await Promise.all(kids)).entries()) must(c === 0, `mutant shard ${k}/${SHARDS} exit ${c}`);
console.log(fails === 0 ? 'keepkinds: OK' : `keepkinds: ${fails} FAIL`);
process.exit(fails === 0 ? 0 : 1);
