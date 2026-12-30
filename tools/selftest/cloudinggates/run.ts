// Behaviour tests of the clouding gate decisions with a mutation kill rate (test audit 12-08 part B): teleport gate, spawn gate,
// venue hooks H1 / H2 on the sliced page-in, lot states (CloudedCore), save-load hold (CSL, only once S4's HoldObject is in).
// Each area compiles GatesTest.cs with its define and its cores; then every mutation (one per exemption branch, ceiling,
// refusal-to-vanilla and never-strand rule) is compiled from a copy of its core and must FAIL. Source-shape checks pin the
// wiring (household predicates, HouseholdToo never lifting a teleport / refusal / clear), each with a source mutation it must catch.
// Windows (.NET Framework csc).
//   node tools/selftest/cloudinggates/run.ts            tests + every mutation (prints killed/total)
//   node tools/selftest/cloudinggates/run.ts --quick    tests + shape only
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
// 2026-12-10: flaked in selftest-all, fine alone. Own folder per process (two runs of one tree shared the .exe names; a locked exe broke csc /out) and
// retries of the two steps a busy machine fails without meaning anything: csc writing or the OS starting a fresh .exe (virus scanner, load:
// status null / ENOENT / EBUSY / EPERM). A real compile error or a non-zero exit of the test (status set) is never retried.
const out = join(ROOT, 'build', 'selftest', `cloudinggates-${process.pid}`);
mkdirSync(out, { recursive: true });
process.on('exit', () => { try { rmSync(out, { recursive: true, force: true }); } catch { /* a scanner still holds a file: build/ is ignored */ } });
const transient = (e: any) => e?.status == null || /CS0016|being used by another process|cannot access the file/i.test(String(e?.stderr ?? '') + String(e?.stdout ?? ''));
function retrying<T>(f: () => T, tries = 4, wait: (ms: number) => void = (ms) => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms)): T {
  for (let i = 1; ; i++) {
    try { return f(); } catch (e) { if (i >= tries || !transient(e)) throw e; wait(500 * i); }
  }
}
const rd = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r?\n/g, '\r\n');

const hasCsl = rd('CloudedCore.cs').includes('public static bool HoldObject(');
const AREAS: Record<string, string[]> = {
  TP: ['CloudedTeleportGateCore.cs'],
  SPAWN: ['CloudedSpawnGateCore.cs'],
  SLICED: ['CloudedSlicedCore.cs'],
  VEN: ['CloudedVenuesCore.cs', 'CloudedReentryCore.cs'],
  CREATE: ['CloudedCreateCore.cs'],
  LOT: ['CloudedCore.cs', 'UnloadDesimCore.cs'],
  ...(hasCsl ? { CSL: ['CloudedCore.cs', 'UnloadDesimCore.cs'] } : {}),
};

// compile one area (one core optionally replaced by mutated text) and run it; true = all cases passed, false = the test's own FAIL;
// a compile error, start failure (after the retries), crash or hang throws and is never a kill (tools/selftest/mutant.ts)
function run(area: string, tag: string, swap?: [string, string]): boolean {
  const files = AREAS[area].map((f) => {
    if (!swap || swap[0] !== f) return join(SRC, f);
    const p = join(out, `cloudinggates-${tag}-${f}`);
    writeFileSync(p, swap[1], 'latin1');
    return p;
  });
  const exe = join(out, `cloudinggates-${area}${tag ? '-' + tag : ''}.exe`);
  const quiet = !!swap;
  retrying(() => execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/define:${area}`, `/out:${exe}`,
    join(import.meta.dirname, 'GatesTest.cs'), ...files], { stdio: quiet ? 'pipe' : 'inherit' }));
  return retrying(() => testPasses(exe, quiet ? tag : '', 60000));
}

let bad = 0;
{ // retrying: a spawn failure (no status) is retried, a real non-zero exit or compile error (status set) is not
  let n = 0;
  const spawnFail = Object.assign(new Error('spawn EBUSY'), { status: null });
  if (retrying(() => { if (++n < 3) throw spawnFail; return 7; }, 4, () => {}) !== 7 || n !== 3) bad++, console.log('FAIL retrying: spawn failure not retried');
  n = 0;
  try { retrying(() => { n++; throw Object.assign(new Error('exit 1'), { status: 1, stderr: 'error CS1002' }); }, 4, () => {}); bad++; } catch { /* expected */ }
  if (n !== 1) bad++, console.log('FAIL retrying: a real failure was retried');
  n = 0;
  if (retrying(() => { if (++n < 2) throw Object.assign(new Error('x'), { status: 1, stderr: 'fatal error CS0016: Could not write to output file' }); return 1; }, 4, () => {}) !== 1) bad++;
}
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
for (const a of Object.keys(AREAS)) if (!run(a, '')) fail(`area ${a}`);
if (!hasCsl) console.log('note: CSL area skipped (CloudedCore.HoldObject not in this tree; it comes with docs/389 S4)');

// ---- source shape: the production sites feed the cores the right household facts ----
// docs/405 §7 swap targets: [method, decompiled file, signature text]; pinned by grep in game-copy/decompiled (never copied)
const NEV_TARGETS: [string, string, string][] = [
  ['OnObjectLotUpdate', 'SimIFace/Sims3.SimIFace/World.cs', 'private static void OnObjectLotUpdate(ulong objectId, ulong lotId, int level, int roomId)'],
  ['OnObjectPendingDestruction', 'SimIFace/Sims3.SimIFace/World.cs', 'private static void OnObjectPendingDestruction(ulong objectId, ulong lotId)'],
  ['OnLotAdded', 'SimIFace/Sims3.SimIFace/World.cs', 'private static void OnLotAdded(ulong lotId, bool editable)'],
  ['OnLotRemoved', 'SimIFace/Sims3.SimIFace/World.cs', 'private static void OnLotRemoved(ulong lotId)'],
  ['OnObjectVideoStopped', 'SimIFace/Sims3.SimIFace/World.cs', 'private static void OnObjectVideoStopped(ulong objectId)'],
  ['OnWorldEvent', 'Sims3GameplaySystems/Sims3.Gameplay.Core/LotManager.cs', 'public static void OnWorldEvent(object sender, EventArgs args)'],
  ['OnRoutingEventHandler', 'Sims3GameplaySystems/Sims3.Gameplay.Core/LotManager.cs', 'public static bool OnRoutingEventHandler(object sender, World.OnRoutingEventArgs args)'],
  ['OnRoutingEvent_ObstaclesEncountered_Handler', 'Sims3GameplaySystems/Sims3.Gameplay.Core/LotManager.cs', 'public static bool OnRoutingEvent_ObstaclesEncountered_Handler(object sender, World.OnRoutingEvent_ObstaclesEncountered_Args args)'],
  ['OnNativeEvent', 'ScriptCore/ScriptCore/EventQueue.cs', 'private void OnNativeEvent(uint type, uint subType, uint id, string message)'],
  ['OnSynchronousEvent', 'SimIFace/Sims3.SimIFace/StateMachineClient.cs', 'private void OnSynchronousEvent(IEvent evt)'],
];
{
  const dec = join(ROOT, 'game-copy', 'decompiled');
  let seen = 0;
  for (const [m, f, sig] of NEV_TARGETS) {
    let t: string;
    try { t = readFileSync(join(dec, f), 'latin1'); } catch { continue; }   // no game copy (public CI): shape pins skipped
    seen++;
    if (!t.includes(sig)) fail(`swap target signature not in the decompile: ${m} (${f})`);
  }
  if (seen) console.log(`native gate targets pinned in the decompile: ${seen}/${NEV_TARGETS.length}`); else console.log('note: game-copy/decompiled missing, swap target pins skipped');
}
type Shape = [string, string, (s: string) => boolean, [string, string]];   // name, file, check, source mutation it must catch
const SHAPES: Shape[] = [
  ['tpgate: HouseholdToo never lifts a teleport / far take (no HouseholdExempt)', 'CloudedTeleportGate.cs', (s) => !s.includes('HouseholdExempt('),
    ['if (!UhOn() || !TpGateCore.FarScope(true, UdPlayer(sim), false)) return false;', 'if (!UhOn() || !TpGateCore.FarScope(true, HouseholdExempt(sim), false)) return false;']],
  ['tpgate: far take scope from UdPlayer', 'CloudedTeleportGate.cs', (s) => s.includes('if (!UhOn() || !TpGateCore.FarScope(true, UdPlayer(sim), false)) return false;'),
    ['TpGateCore.FarScope(true, UdPlayer(sim), false)', 'TpGateCore.FarScope(true, false, false)']],
  ['tpgate: H1 trip start scope + TripTake npc = !UdPlayer', 'CloudedTeleportGate.cs',
    (s) => s.includes('if (a == null || !TpGateCore.FarScope(true, UdPlayer(a), a.LotCurrent == lot)) return true;') && s.includes('TpGateCore.TripTake(true, !UdPlayer(a), TownieUnseen(a, null), a.LotCurrent == lot, st)'),
    ['TpGateCore.TripTake(true, !UdPlayer(a),', 'TpGateCore.TripTake(true, true,']],
  ['tpgate: H2 far candidate scope', 'CloudedTeleportGate.cs', (s) => s.includes('!UhOn() || !TpGateCore.FarScope(true, UdPlayer(a), a.LotCurrent == lot)) return false;'),
    ['!UhOn() || !TpGateCore.FarScope(true, UdPlayer(a), a.LotCurrent == lot)) return false;', '!UhOn()) return false;']],
  ['tpgate: route catch-all scope', 'CloudedTeleportGate.cs', (s) => s.includes('!UhOn() || !TpGateCore.FarScope(true, UdPlayer(s), false)) return false;'),
    ['!TpGateCore.FarScope(true, UdPlayer(s), false)', 'false']],
  ['tpgate: seen-after-hold gives up', 'CloudedTeleportGate.cs', (s) => s.includes('st = TpGateCore.AfterHold(was, st, TownieUnseen(sim, null) && UfGoalUnseen(pos));'),
    ['TownieUnseen(sim, null) && UfGoalUnseen(pos)', 'true']],
  ['tpgate: an error refuses (vanilla path)', 'CloudedTeleportGate.cs', (s) => /catch \(Exception\) \{ return true; \}\s*\/\/ unknown = no placement/.test(s),
    ['catch (Exception) { return true; }   // unknown = no placement', 'catch (Exception) { return false; }   // unknown = no placement']],
  ['tpgate: hold gives up on cancel / gone', 'CloudedTeleportGate.cs', (s) => s.includes('if (sim.HasBeenDestroyed || sim.HasExitReason(ExitReason.Canceled) || sim.HasExitReason(ExitReason.CanceledByScript)) { st = TpGateCore.kGiveUp; break; }'),
    ['{ st = TpGateCore.kGiveUp; break; }', '{ break; }']],
  ['spawngate: household reference by IsPlayerSim, never HouseholdExempt', 'CloudedSpawnGate.cs', (s) => s.includes('foreach (Sim s in refs) if (IsPlayerSim(s)) hh = true;') && !s.includes('HouseholdExempt('),
    ['if (IsPlayerSim(s)) hh = true;', 'if (HouseholdExempt(s)) hh = true;']],
  ['sliced: H1 run act from IsPlayerSim', 'CloudedSliced.cs', (s) => s.includes('CloudedSlicedCore.RunAct(IsPlayerSim(a), SpiLoading(lot.LotId), SpiEtaOn());'),
    ['RunAct(IsPlayerSim(a),', 'RunAct(false,']],
  ['sliced: H2 queue act from IsPlayerSim', 'CloudedSliced.cs', (s) => s.includes('bool p = IsPlayerSim(a);') && s.includes('CloudedSlicedCore.QueueAct(p, SpiLoading(id), SpiEtaOn(), p && CbIndex(id) >= 0);'),
    ['bool p = IsPlayerSim(a);', 'bool p = HouseholdExempt(a);']],
  ['sliced: HouseholdToo never lifts a refusal (no HouseholdExempt)', 'CloudedSliced.cs', (s) => !s.includes('HouseholdExempt('),
    ['bool p = IsPlayerSim(a);', 'bool p = HouseholdExempt(a);']],
  ['venues: H1 runs the gate, then the sliced hook, then the page-in', 'CloudedVenues.cs',
    (s) => /Lot vl = VnLotOf\(ii\.Target\);[^\n]*if \(!TgTripStart\(ii, vl\)\) return false; if \(!SpiRunHook\(ii, vl\)\) return false; VnDest/.test(s),
    ['if (!SpiRunHook(ii, vl)) return false; ', '']],
  ['native gate: every dispatcher hook lowers depth in finally (one Leave(p) per Enter)', 'CloudedVenues.cs',
    (s) => { const e = s.split('sCbNativeEv.Enter("').length - 1, l = s.split('finally { sCbNativeEv.Leave(p); }').length - 1; return e >= 10 && e === l; },
    ['finally { sCbNativeEv.Leave(p); } }\r\n            public static void PendDestOrig', 'sCbNativeEv.Leave(p); }\r\n            public static void PendDestOrig']],
  ['native gate: every docs/405 §6 dispatcher is swapped', 'CloudedVenues.cs',
    (s) => NEV_TARGETS.every(([m]) => s.includes(`NevBind(typeof(`) && new RegExp(`NevBind\\(typeof\\([\\w.]+\\), "${m}", `).test(s)),
    ['            bool w13 = NevBind(typeof(World), "OnObjectPendingDestruction", pd, typeof(NevWorld), "PendDestHook", "PendDestOrig", "world13", bound);\r\n', '            bool w13 = false;\r\n']],
  ['native gate: hot-path hooks are depth + call only (no counter, no log)', 'CloudedVenues.cs',
    (s) => { const b = s.slice(s.indexOf('public static class NevWorld'), s.indexOf('public static void EventHook(object sender')); const hooks = b.split('\n').filter((l) => /Hook\(/.test(l)); return hooks.length === 7 && hooks.every((l) => /^\s*public static (void|bool) \w+Hook\([^)]*\) \{ string p = sCbNativeEv\.Enter\("\w+"\); try \{ (return )?\w+Orig\([^)]*\); \} finally \{ sCbNativeEv\.Leave\(p\); \} \}\r?$/.test(l)); },
    ['string p = sCbNativeEv.Enter("route"); try {', 'string p = sCbNativeEv.Enter("route"); PatchCounters()[kNevExtended]++; try {']],
  ['docs/405 §10: RequiredHook queues the re-cloud only after EA placement returned', 'CloudedBorn.cs',
    (s) => { const o = s.indexOf('RequiredOrig();'), q = s.indexOf('try { EvrQueue(); }'); return o > 0 && q > o && q - o < 120; },
    ['try { EvrQueue(); }', 'try { }']],
  ['docs/405 §10: unmarked new game collects the placed venues before the page-ins', 'CloudedBorn.cs',
    (s) => { const a = s.indexOf('if (unmarked != null) { sEvrKept.AddRange(unmarked); sEvrPlacing = true; }'), b = s.indexOf('born++; CbFirst(LotManager.GetLot(id), why);'); return a > 0 && a < b; },
    ['sEvrKept.AddRange(unmarked); sEvrPlacing = true;', '']],
  ['docs/405 §10: a page-in refusal queues the ep-venue lot again and waits without a job', 'CloudedBorn.cs',
    (s) => s.includes('if (CloudedReentryCore.EpPageInAgain(ans, t0, CbNowUs())) { a = 2;') && s.includes('if (CloudedReentryCore.EpPageInHold(sEvrPageInT0, sSpiFlight, CbNowUs())) return;'),
    ['if (CloudedReentryCore.EpPageInHold(sEvrPageInT0, sSpiFlight, CbNowUs())) return;', '']],
  ['docs/405 §10: native begin -7 during a page-in is marked for a retry', 'CloudedRecloud.cs',
    (s) => s.includes('CloudedReentryCore.BeginRetry(rc, sSpiFlight, CbIndex(id) >= 0, CbCount() >= 512)'),
    ['+ CloudedReentryCore.BeginRetry(rc, sSpiFlight, CbIndex(id) >= 0, CbCount() >= 512)', '']],
  ['docs/405 §10: CbStep hands the EP-venue lot before ScStep / RcStep', 'CloudedBorn.cs',
    (s) => { const b = s.slice(s.indexOf('static void CbStep(')); const e = b.indexOf('EvrStep();'), c = b.indexOf('ScStep();'), r = b.indexOf('RcStep();'); return e > 0 && e < c && c < r; },
    ['            EvrStep();   // docs/405', '            // docs/405']],
  ['docs/405 §10: the ep-venue queue reads its own op answer', 'CloudedBorn.cs', (s) => s.includes('string ans = ours ? null : RcAnswerOf(sEvrJob);'), ['RcAnswerOf(sEvrJob)', 'sRcJobAnswer']],
  ['savematrix rerun12: the race-test read line only under the test flag, after the owner read', 'CloudedBorn.cs',
    (s) => s.includes('RcAnswerOf(sEvrJob);\r\n                if (sEvrRaceTest && !ours) DiagLine(CloudedReentryCore.EpRaceRead(id, sRcJob, ans));'),
    ['if (sEvrRaceTest && !ours) DiagLine(', 'if (!ours) DiagLine(']],
  ['savematrix-slot4: a save cut ep-venue lot is handed again (only from the stays-in answer)', 'CloudedBorn.cs',
    (s) => s.includes('if (a == 1 && CloudedReentryCore.EpSaveCut(ans, sEvrCuts)) { a = 2; sEvrCuts++;') && s.includes('sEvrLost = false; sEvrGiven = 0; sEvrCuts = 0; }'),
    ['if (a == 1 && CloudedReentryCore.EpSaveCut(ans, sEvrCuts)) { a = 2;', 'if (false && CloudedReentryCore.EpSaveCut(ans, sEvrCuts)) { a = 2;']],
  ['docs/405 §10: the second pass reads its own op answer', 'CloudedSecondMark.cs', (s) => s.includes('(RcAnswerOf(op) ?? "recloud: out")'), ['RcAnswerOf(op)', 'sRcJobAnswer']],
  ['docs/405 §10: the second pass steps back for a due ep-venue lot before it begins', 'CloudedSecondMark.cs',
    (s) => { const y = s.indexOf('if (CloudedReentryCore.SecondYields(sEvrQueue.Count > 0, sEvrDue, sCb2YieldAt, now))'); return y > 0 && y < s.indexOf('RcHarness("recloud:0x"'); },
    ['CloudedReentryCore.SecondYields(sEvrQueue', 'false && CloudedReentryCore.SecondYields(sEvrQueue']],
  ['docs/405 §10: both job begins drop the op\'s old answer, every end keeps it', 'CloudedRecloud.cs',
    (s) => s.includes('sRcAnswers.Begin(op);') && s.includes('sRcAnswers.Begin(job);') && s.split('RcAnswer(op, r);').length === 3 && s.includes('RcAnswer(sRcJob, r); sRcJob = null;'),
    ['sRcAnswers.Begin(job);', '']],
  ['docs/405 §9: the slice drop leaves the destroy gate in its finally', 'CloudedRecloud.cs',
    (s) => /string dg = CbDestroyEnter\(\);[\s\S]{0,4000}?finally \{ sMgOwn--; if \(s\.RingOn\) CloudedIc\.DestroyRec\(2, 0\); CbDestroyLeave\(dg\); \}/.test(s),
    ['CloudedIc.DestroyRec(2, 0); CbDestroyLeave(dg); }', 'CloudedIc.DestroyRec(2, 0); }']],
  ['docs/405 §9: born destroy sites go through the gate', 'CloudedBorn.cs',
    (s) => (s.match(/CbDestroyGated\((g|o)\)/g) ?? []).length === 4 && s.includes('try { g.Destroy(); } finally { CbDestroyLeave(t); }'),
    ['try { g.Destroy(); } finally { CbDestroyLeave(t); }', 'g.Destroy(); CbDestroyLeave(t);']],
];
// ---- wiring pins (test audit 12-08 gap 7): each decision line of the shells, exact; any mutant of the line breaks the pin.
// The rule it carries is the name. Lines not pinned in these shells are logs, counters, cost lines or harness ops (docs/393 §7).
const PINS: [string, string, string][] = [
  ['tpgate: a Loaded landing places (vanilla)', 'CloudedTeleportGate.cs', 'if (st == TpGateCore.kLoaded) return false;\r\n                int was = st;'],
  ['tpgate: placement from the held state and the far switch', 'CloudedTeleportGate.cs', 'int act = TpGateCore.Placement(st, UhOn());'],
  ['tpgate: place = not refused', 'CloudedTeleportGate.cs', 'if (act == TpGateCore.kPlace) return false;'],
  ['tpgate: far first only on kFarFirst (a refusal never far-takes)', 'CloudedTeleportGate.cs', 'if (act == TpGateCore.kFarFirst && TgFarTake(sim, lot, pos, "teleport " + what)) return true;'],
  ['tpgate: hold loop runs while the state holds', 'CloudedTeleportGate.cs', 'while (TpGateCore.Holds(st))'],
  ['tpgate: hold ceiling gives up (EA route)', 'CloudedTeleportGate.cs', 'if (TpGateCore.Ceiling(waited))'],
  ['tpgate: car legs refused off Loaded', 'CloudedTeleportGate.cs', 'if (st == TpGateCore.kLoaded) return false;\r\n            PatchCounters()[kTgCarRefused]++;'],
  ['tpgate: backstop ignores Loaded, no Sim and the lot it stands on', 'CloudedTeleportGate.cs', 'if (st == TpGateCore.kLoaded || sim == null || lot == sim.LotCurrent) return;'],
  ['tpgate: far declined unless taken or pending', 'CloudedTeleportGate.cs', 'if (t != FarTake.Taken && t != FarTake.Pending)'],
  ['tpgate: H1 no lot or far off = vanilla', 'CloudedTeleportGate.cs', 'if (lot == null || !UhOn()) return true;'],
  ['tpgate: H1 state Clouded / Unloading only', 'CloudedTeleportGate.cs', 'if (!TpGateCore.FarState(st)) return true;'],
  ['tpgate: H1 far take after the hold', 'CloudedTeleportGate.cs', 'return !TgFarTake(a, lot, lot.EntryPoint(), "trip " + ii.GetType().Name);'],
  ['tpgate: H2 candidate = far state and unseen', 'CloudedTeleportGate.cs', 'return TpGateCore.FarState(TgState(lot)) && TownieUnseen(a, null);'],
  ['tpgate: route catch-all only to a Clouded lot, another lot, unseen', 'CloudedTeleportGate.cs', 'if (lot == null || lot == s.LotCurrent || TgState(lot) != TpGateCore.kClouded || !TownieUnseen(s, null)) return false;'],
  ['tpgate: route error = no take', 'CloudedTeleportGate.cs', 'catch (Exception) { return false; }\r\n        }\r\n\r\n        // ---- harness'],
  ['tpgate: harness pick never a player Sim', 'CloudedTeleportGate.cs', 'if (s == null || s.HasBeenDestroyed || UdPlayer(s) || !s.SimDescription.TeenOrAbove || !TownieUnseen(s, null)) continue;'],
  ['tpgate: far rule scope Other, never a player Sim', 'CloudedTeleportGate.cs', 'bool other = d != null && !IsPlayerSim(s) && FxDescScope(d) == FarScope.Other;'],
  ['tpgate: a far record arrives only while still held', 'CloudedTeleportGate.cs', 'if (!sFt4Desc.TryGetValue(v.Id, out d) || d == null || d.CreatedSim != null) continue;'],
  ['tpgate: arrival after its travel time', 'CloudedTeleportGate.cs', 'if (now < v.Due) continue;'],
  ['tpgate: held far record has no live Sim', 'CloudedTeleportGate.cs', 'return s != null && s.SimDescription != null && sFt4Desc.TryGetValue(s.SimDescription.SimDescriptionId, out d) && d != null && d.CreatedSim == null;'],
  ['spawngate: switch needs clouding live', 'CloudedSpawnGate.cs', 'static bool SgOn() { return Instantiator.kCloudedSpawnGate && ShortcutOn("cloudedborn") && CbLive(); }'],
  ['spawngate: rubble of a live fire stays', 'CloudedSpawnGate.cs', 'if (g is FireRubblePile && lot != null && lot.FireManager != null && lot.FireManager.EmergencyFireSituation != FireManager.FireSituationTypes.None) return false;'],
  ['spawngate: one-shot clear test', 'CloudedSpawnGate.cs', 'return CloudedSpawnGateCore.OneShotClearable(g.InInventory, g.Parent != null, g is Weeds, g.InUse, hh);'],
  ['spawngate: A clear test', 'CloudedSpawnGate.cs', 'return CloudedSpawnGateCore.Clearable(g.InInventory, g.Parent != null, g.InUse, hh);'],
  ['spawngate: clear only on, lot given', 'CloudedSpawnGate.cs', 'if (!SgOn() || lot == null) return 0;'],
  ['spawngate: spawners on this lot only', 'CloudedSpawnGate.cs', 'if (s == null || s.HasBeenDestroyed || SgLotAt(s.Position) != lot.LotId) continue;'],
  ['spawngate: member rule', 'CloudedSpawnGate.cs', 'if (CloudedSpawnGateCore.MemberKeeps(ex, !ex && SgClearable(g, out hh))) { all = false; if (hh) mh++; }'],
  ['spawngate: whole-set rule', 'CloudedSpawnGate.cs', 'if (!CloudedSpawnGateCore.ClearWhole(all, clear != null)) { kept += sn; keptHh += mh; continue; }'],
  ['spawngate: R2b spawns on this lot, not class C', 'CloudedSpawnGate.cs', 'if (g == null || SgExcluded(g) || SgSpaceRock(g) || SgLotAt(g.Position) != lot.LotId) continue;'],
  ['spawngate: soil and its crystal plant', 'CloudedSpawnGate.cs', 'if (CloudedSpawnGateCore.SpawnKept(cl, plant != null, cl && plant != null && CloudedSpawnGateCore.Clearable(plant.InInventory, false, plant.InUse, SgRefHh(plant, out hhPlant))))'],
  ['spawngate: one-shot pick', 'CloudedSpawnGate.cs', 'if (g == null || g is Sim || g.HasBeenDestroyed || !CloudedSpawnGateCore.OneShotPick(SgOneShot(g, out madeOnly), madeOnly, sSgMade.ContainsKey(g.ObjectId))) continue;'],
  ['spawngate: one-shot on this lot', 'CloudedSpawnGate.cs', 'if (SgLotAt(g.Position) != lot.LotId) continue;\r\n                    if (!SgOneShotClearable(g, lot, out hh)) { kept++; if (hh) keptHh++; continue; }'],
  ['spawngate: gate early-out (own op, off)', 'CloudedSpawnGate.cs', 'if (retObj == null || sCdOwn > 0 || !SgOn()) return;'],
  ['spawngate: gate leaves class C', 'CloudedSpawnGate.cs', 'if (g == null || g.HasBeenDestroyed || SgExcluded(g)) return;'],
  ['spawngate: gate blocks a clouded lot', 'CloudedSpawnGate.cs', 'if (!CloudedSpawnGateCore.Blocks(sCdOwn > 0, lot, sCdOwn == 0 && lot != 0 && HpCloudedNpc(lot))) return;'],
  ['spawngate: pre-block early-out', 'CloudedSpawnGate.cs', 'if (sp == null || sCdOwn > 0 || !SgOn()) return false;'],
  ['spawngate: pre-block a clouded lot', 'CloudedSpawnGate.cs', 'if (!CloudedSpawnGateCore.Blocks(sCdOwn > 0, lot, sCdOwn == 0 && lot != 0 && HpCloudedNpc(lot))) return false;'],
  ['spawngate: saw early-out', 'CloudedSpawnGate.cs', 'if (!SgOn() || g == ObjectGuid.InvalidObjectGuid || sCdOwn > 0 || sSgPending.Count >= kSgPendingMax) return;'],
  ['spawngate: step waits for placement', 'CloudedSpawnGate.cs', 'if (o != null && !o.HasBeenDestroyed && CloudedSpawnGateCore.StepWait(o.InWorld, o.InInventory, o.InWorld || o.InInventory ? p.Age : ++p.Age, kSgMaxAge)) { i++; continue; }'],
  ['spawngate: step judges placed one-shots', 'CloudedSpawnGate.cs', 'if (o != null && !o.HasBeenDestroyed && o.InWorld && !(o is Sim) && (SgOneShot(o, out madeOnly) || SgSpaceRock(o)))'],
  ['spawngate: NPC reader is HpClouded when the switch is off', 'CloudedFrozenPageOut.cs', 'if (!Instantiator.kCloudedFrozenPageOut) return HpClouded(id);   // switch OFF: exactly the old reader'],
  ['spawngate: step blocks a clouded lot', 'CloudedSpawnGate.cs', 'if (CloudedSpawnGateCore.Blocks(sCdOwn > 0, lot, sCdOwn == 0 && lot != 0 && HpCloudedNpc(lot)) && SgOneShotClearable(o, LotManager.GetLot(lot), out hh))'],
  ['spawngate: made-only remembered', 'CloudedSpawnGate.cs', 'if (madeOnly && sSgMade.Count < kSgPendingMax) sSgMade[o.ObjectId] = true;'],
  ['spawngate: world lots are 0', 'CloudedSpawnGate.cs', 'return lot == null || lot.IsWorldLot ? 0 : lot.LotId;'],
  ['venues: dest pass from the core', 'CloudedVenues.cs', 'int act = CloudedVenuesCore.Dest(on, hasActor, cb, born, born && CbBackedOff(lot.LotId), born && SpiOwnsDest(lot), !on && born && hasActor && IsPlayerSim(actor));'],
  ['venues: lookups past the lever gate', 'CloudedVenues.cs', 'bool born = (on || hasActor && cb) && CbIndex(lot.LotId) >= 0;'],
  ['venues: H8 defer from the core (switch, harness arm)', 'CloudedVenues.cs', 'bool defer = CloudedVenuesCore.ArrivalDefers(Instantiator.kCloudedArrivalDefer, sVnTeleArm || sCaArm);'],
  ['venues: H8 venue page-in only in place when not deferred', 'CloudedVenues.cs', 'if (!defer) VnDest(lot, "arrival");'],
  ['venues: H8 deferred arrivals queued, else cloudedarrive in place', 'CloudedVenues.cs', 'if (defer) VnArrivalQueue((Sim)(object)this, lot);'],
  ['native defer: gate from the core (switch, harness arm, depth)', 'CloudedVenues.cs', 'static bool NevDefers() { return CloudedVenuesCore.NativeEventDefers(Instantiator.kCloudedNativeEventDefer, sVnTeleArm || sCaArm, sCbNativeEv.Depth); }'],
  ['native defer: swap lowers depth in finally', 'CloudedVenues.cs', 'finally { sCbNativeEv.Leave(p); }\r\n            }'],
  ['native defer: World fallback only when 0x11 or 0x13 did not bind', 'CloudedVenues.cs', 'if (!w11 || !w13) NevBind(typeof(LotManager), "OnWorldEvent"'],
  ['native defer: SACS fallback only when EventQueue did not bind', 'CloudedVenues.cs', 'if (!NevBind(typeof(ScriptCore.EventQueue), "OnNativeEvent"'],
  ['native defer: extended counter from the core', 'CloudedVenues.cs', 'if (CloudedVenuesCore.ExtendedSrc(sCbNativeEv.Src)) PatchCounters()[kNevExtended]++;\r\n            if (sNevPaged'],
  ['native defer: CbPageIn defers before any flush', 'CloudedBorn.cs', 'if (nev && ((CbCount() > 0 && CbIndex(id) >= 0) || RcSlicing(id) || sSpiFlight == id) && NevDeferPageIn(id, why)) return false;'],
  ['native defer: SpiBeforeSync only outside the event', 'CloudedBorn.cs', 'bool nested = !nev && !SpiBeforeSync(id);'],
  ['lot race: a refused flush keeps the flight', 'CloudedSliced.cs', 'if (rc > 0) return false;\r\n            SpiFinishFlight(rc, why);'],
  ['lot race: no load inside a load', 'CloudedSliced.cs', 'if (sCbNow != 0) return false;'],
  ['lot race: the save guard sees a half lot', 'CloudedSaveGuard.cs', 'new ulong[] { sSpiFlight, sCbNow, sRcSlice == null ? 0 : sRcSlice.Id }'],
  ['lot race: a paused drop of another lot is not busy', 'PlayWait.cs', 'sRcSlice.Id == lotId || !RcPaused()'],
  ['native defer: RcSliceFlushLot defers', 'CloudedRecloud.cs', 'if (l != null && NevDefers()) { NevDeferFlush(l.LotId, why); return; }'],
  ['native defer: CbStep drains the held flushes first', 'CloudedBorn.cs', 'NevStep();'],
  ['venues: queued arrival runs cloudedarrive only while it holds', 'CloudedVenues.cs', 'try { if (CloudedVenuesCore.ArrivalHolds(s != null && !s.HasBeenDestroyed, s != null && s.LotCurrent == lot)) CaArrive(s, lot, "arrival"); } catch (Exception) { }'],
  ['venues: queued venue page-in keeps the H8 gate', 'CloudedVenues.cs', 'try { if (VnOn() && CbCount() > 0 && CbIndex(lot.LotId) >= 0) VnDest(lot, "arrival"); } catch (Exception) { }'],
  ['venues: CbStep drains H8 arrivals before cloudedarrive', 'CloudedBorn.cs', 'VnArrivalStep();   // docs/370 '],
  ['venues: cloudedborn read only without the lever', 'CloudedVenues.cs', 'bool on = VnOn(), hasActor = actor != null, cb = on || ShortcutOn("cloudedborn");'],
  ['venues: skip', 'CloudedVenues.cs', 'if (act == CloudedVenuesCore.kSkip) return false;'],
  ['venues: hhdest counted', 'CloudedVenues.cs', 'if (act == CloudedVenuesCore.kHhPageIn)'],
  ['venues: no lot / no born lot', 'CloudedVenues.cs', 'if (lot == null || CbCount() <= 0) return false;'],
  ['venues: route hook on born lots with the lever', 'CloudedVenues.cs', 'if (lot == null || !VnOn() || CbCount() <= 0 || CbIndex(lot.LotId) < 0) return;'],
  ['venues: arrival backstop', 'CloudedVenues.cs', 'if (lot != null && VnOn() && CbCount() > 0 && CbIndex(lot.LotId) >= 0)\r\n                    {\r\n                        // "-load"'],   // the released SetLotHook_v036 has the same condition
  ['venues: for-sale with the lever', 'CloudedVenues.cs', 'try { if (VnOn()) CbPageAll("venue for sale", false, null); } catch (Exception) { }'],
  ['venues: lever', 'CloudedVenues.cs', 'static bool VnOn() { return Instantiator.kCloudedVenues && ShortcutOn("cloudedborn"); }'],
  ['create: saw from the core, CbCount only past the bool', 'CloudedCreate.cs', 'int act = CloudedCreateCore.Saw(on, valid, on && valid ? CbCount() : 0, sCdOwn > 0, sCdPending.Count, kCdPendingMax);'],
  ['create: ignore', 'CloudedCreate.cs', 'if (act == CloudedCreateCore.kIgnore) return;'],
  ['create: own op remembered', 'CloudedCreate.cs', 'if (act == CloudedCreateCore.kOwn) { if (sCdSeen.Count < kCdPendingMax) sCdSeen[g] = true; else TkpSeenFull(); return; }'],
  ['create: drop counted', 'CloudedCreate.cs', 'if (act == CloudedCreateCore.kDrop) { sCdDropped++; CloudedCreateCore.DropNote(sCdDropLots, 0); return; }'],
  ['create: aged-out drop counted per lot', 'CloudedCreate.cs', 'CloudedCreateCore.DropNote(sCdDropLots, CdDropLot(o));'],
  ['create: drops logged per lot at the summary', 'CloudedCreate.cs', 'CbDiag(CloudedCreateCore.DropLine(kv.Key, kv.Value));'],
  ['create: vector look', 'CloudedCreate.cs', 'if (!CloudedCreateCore.VectorLook(baseline, prev, c)) continue;'],
  ['create: fresh', 'CloudedCreate.cs', 'if (CloudedCreateCore.Fresh(baseline, !baseline && was.ContainsKey(g.ObjectId), sCdSeen.ContainsKey(g.ObjectId))) fresh.Add(g);'],
  ['create: page one', 'CloudedCreate.cs', 'if (!CloudedCreateCore.PageOne(CdClouded(id), CbBackedOff(id), CdPlaceholders(id))) continue;'],
  ['create: placeholder facts', 'CloudedCreate.cs', 'CloudedCreateCore.Placeholders(CslDeferred(id), lot.Household != null, known, sCdForeign.ContainsKey(id),'],
  ['create: foreign maker noted', 'CloudedCreate.cs', 'if (CloudedCreateCore.Foreign(creator, path)) sCdForeign[lot] = true;'],
  ['create: placeholder count', 'CloudedCreate.cs', 'CloudedCore.WorldContentOnly(CloudedIc.LotCount(Lo(id), Hi(id)), CbEnsureObjects(lot).Count, CbPonds(lot).Count));'],
  ['create: verdict wait', 'CloudedCreate.cs', 'if (v == CloudedCore.kCdWait) { i++; continue; }'],
  ['create: hit', 'CloudedCreate.cs', 'if (v == CloudedCore.kCdHit) CdHit(id, o.GetType().Name, p.Creator, "managed", p.Id);'],
  ['create: verdict inputs', 'CloudedCreate.cs', 'int v = CloudedCore.CreateVerdict(alive, sCdSeen.ContainsKey(p.Id), inWorld, id, CdClouded(id), ++p.Age, kCdMaxAge);'],
  ['create: world lot is 0', 'CloudedCreate.cs', 'ulong id = lot != null && !lot.IsWorldLot ? lot.LotId : 0;'],
  ['create: placed state', 'CloudedCreate.cs', 'bool alive = o != null && !o.HasBeenDestroyed, inWorld = alive && o.InWorld;'],
  ['create: vector verdict', 'CloudedCreate.cs', 'int v = CloudedCore.VectorVerdict(baseline ? -1 : prev, c, fresh.Count, sims);'],
  ['create: vector hits', 'CloudedCreate.cs', 'if (v == 1) foreach (GameObject g in fresh) CdHit(id, g.GetType().Name, "unknown", "vector", g.ObjectId);'],
  ['create: native-only hit', 'CloudedCreate.cs', 'if (v == 2) CdHit(id, "native-only", "native", "native", ObjectGuid.InvalidObjectGuid);'],
  ['create: step off / no born lot', 'CloudedCreate.cs', 'if (CbCount() <= 0) { sCdPending.Clear(); sCdPage.Clear(); return; }'],
  ['create: an unplaced drop is counted', 'CloudedCreate.cs', 'if (v == CloudedCore.kCdDrop && alive && !inWorld) { sCdDropped++;'],
  ['create: the vector check once a second', 'CloudedCreate.cs', 'if (now >= sCdNextVec) { sCdNextVec = now + 1000000; CdVector(); }'],
  ['create: one detector page-in per frame', 'CloudedCreate.cs', 'if (CbPageIn(id, "clouded-create")) sCdPageIns++;\r\n                return true;'],
  ['create: born set has the id', 'CloudedCreate.cs', 'return id != 0 && sCdBorn.ContainsKey(id);'],
  ['m18 late: re-run only on a known non-household lot', 'CloudedSeasonMutations.cs', 'bool known = lot.Household == null && Household.ActiveHousehold != null;'],
  ['m18 late: re-run decision from the core', 'CloudedSeasonMutations.cs', 'if (!CloudedCore.LotTypeRerun(known, bad, p.Passes - 1)) { if (!known) sSmPend.RemoveAt(i); continue; }'],
  ['m18 late: the helper body, not the hook', 'CloudedSeasonMutations.cs', 'CbLotTypeHook.HelperOrig(lot, true, p.T, p.C, p.R);'],
];
const src: Record<string, string> = {};
for (const [name, file, line0] of PINS) {
  const s = src[file] ??= rd(file);
  const line = s.includes('\r\n') ? line0 : line0.replace(/\r\n/g, '\n');
  if (s.split(line).length !== 2) fail(`pin missing or not unique: ${name}`);
}
let shapeKilled = 0;
for (const [name, file, ok, [a, b]] of SHAPES) {
  const s = src[file] ??= rd(file);
  if (!ok(s)) { fail(`shape: ${name}`); continue; }
  if (!s.includes(a)) { fail(`shape mutation anchor missing: ${name}`); continue; }
  if (ok(s.replace(a, b))) fail(`shape check does not catch its mutation: ${name}`); else shapeKilled++;
}

if (process.argv.includes('--quick')) {
  if (bad) process.exit(1);
  console.log(`cloudinggates ok (shape ${SHAPES.length}, pins ${PINS.length})`);
  process.exit(0);
}

// ---- core mutations: [area, core file, name, exact text, replacement] ----
const MUTS: [string, string, string, string, string][] = [
  ['TP', 'CloudedTeleportGateCore.cs', 'far scope: player lifted', 'return farOn && !player && !sameLot;', 'return farOn && !sameLot;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'far scope: same lot', 'return farOn && !player && !sameLot;', 'return farOn && !player;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'trip take: npc only', 'return farOn && npc && unseen && !sameLot && st == kClouded;', 'return farOn && unseen && !sameLot && st == kClouded;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'trip take: seen never', 'return farOn && npc && unseen && !sameLot && st == kClouded;', 'return farOn && npc && !sameLot && st == kClouded;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'far state: unloading', 'return st == kClouded || st == kUnloading; }', 'return st == kClouded; }'],
  ['TP', 'CloudedTeleportGateCore.cs', 'far state: loading joins', 'return st == kClouded || st == kUnloading; }', 'return st != kLoaded; }'],
  ['TP', 'CloudedTeleportGateCore.cs', 'after hold: seen ignored', 'return st == kLoaded && was != st && !stillUnseen ? kGiveUp : st;', 'return st;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'state: unloading first', 'if (unloading) return kUnloading;', ''],
  ['TP', 'CloudedTeleportGateCore.cs', 'holds: unloading', 'return st == kLoading || st == kUnloading;', 'return st == kLoading;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'ceiling never', 'return waitedMs >= kHoldCeilingMs;', 'return false;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'ceiling off by one', 'return waitedMs >= kHoldCeilingMs;', 'return waitedMs > kHoldCeilingMs;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'ceiling short', 'kHoldCeilingMs = 60000;', 'kHoldCeilingMs = 5000;'],
  ['TP', 'CloudedTeleportGateCore.cs', 'placement: give-up places', 'return kRefuse;   // clouded with far off', 'return kPlace;   // clouded with far off'],
  ['TP', 'CloudedTeleportGateCore.cs', 'placement: far on without switch', 'if (st == kClouded && farOn) return kFarFirst;', 'if (st == kClouded) return kFarFirst;'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'clear: household reference ignored', 'return !inInventory && !hasParent && !inUse && !householdRef;', 'return !inInventory && !hasParent && !inUse;'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'clear: inventory ignored', 'return !inInventory && !hasParent && !inUse && !householdRef;', 'return !hasParent && !inUse && !householdRef;'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'clear: held ignored', 'return !inInventory && !hasParent && !inUse && !householdRef;', 'return !inInventory && !inUse && !householdRef;'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'clear: in use ignored', 'return !inInventory && !hasParent && !inUse && !householdRef;', 'return !inInventory && !hasParent && !householdRef;'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'class C exclusion off', 'return !Excluded(classChain) && !Any(classChain, kOneShotNot) && Any(classChain, kOneShot);', 'return !Any(classChain, kOneShotNot) && Any(classChain, kOneShot);'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'collected rock cleared', 'return !collected && rgmGuid != null', 'return rgmGuid != null'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'member: excluded clears', 'return excluded || !clearable; }', 'return !clearable; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'member: kept clears', 'return excluded || !clearable; }', 'return excluded; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'whole: no method clears', 'return allPass && hasClear; }', 'return allPass; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'whole: one kept member clears', 'return allPass && hasClear; }', 'return hasClear; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'soil: plant ignored', 'return !clearable || (hasPlant && !plantClearable); }', 'return !clearable; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'soil: no plant keeps', 'return !clearable || (hasPlant && !plantClearable); }', 'return !clearable || !plantClearable; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'pick: made-only always', 'return oneShot && (!madeOnly || madeThisSession); }', 'return oneShot; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'pick: not class B', 'return oneShot && (!madeOnly || madeThisSession); }', 'return !madeOnly || madeThisSession; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'one-shot: weeds parent keeps', 'return Clearable(inInventory, hasParent && !isWeeds, inUse, householdRef);', 'return Clearable(inInventory, hasParent, inUse, householdRef);'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'one-shot: household reference ignored', 'return Clearable(inInventory, hasParent && !isWeeds, inUse, householdRef);', 'return Clearable(inInventory, hasParent && !isWeeds, inUse, false);'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'one-shot: any parent clears', 'return Clearable(inInventory, hasParent && !isWeeds, inUse, householdRef);', 'return Clearable(inInventory, false, inUse, householdRef);'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'blocks: own op', 'return !ownOp && lot != 0 && clouded; }', 'return lot != 0 && clouded; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'blocks: world lot', 'return !ownOp && lot != 0 && clouded; }', 'return !ownOp && clouded; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'blocks: loaded lot', 'return !ownOp && lot != 0 && clouded; }', 'return !ownOp && lot != 0; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'step: no age cap', 'return !inWorld && !inInventory && age < maxAge; }', 'return !inWorld && !inInventory; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'step: cap off by one', 'return !inWorld && !inInventory && age < maxAge; }', 'return !inWorld && !inInventory && age <= maxAge; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'step: inventory waits', 'return !inWorld && !inInventory && age < maxAge; }', 'return !inWorld && age < maxAge; }'],
  ['SPAWN', 'CloudedSpawnGateCore.cs', 'step: placed waits', 'return !inWorld && !inInventory && age < maxAge; }', 'return !inInventory && age < maxAge; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'lever off: NPC actor pages in', 'return player ? kHhPageIn : kSkip;', 'return kHhPageIn;'],
  ['VEN', 'CloudedVenuesCore.cs', 'lever off: household skipped', 'return player ? kHhPageIn : kSkip;', 'return kSkip;'],
  ['VEN', 'CloudedVenuesCore.cs', 'lever off: no actor passes', 'if (!leverOn && (!hasActor || !cloudedBorn)) return kSkip;', 'if (!leverOn && !cloudedBorn) return kSkip;'],
  ['VEN', 'CloudedVenuesCore.cs', 'lever off: clouding off passes', 'if (!leverOn && (!hasActor || !cloudedBorn)) return kSkip;', 'if (!leverOn && !hasActor) return kSkip;'],
  ['VEN', 'CloudedVenuesCore.cs', 'not born passes', 'if (!bornHere || backedOff || sliceOwns) return kSkip;', 'if (backedOff || sliceOwns) return kSkip;'],
  ['VEN', 'CloudedVenuesCore.cs', 'backed off passes', 'if (!bornHere || backedOff || sliceOwns) return kSkip;', 'if (!bornHere || sliceOwns) return kSkip;'],
  ['VEN', 'CloudedVenuesCore.cs', 'sliced owner passes', 'if (!bornHere || backedOff || sliceOwns) return kSkip;', 'if (!bornHere || backedOff) return kSkip;'],
  ['VEN', 'CloudedVenuesCore.cs', 'lever on counted as household', 'if (leverOn) return kPageIn;', 'if (leverOn) return kHhPageIn;'],
  ['VEN', 'CloudedVenuesCore.cs', 'arrival: switch ignored', 'return switchOn && !harnessArm; }', 'return !harnessArm; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'arrival: harness deferred too', 'return switchOn && !harnessArm; }', 'return switchOn; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'arrival: never deferred', 'return switchOn && !harnessArm; }', 'return false; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'native defer: switch ignored', 'return switchOn && !harnessArm && depth > 0; }', 'return !harnessArm && depth > 0; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'native defer: harness deferred too', 'return switchOn && !harnessArm && depth > 0; }', 'return switchOn && depth > 0; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'native defer: outside the event deferred', 'return switchOn && !harnessArm && depth > 0; }', 'return switchOn && !harnessArm; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'native defer: never deferred', 'return switchOn && !harnessArm && depth > 0; }', 'return false; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'depth: no reset on exception', 'try { body(); } finally { Leave(); }', 'body(); Leave();'],
  ['VEN', 'CloudedVenuesCore.cs', 'depth: nesting flat', 'public void Enter() { mD++; }', 'public void Enter() { mD = 1; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'depth: Leave goes negative', 'if (mD > 0) mD--;', 'mD--;'],
  ['VEN', 'CloudedVenuesCore.cs', 'depth: Leave keeps depth', 'public void Leave() { if (mD > 0) mD--; }', 'public void Leave() { }'],
  ['VEN', 'CloudedVenuesCore.cs', 'src: Enter does not name the source', 'string p = mSrc; mSrc = src; mD++; return p; }', 'string p = mSrc; mD++; return p; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'src: Enter(src) does not raise depth', 'string p = mSrc; mSrc = src; mD++; return p; }', 'string p = mSrc; mSrc = src; return p; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'src: Leave(prev) keeps depth', 'public void Leave(string prev) { Leave(); mSrc', 'public void Leave(string prev) { mSrc'],
  ['VEN', 'CloudedVenuesCore.cs', 'src: Leave(prev) keeps the inner source', 'mSrc = mD > 0 ? prev : ""; }', '}'],
  ['VEN', 'CloudedVenuesCore.cs', 'src: Run(src) without finally', 'try { body(); } finally { Leave(p); } }', 'body(); Leave(p); }'],
  ['VEN', 'CloudedVenuesCore.cs', 'extended: counts 0x11', 'src != "world11" && src != "lmworld"; }', 'src != "lmworld"; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'extended: counts outside events', 'return src != null && src != "" && src', 'return src != null && src'],
  ['VEN', 'CloudedVenuesCore.cs', 'queued arrival: walked-on Sim arrives', 'return simLive && onLot; }', 'return simLive; }'],
  ['VEN', 'CloudedVenuesCore.cs', 'queued arrival: gone Sim arrives', 'return simLive && onLot; }', 'return onLot; }'],
  ['VEN', 'CloudedReentryCore.cs', 'destroy gate: switch ignored', 'return destroyGateOn ? d.Enter(kDestroySrc) : null; }', 'return d.Enter(kDestroySrc); }'],
  ['VEN', 'CloudedReentryCore.cs', 'destroy gate: never raised', 'return destroyGateOn ? d.Enter(kDestroySrc) : null; }', 'return null; }'],
  ['VEN', 'CloudedReentryCore.cs', 'destroy gate: source unnamed', 'return destroyGateOn ? d.Enter(kDestroySrc) : null; }', 'return destroyGateOn ? d.Enter("") : null; }'],
  ['VEN', 'CloudedReentryCore.cs', 'destroy leave: never leaves', '{ if (token != null) d.Leave(token); }', '{ }'],
  ['VEN', 'CloudedReentryCore.cs', 'destroy leave: off token leaves', '{ if (token != null) d.Leave(token); }', '{ d.Leave(token); }'],
  ['VEN', 'CloudedReentryCore.cs', 'our destroy: any source', 'return src == kDestroySrc; }', 'return src != null; }'],
  ['VEN', 'CloudedReentryCore.cs', 'our destroy: never', 'return src == kDestroySrc; }', 'return false; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep queue: switch ignored', 'return switchOn && placingLoad && returned && kept > 0; }', 'return placingLoad && returned && kept > 0; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep queue: any load', 'return switchOn && placingLoad && returned && kept > 0; }', 'return switchOn && returned && kept > 0; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep queue: before EA returned', 'return switchOn && placingLoad && returned && kept > 0; }', 'return switchOn && placingLoad && kept > 0; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep queue: nothing kept', 'return switchOn && placingLoad && returned && kept > 0; }', 'return switchOn && placingLoad && returned; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep hand: not live', 'return live && jobFree && !saving && nowUs >= dueUs; }', 'return jobFree && !saving && nowUs >= dueUs; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep hand: job busy overwritten', 'return live && jobFree && !saving && nowUs >= dueUs; }', 'return live && !saving && nowUs >= dueUs; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep hand: during a save', 'return live && jobFree && !saving && nowUs >= dueUs; }', 'return live && jobFree && nowUs >= dueUs; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep hand: retry gap ignored', 'return live && jobFree && !saving && nowUs >= dueUs; }', 'return live && jobFree && !saving; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep hand: due off by one', 'return live && jobFree && !saving && nowUs >= dueUs; }', 'return live && jobFree && !saving && nowUs > dueUs; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep after: no wait on our op', 'if (ours) return 3;\r\n', 'if (false) return 3;\r\n'],
  ['VEN', 'CloudedReentryCore.cs', 'ep after: lot state ignored', 'if (lotOut) return 0;', 'if (false) return 0;'],
  ['VEN', 'CloudedReentryCore.cs', 'ep after: lost answer loops', 'if (!answered) return lostOnce ? 1 : 2;', 'if (!answered) return 2;'],
  ['VEN', 'CloudedReentryCore.cs', 'ep after: lost answer dropped', 'if (!answered) return lostOnce ? 1 : 2;', 'if (!answered) return 1;'],
  ['VEN', 'CloudedReentryCore.cs', 'ep after: answer ignored', 'return answerAfter;\r\n', 'return 1;\r\n'],
  ['VEN', 'CloudedReentryCore.cs', 'ep save cut: any refusal re-handed', 'return ans != null && ans.EndsWith("frozen lot cancelled (save)") && cuts < kSaveCutMax; }', 'return ans != null && cuts < kSaveCutMax; }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep save cut: unbounded', 'return ans != null && ans.EndsWith("frozen lot cancelled (save)") && cuts < kSaveCutMax; }', 'return ans != null && ans.EndsWith("frozen lot cancelled (save)"); }'],
  ['VEN', 'CloudedReentryCore.cs', 'ep save cut: never', 'return ans != null && ans.EndsWith("frozen lot cancelled (save)") && cuts < kSaveCutMax; }', 'return false; }'],
  ['VEN', 'CloudedReentryCore.cs', 'page-in: busy begin final', 'return rc == -7 && flight != 0 && !inSet && !full ? kPageInBusy', 'return false ? kPageInBusy'],
  ['VEN', 'CloudedReentryCore.cs', 'page-in: any refusal retried', 'rc == -7 && flight != 0 &&', 'flight != 0 &&'],
  ['VEN', 'CloudedReentryCore.cs', 'page-in: retried with none in flight', '&& flight != 0 && !inSet', '&& !inSet'],
  ['VEN', 'CloudedReentryCore.cs', 'page-in: clouded lot retried', '&& !inSet && !full ?', '&& !full ?'],
  ['VEN', 'CloudedReentryCore.cs', 'page-in: full set retried', '&& !inSet && !full ?', '&& !inSet ?'],
  ['VEN', 'CloudedReentryCore.cs', 'page-in: no maximum', 'ans.EndsWith(kPageInBusy) && nowUs - t0Us < kPageInMaxMs * 1000L', 'ans.EndsWith(kPageInBusy)'],
  ['VEN', 'CloudedReentryCore.cs', 'page-in: held past the maximum', 'flight != 0 && nowUs - t0Us < kPageInMaxMs * 1000L', 'flight != 0'],
  ['VEN', 'CloudedReentryCore.cs', 'second pass: never steps back', 'return venueQueued && nowUs >= dueUs &&', 'return false &&'],
  ['VEN', 'CloudedReentryCore.cs', 'second pass: waits in the retry gap', 'venueQueued && nowUs >= dueUs &&', 'venueQueued &&'],
  ['VEN', 'CloudedReentryCore.cs', 'second pass: starves', '(sinceUs == 0 || nowUs - sinceUs < kYieldMaxUs)', 'true'],
  ['VEN', 'CloudedReentryCore.cs', 'give back: no maximum', 'return behind < left ? behind : left;', 'return behind;'],
  ['VEN', 'CloudedReentryCore.cs', 'job answers: old answer read after a new begin', '{ m.Remove(op); }', '{ }'],
  ['CREATE', 'CloudedCreateCore.cs', 'drop: overflow bucket', 'if (!d.ContainsKey(lot) && d.Count >= kDropLots) lot = kDropOther;', 'if (false) lot = kDropOther;'],
  ['CREATE', 'CloudedCreateCore.cs', 'drop: counted', 'd[lot] = n + 1;', 'd[lot] = 1;'],
  ['CREATE', 'CloudedCreateCore.cs', 'drop: line n', '" n=" + n;', '" n=1";'],
  ['CREATE', 'CloudedCreateCore.cs', 'saw: off queues', 'if (!on || !valid || bornCount <= 0) return kIgnore;', 'if (!valid || bornCount <= 0) return kIgnore;'],
  ['CREATE', 'CloudedCreateCore.cs', 'saw: invalid queues', 'if (!on || !valid || bornCount <= 0) return kIgnore;', 'if (!on || bornCount <= 0) return kIgnore;'],
  ['CREATE', 'CloudedCreateCore.cs', 'saw: no born lot queues', 'if (!on || !valid || bornCount <= 0) return kIgnore;', 'if (!on || !valid || bornCount < 0) return kIgnore;'],
  ['CREATE', 'CloudedCreateCore.cs', 'saw: own op reported', 'if (ownOp) return kOwn;', ''],
  ['CREATE', 'CloudedCreateCore.cs', 'saw: cap off by one', 'return pending >= max ? kDrop : kQueue;', 'return pending > max ? kDrop : kQueue;'],
  ['CREATE', 'CloudedCreateCore.cs', 'saw: no cap', 'return pending >= max ? kDrop : kQueue;', 'return kQueue;'],
  ['CREATE', 'CloudedCreateCore.cs', 'vector: equal counts listed', 'return baseline || (prev >= 0 && count > prev); }', 'return baseline || (prev >= 0 && count >= prev); }'],
  ['CREATE', 'CloudedCreateCore.cs', 'vector: no count listed', 'return baseline || (prev >= 0 && count > prev); }', 'return baseline || count > prev; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'vector: no baseline', 'return baseline || (prev >= 0 && count > prev); }', 'return prev >= 0 && count > prev; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'vector: rise from 0 missed', 'return baseline || (prev >= 0 && count > prev); }', 'return baseline || (prev > 0 && count > prev); }'],
  ['CREATE', 'CloudedCreateCore.cs', 'fresh: baseline', 'return !baseline && !wasListed && !seen; }', 'return !wasListed && !seen; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'fresh: listed', 'return !baseline && !wasListed && !seen; }', 'return !baseline && !seen; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'fresh: ours', 'return !baseline && !wasListed && !seen; }', 'return !baseline && !wasListed; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'page one: loaded lot', 'return clouded && !backedOff && !placeholders; }', 'return !backedOff && !placeholders; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'page one: placeholders page the lot in', 'return clouded && !backedOff && !placeholders; }', 'return clouded && !backedOff; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'placeholders: any clouded lot', 'return deferred && !hasHousehold && householdKnown && !foreign && worldContentOnly; }', 'return !hasHousehold && householdKnown && !foreign && worldContentOnly; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'placeholders: household lot', 'return deferred && !hasHousehold && householdKnown && !foreign && worldContentOnly; }', 'return deferred && householdKnown && !foreign && worldContentOnly; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'placeholders: unknown household', 'return deferred && !hasHousehold && householdKnown && !foreign && worldContentOnly; }', 'return deferred && !hasHousehold && !foreign && worldContentOnly; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'placeholders: foreign mailbox', 'return deferred && !hasHousehold && householdKnown && !foreign && worldContentOnly; }', 'return deferred && !hasHousehold && householdKnown && worldContentOnly; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'foreign: native hit', 'return path != "native" && creator != ', 'return creator != '],
  ['CREATE', 'CloudedCreateCore.cs', 'foreign: any creator', 'return path != "native" && creator != "Sims3.Gameplay.Core.Lot.EnsureLotObjects"; }', 'return path != "native"; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'foreign: nobody', 'return path != "native" && creator != "Sims3.Gameplay.Core.Lot.EnsureLotObjects"; }', 'return false; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'placeholders: another object', 'return deferred && !hasHousehold && householdKnown && !foreign && worldContentOnly; }', 'return deferred && !hasHousehold && householdKnown && !foreign; }'],
  ['CREATE', 'CloudedCreateCore.cs', 'page one: backed off', 'return clouded && !backedOff && !placeholders; }', 'return clouded && !placeholders; }'],
  ['SLICED', 'CloudedSlicedCore.cs', 'H1 player refused on loading', 'if (!player) return loading ? kActRefuse : kActRun;\r\n            return etaOn ? kActWait : kActRun;', 'if (!player || loading) return loading ? kActRefuse : kActRun;\r\n            return etaOn ? kActWait : kActRun;'],
  ['SLICED', 'CloudedSlicedCore.cs', 'H1 NPC refused always', 'if (!player) return loading ? kActRefuse : kActRun;\r\n            return etaOn ? kActWait : kActRun;', 'if (!player) return kActRefuse;\r\n            return etaOn ? kActWait : kActRun;'],
  ['SLICED', 'CloudedSlicedCore.cs', 'H1 player never waits', 'return etaOn ? kActWait : kActRun;', 'return kActRun;'],
  ['SLICED', 'CloudedSlicedCore.cs', 'H2 player refused on loading', 'if (!player) return loading ? kActRefuse : kActRun;\r\n            return etaOn && clouded', 'if (!player || loading) return loading ? kActRefuse : kActRun;\r\n            return etaOn && clouded'],
  ['SLICED', 'CloudedSlicedCore.cs', 'H2 queues a loaded lot', 'return etaOn && clouded ? kActWait : kActRun;', 'return etaOn ? kActWait : kActRun;'],
  ['SLICED', 'CloudedSlicedCore.cs', 'wait: no hard cap', 'if (waitedMs >= kHardCapMs) return 3;', ''],
  ['SLICED', 'CloudedSlicedCore.cs', 'wait: no 5 s cap', 'return waitedMs >= kEdgeCapMs ? 2 : 1;', 'return 1;'],
  ['SLICED', 'CloudedSlicedCore.cs', 'route wait: uncapped', 'return leftMs > etaMs && waitedMs < kEdgeCapMs; }', 'return leftMs > etaMs; }'],
  ['LOT', 'CloudedCore.cs', 'decide: household unknown lifted', 'if (f.HouseholdKnown != kYes) return f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact;\r\n            if (f.StoneLot == kYes) return kWeatherStoneLot;   // born: lifted by a keep row that keeps the stone (StoneKeptLift, docs/414)\r\n            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kSimsOn', 'if (f.StoneLot == kYes) return kWeatherStoneLot;   // born: lifted by a keep row that keeps the stone (StoneKeptLift, docs/414)\r\n            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kSimsOn'],
  ['LOT', 'CloudedCore.cs', 'decide: unknown fact = no', 'if (val[i] == kYes) return rule[i];\r\n                if (val[i] != kNo) return kUnknownFact;\r\n            }\r\n            if (f.ObjectsScanned != kYes || f.Objects < 0) return kUnknownFact;\r\n            if (f.PinnedObject', 'if (val[i] == kYes) return rule[i];\r\n            }\r\n            if (f.ObjectsScanned != kYes || f.Objects < 0) return kUnknownFact;\r\n            if (f.PinnedObject'],
  ['LOT', 'CloudedCore.cs', 'decide: near-household skipped', 'continue;  // vacant home: later', 'continue;  // vacant home: later\r\n                if (rule[i] == kHouseholdNear) continue;'],
  ['LOT', 'UnloadDesimCore.cs', 'de-sim lifts household home', 'return reason == CloudedCore.kSimsOn ||', 'return reason == CloudedCore.kHome || reason == CloudedCore.kHouseholdProperty || reason == CloudedCore.kHouseholdNear || reason == CloudedCore.kSimsOn ||'],
  ['LOT', 'CloudedCore.cs', 'decide: unknown resort lifted', 'f.Resort == kNo) continue;   // venue: page-in', 'f.Resort != kYes) continue;   // venue: page-in'],
  ['LOT', 'CloudedCore.cs', 're-cloud: selected-near dropped', 'f.HouseholdNear, f.SelectedNear', 'f.HouseholdNear, kNo'],
  ['LOT', 'CloudedCore.cs', 're-cloud: household unknown lifted', 'if (f.HouseholdKnown != kYes) return f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact;\r\n            if (f.StoneLot == kYes) return kWeatherStoneLot;   // re-cloud: refused unless a K3 keep op keeps the stone (RecloudStoneFact, docs/370 sec. 215.3)\r\n            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kOccupied', 'if (f.StoneLot == kYes) return kWeatherStoneLot;   // re-cloud: refused until the native re-cloud keep set exists (gap K3, docs/414 §3.5)\r\n            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kOccupied'],
  ['LOT', 'CloudedCore.cs', 're-cloud: unknown fact = no', '(D10): ClearArea clears the NPC Sims\r\n                if (val[i] == kYes) return rule[i];\r\n                if (val[i] != kNo) return kUnknownFact;', '(D10): ClearArea clears the NPC Sims\r\n                if (val[i] == kYes) return rule[i];'],
  ['LOT', 'CloudedCore.cs', 'vacant row: household unknown', 'f.DesimClear == kYes && f.HouseholdKnown == kYes && f.HouseholdHome == kNo', 'f.DesimClear == kYes && f.HouseholdHome == kNo'],
  ['LOT', 'CloudedCore.cs', 'vacant row: home', '&& f.HouseholdHome == kNo\r\n', '\r\n'],
  ['LOT', 'CloudedCore.cs', 'vacant row: property unknown', '&& f.HouseholdProperty == kNo && f.ActiveLot == kNo;', '&& f.HouseholdProperty != kYes && f.ActiveLot == kNo;'],
  ['LOT', 'CloudedCore.cs', 'vacant row: active lot', '&& f.HouseholdProperty == kNo && f.ActiveLot == kNo;', '&& f.HouseholdProperty == kNo;'],
  ['LOT', 'CloudedCore.cs', 'born page-in: unknown state', 'return !hasHousehold || (hhKnown && !isActiveHousehold && !isActiveLot);', 'return !hasHousehold || (!isActiveHousehold && !isActiveLot);'],
  ['LOT', 'CloudedCore.cs', 'born page-in: active household', 'return !hasHousehold || (hhKnown && !isActiveHousehold && !isActiveLot);', 'return !hasHousehold || (hhKnown && !isActiveLot);'],
  ['LOT', 'CloudedCore.cs', 'born page-in: active lot', 'return !hasHousehold || (hhKnown && !isActiveHousehold && !isActiveLot);', 'return !hasHousehold || (hhKnown && !isActiveHousehold);'],
  ['LOT', 'CloudedCore.cs', 'stone pin: born skip ignores the stone lot', 'if (f.StoneLot == kYes) return kWeatherStoneLot;   // born: lifted by a keep row that keeps the stone (StoneKeptLift, docs/414)\r\n            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kSimsOn', 'int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kSimsOn'],
  ['LOT', 'CloudedCore.cs', 'stone pin: re-cloud ignores the stone lot', 'if (f.StoneLot == kYes) return kWeatherStoneLot;   // re-cloud: refused unless a K3 keep op keeps the stone (RecloudStoneFact, docs/370 sec. 215.3)\r\n            int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kOccupied', 'int[] rule = { kActive, kHome, kHouseholdProperty, kHouseboat, kOccupied'],
  ['LOT', 'CloudedCore.cs', 'stone pin: pin lot needs a live stone', 'holdsLiveStone || (pinnedLot != 0 && lot == pinnedLot)', 'holdsLiveStone'],
  ['LOT', 'CloudedCore.cs', 'stone pin: lot 0 matches no pin', 'holdsLiveStone || (pinnedLot != 0 && lot == pinnedLot)', 'holdsLiveStone || lot == pinnedLot'],
  ['LOT', 'CloudedCore.cs', 'stone source: mark before sidecar', 'if (sidecarLot != 0) { src = kStoneSrcSidecar; return sidecarLot; }\r\n            if (markLot != 0) { src = kStoneSrcMark; return markLot; }', 'if (markLot != 0) { src = kStoneSrcMark; return markLot; }\r\n            if (sidecarLot != 0) { src = kStoneSrcSidecar; return sidecarLot; }'],
  ['LOT', 'CloudedCore.cs', 'stone keep: unbound binds a busy stone', 'for (int i = 0; i < idle.Length; i++) if (idle[i]) return i;', 'if (idle.Length > 0) return 0;'],
  ['LOT', 'CloudedCore.cs', 'stone drops: the kept one too', 'if (i != keep && madeByWorld[i] && idle[i] && lotScope[i] == kNo) r.Add(i);', 'if (madeByWorld[i] && idle[i] && lotScope[i] == kNo) r.Add(i);'],
  ['LOT', 'CloudedCore.cs', 'stone drops: busy stones', 'if (i != keep && madeByWorld[i] && idle[i] && lotScope[i] == kNo) r.Add(i);', 'if (i != keep && madeByWorld[i] && lotScope[i] == kNo) r.Add(i);'],
  ['LOT', 'CloudedCore.cs', 'stone drops: unknown scope', 'if (i != keep && madeByWorld[i] && idle[i] && lotScope[i] == kNo) r.Add(i);', 'if (i != keep && madeByWorld[i] && idle[i] && lotScope[i] != kYes) r.Add(i);'],
  ['LOT', 'CloudedCore.cs', 'stone drops: household lots', 'if (i != keep && madeByWorld[i] && idle[i] && lotScope[i] == kNo) r.Add(i);', 'if (i != keep && madeByWorld[i] && idle[i]) r.Add(i);'],
  ['LOT', 'CloudedCore.cs', 'stone drops: with no kept stone', 'if (keep < 0 || !keptProven || idle == null', 'if (!keptProven || idle == null'],
  ['LOT', 'CloudedCore.cs', 'stone keep: lift ignores the kinds', 'foreach (string k in kinds.Split(\'+\')) if (k == "weather stone") return kNo;', 'return kNo;'],
  ['LOT', 'CloudedCore.cs', 'stone keep: no row lifts', 'if (string.IsNullOrEmpty(kinds)) return stoneLot;', 'if (string.IsNullOrEmpty(kinds)) return kNo;'],
  ['LOT', 'CloudedCore.cs', 'stone keep: busy stone kept', 'return switchOn && isStone && calm && !hhExempt;', 'return switchOn && isStone && !hhExempt;'],
  ['LOT', 'CloudedCore.cs', 'stone keep: household lot kept', 'return switchOn && isStone && calm && !hhExempt;', 'return switchOn && isStone && calm;'],
  ['LOT', 'CloudedCore.cs', 'stone proven: the kept stone need not be the bound one', 'return boundAtStart && keptIsBound && savedPinLot != 0 && keptLot == savedPinLot;', 'return boundAtStart && savedPinLot != 0 && keptLot == savedPinLot;'],
  ['LOT', 'CloudedCore.cs', 'stone lift: one kept stone is enough', 'return live > 0 && inKept == live;', 'return live > 0 && inKept > 0;'],
  ['LOT', 'CloudedCore.cs', 'stone lift: no live stone lifts', 'return live > 0 && inKept == live;', 'return inKept == live;'],
  ['LOT', 'CloudedCore.cs', 'stone keep: ignores the switch', 'return switchOn && isStone && calm && !hhExempt;', 'return isStone && calm && !hhExempt;'],
  ['LOT', 'CloudedCore.cs', 'stone calm: fog ignored', 'return readyOrResting && fogEmitters == 0;', 'return readyOrResting;'],
  ['LOT', 'CloudedCore.cs', 'stone calm: unread fog calm', 'return readyOrResting && fogEmitters == 0;', 'return readyOrResting && fogEmitters <= 0;'],
  ['LOT', 'CloudedCore.cs', 'check: no ceiling (strands)', 'return passes >= kCheckMaxPasses || (passes >= 2 && visible >= native);', 'return passes >= 2 && visible >= native;'],
  ['LOT', 'CloudedCore.cs', 'replay check: no ceiling', 'return dataObjectsLeft <= 0 || passes >= kWbdMaxPasses;', 'return dataObjectsLeft <= 0;'],
  ['LOT', 'CloudedCore.cs', 'save drain: no ceiling', 'return !travel && pending > 0 && frames < kSaveDrainFrames;', 'return !travel && pending > 0;'],
  ['LOT', 'CloudedCore.cs', 'save drain: travel waits', 'return !travel && pending > 0 && frames < kSaveDrainFrames;', 'return pending > 0 && frames < kSaveDrainFrames;'],
  ['LOT', 'CloudedCore.cs', 'settle: no ceiling', '&& tries < kSettleMaxTries;', ';'],
  ['LOT', 'CloudedCore.cs', 'm18 late: household reruns', 'return knownNonHousehold && forbidden > 0 && passes >= 0', 'return forbidden > 0 && passes >= 0'],
  ['LOT', 'CloudedCore.cs', 'm18 late: reruns with nothing forbidden', 'return knownNonHousehold && forbidden > 0 && passes >= 0', 'return knownNonHousehold && passes >= 0'],
  ['LOT', 'CloudedCore.cs', 'm18 late: no ceiling', 'passes < kLotTypeLatePasses; }', 'true; }'],
  ...(hasCsl ? [
    ['CSL', 'CloudedCore.cs', 'hold: unknown proxy held', 'return scriptLogic && proxyBound == kNo; }', 'return scriptLogic && proxyBound != kYes; }'],
    ['CSL', 'CloudedCore.cs', 'hold: any object', 'return scriptLogic && proxyBound == kNo; }', 'return proxyBound == kNo; }'],
    ['CSL', 'CloudedCore.cs', 'defer: refusal ignored', 'return decide == kCloudable && owned == kNo', 'return owned == kNo'],
    ['CSL', 'CloudedCore.cs', 'defer: owner unknown listed', 'return decide == kCloudable && owned == kNo', 'return decide == kCloudable && owned != kYes'],
    ['CSL', 'CloudedCore.cs', 'defer: community unknown listed', '(community == kYes || (community == kNo && vacantHome))', '(community == kYes || vacantHome)'],
  ] as [string, string, string, string, string][] : []),
];
let killed = 0;
MUTS.forEach(([area, file, name, a0, b0], i) => {
  const text = readFileSync(join(SRC, file), 'latin1').replace(/^[ \t]*\/\/ mutant:.*\r?\n/gm, '');   // the marker lines of run-mutants.ts repeat the anchors
  const eol = (t: string) => text.includes('\r\n') ? t : t.replace(/\r\n/g, '\n');   // anchors are written CRLF (Windows checkout); LF trees too
  const a = eol(a0), b = eol(b0);
  if (isKilled(`${area} ${name}`, () => run(area, `m${i}`, [file, once(text, a, b)]))) { killed++; console.log(`killed mutation: ${area} ${name}`); } else bad++;
});
console.log(`cloudinggates mutations: killed ${killed}/${MUTS.length} core, ${shapeKilled}/${SHAPES.length} shape`);
if (bad) process.exit(1);
console.log('cloudinggates ok');
