// Offline self-check of the sliced page-in P1 / P3 (mods/ts3fixes/src/CloudedSliced*.cs, docs/384). Windows (.NET Framework csc).
//   node tools/selftest/cloudedsliced/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedsliced-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CloudedSlicedTest.cs'), join(SRC, 'CloudedSlicedCore.cs')], { stdio: 'inherit' });
const text = execFileSync(exe, [], { encoding: 'utf8' });
process.stdout.write(text.split('\n').filter((l) => !l.startsWith('LINE ')).join('\n'));
const lines = text.split(/\r?\n/).filter((l) => l.startsWith('LINE ')).map((l) => l.slice(5));

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const between = (s: string, a: string, b: string) => { const i = s.indexOf(a); return i < 0 ? '' : s.slice(i, s.indexOf(b, i + a.length)); };

// switches: default on, in the tuning XML, need cloudedborn live
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const xml = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const k of ['kCloudedSlicedPageIn', 'kCloudedPageInEta']) {
  if (!inst.includes(`[Tunable] public static bool ${k} = true;`)) fail(`${k} must exist, default on`);
  if (!xml.includes(`<${k} value="True" />`)) fail(`${k} missing from TUNING_XML`);
}
if (!inst.includes('[Tunable] public static float kCloudedSliceBudgetMs = 0f;') || !xml.includes('<kCloudedSliceBudgetMs value="0" />')) fail('kCloudedSliceBudgetMs must default 0');
const sl = src('CloudedSliced.cs'), born = src('CloudedBorn.cs');
if (!sl.includes('static bool SpiOn() { return Instantiator.kCloudedSlicedPageIn && ShortcutOn("cloudedborn") && CbLive(); }')) fail('SpiOn: switch + cloudedborn + CbLive');
if (!sl.includes('static bool SpiEtaOn() { return Instantiator.kCloudedPageInEta && SpiOn(); }')) fail('SpiEtaOn needs SpiOn');
// P2 icall only past ic version 5 (3 = M0 PageInCost, 4 = TreeMerge): an unregistered icall jumps to 0 (docs/370 §113)
if (!born.includes('Fixes.CbLive() && CloudedNative.Version() < 5 ? CloudedNative.PageIn(lo, hi) : Fixes.CbLive() ? CloudedNative.PageInSlice(lo, hi, budgetUs) : -40'))  // docs/384 §14.3: shape the §113 stub guard reads fail('PageInSlice must be gated on ic version 5 with the single-call fallback');
if ((born.match(/CloudedNative\.PageInSlice\(/g) ?? []).length !== 1 || (sl.split('\n').filter((l) => !l.trim().startsWith('//')).join('\n').match(/CloudedNative\./g) ?? []).length !== 0) fail('only CloudedIc.PageInSlice calls the icall');
// P1 freeze wiring
if (!src('CloudedHousehold.cs').includes('RcSlicing(id) || SpiLoading(id); }')) fail('HpClouded must answer yes for a Loading lot');
if (!between(born, 'static void CbFinish(CbCheck k, Lot lot)', 'if (lot != null)').includes('SpiActivate(id, "check");')) fail('CbFinish must activate the lot first');
const pin = between(born, 'static bool CbPageIn(ulong id, string why)', 'static void CbWbdNote(');
if (!pin.startsWith('static bool CbPageIn(ulong id, string why)\n        {') || pin.indexOf('SpiBeforeSync(id);') < 0 || pin.indexOf('SpiBeforeSync(id);') > pin.indexOf('CloudedIc.PageIn(')) fail('CbPageIn: the flight finishes before any native call');
if (!pin.includes('if (spi) rc = spiRc;') || !pin.includes('if (!spi && sCbChecks.TrueForAll(c => c.Replayed)) CbWbdNote(')) fail('CbPageIn: a sliced rc replaces the native call, its data-object note was taken at the start');
// docs/412 §3.2.2: the barrier's settle pass flushes every loading lot (sliced page-ins) first, before the page-ins and the check drain
if (!between(src('CloudedSaveBarrier.cs'), 'static bool SbPass(', 'CslPageInDeferred(').includes('SpiFlushAll(travel ? "travel" : "save")')) fail('save / travel flush every loading lot first');
if (!between(born, 'static void CbStep(double tickMs)', 'ScStep();').includes('SpiModeGate();')) fail('CbStep: mode gate first');
const step = between(born, 'static void CbStep(double tickMs)', 'class CbTask');
// §13.2 paused page-in: a player pause slices (idle budget); the lot stays hidden until the first unpaused frame
if (!step.includes('if (SpiAny() && (!spiPaused || SpiPlayerPaused()) && SpiStep(tickMs, spiPaused)) return;')) fail('CbStep: slicing unpaused or in a player pause only');
// docs/370 §154 floor-sliced fill: P1 off, only floor lots enter the pipeline; never frozen; a lot that cannot slice stays whole
if (!sl.includes('static bool SpiAny() { return SpiOn() || sSpiFlight != 0 || sSpiQueue.Count != 0; }')) fail('SpiAny: P1 on or a floor lot in the pipeline');
if (!sl.includes('CloudedIc.PageInSliced(4) == 1')) fail('floor slicing needs native slicing live (PageInSliced(4))');
if (!sl.includes('if (why == null && SpiOn()) SpiFreeze(id, pre, f); else SpiLogUnfrozen(id, f, why ?? "floor");')) fail('a floor lot with P1 off is never frozen');
const fs = between(sl, 'static void SpiFloorStart(', 'static string SpiFloorNo(');
if (!fs.includes('if (no != null) { SpiFloorWhole(id, step, no); CbPageIn(id, why); return; }')) fail('floor start: whole + floor-whole line when it cannot slice');
if (!step.includes('SpiFloorStart(best, "fill", "fill", tickMs, bestD); return; }') || !src('CloudedPageInSeam.cs').includes('SpiFloorStart(best.Id, best.Reason, "preload", tickMs, 0); return true; }')) fail('fill and P4 seam floor starts go through SpiFloorStart');
if (!between(sl, 'static bool SpiStep(double tickMs, bool paused)', 'static bool SpiStart(').includes('if (!paused && w.Floor != null && w.Preload) b = CloudedCore.FloorSliceMs(b);')) fail('a floor lot slices at any tick time');
const pp = between(sl, 'static bool SpiPlayerPaused()', 'static bool SpiPark(');
for (const t of ['SpiPaused()', '!Sims3.Gameplay.Gameflow.GameSpeedLocked', 'GameStates.IsLiveState', '!GameStates.IsTravelling', '!sSaveBarrier'])
  if (!pp.includes(t)) fail('player pause must test ' + t + ' (Build/Buy, CAS, menus, save lock the speed)');
const park = between(sl, 'static bool SpiPark(CbCheck k)', 'static void SpiRevealAtUnpause()');
if (!park.includes('if (sSaveBarrier || !SpiPaused() || !sSpiLoading.TryGetValue(k.Id, out f)) return false;') || !park.includes('PatchCounters()[6064]++;')) fail('park: only a Loading lot, only in a pause, never in a save drain; counter 6064');
const rv = between(sl, 'static void SpiRevealAtUnpause()', 'static bool SpiPipeline(');
if (!rv.includes('if (SpiPaused()) return;') || !rv.includes('PatchCounters()[6065] += parked.Count;') || !rv.includes('CloudedSlicedCore.RevealAppendOrder(keys)')) fail('reveal: unpaused only, counter 6065, household-first order');
if (!between(step, 'PcFrame(tickMs);', 'long mt0').includes('SpiRevealAtUnpause();')) fail('CbStep: reveal before the checks run');
const rc = between(born, 'static void CbRunChecks()', 'static void CbHomeInventories(');
if (!/CbCheck k = sCbChecks\[i\];\s+if \(k\.Parked\) continue;/.test(rc)) fail('CbRunChecks: a parked check is skipped');
const pkAt = rc.indexOf('if (SpiPark(k)) continue;'), rmAt = rc.indexOf('sCbChecks.RemoveAt(i);');
if (pkAt < 0 || pkAt > rmAt) fail('CbRunChecks: park before the check is removed and CbFinish runs');
const act = between(sl, 'static void SpiActivate(ulong id, string path)', 'static void SpiFlushAll(');
if (!act.includes('if (pk != null) pk.Parked = false;') || !act.includes('if (path == "check") path = f.PausedLoad ? "unpause" : (f.Path ?? "check");')) fail('activate: a flush / sync / cap ends the park; reveal path=unpause, a normal end names single / sliced');
if (!between(sl, 'static bool SpiStep(double tickMs, bool paused)', 'static bool SpiStart(').includes('(paused && HbUnitBorn(q.Id) > 0) ? int.MaxValue')) fail('paused: a unit (never frozen) waits for unpause');
if (!between(born, 'static void CbFirst(Lot lot, string why)', 'static void CbScan()').includes('SpiActivate(lot.LotId, "sync");')) fail('CbFirst: a sync reader sees the lot whole');
if (!sl.includes('if (!Sims3.SimIFace.Objects.IsValid(g) || GameObject.GetObject<Sim>(g) != null) continue;   // never a Sim')) fail('freeze: never a Sim');
if (!sl.includes('if (v == 0 || (pre != null && pre.ContainsKey(v))) continue;')) fail('freeze: only the page-in\'s new objects');
// household: never refused (IsPlayerSim: selected + unknown scope = player, not lifted by HouseholdToo)
const q = between(sl, 'static bool SpiQueueHook(', 'static bool SpiOwnsDest(');
if (!q.includes('bool p = IsPlayerSim(a);') || !q.includes('CloudedSlicedCore.QueueAct(p, SpiLoading(id), SpiEtaOn(), p && CbIndex(id) >= 0);') || !q.includes('if (act == CloudedSlicedCore.kActRefuse) { PatchCounters()[6024]++;')) fail('queue refusal: NPCs only, Loading lots only (QueueAct, tools/selftest/cloudinggates)');
const r = between(sl, 'static bool SpiRunHook(', 'static void SpiRouteHook(');
if (!r.includes('CloudedSlicedCore.RunAct(IsPlayerSim(a), SpiLoading(lot.LotId), SpiEtaOn());') || !r.includes('if (act == CloudedSlicedCore.kActRefuse) { PatchCounters()[6024]++;') || !r.includes('if (act == CloudedSlicedCore.kActWait) SpiWaitLoaded(a, lot.LotId, "run", -1);')) fail('run: NPC refused on a Loading lot, household waits');
if (!between(sl, 'static void SpiRouteHook(', 'static void SpiWaitLoaded(').includes('!IsPlayerSim(s)) return;')) fail('route hook: household only');
const w = between(sl, 'static void SpiWaitLoaded(', 'public static string SlicedPageInCheck(');
if (w.includes('Cancel(') || w.includes('SetPosition') || w.includes('Teleport') || w.includes('return false')) fail('the edge wait never cancels, moves or refuses the Sim');
if (!w.includes('SpiActivate(id, "ceiling"); break;') || !w.includes('if (st == 3) { SpiBeforeSync(id); SpiActivate(id, "hard-cap"); break; }')) fail('edge wait: past the cap the Sim goes on (never stranded)');
const vn = src('CloudedVenues.cs');
if (!vn.includes('if (SpiQueueHook(entry, vl)) return false;') || !vn.includes('if (!SpiRunHook(ii, vl)) return false;') || !vn.includes('born && SpiOwnsDest(lot), ')) fail('venue hooks: queue / run / dest wiring');
if (!between(src('BlockedUse.cs'), 'public bool RouteHook(Route r)', 'public bool RouteOrig(').includes('SpiRouteHook(OwnerSim, r);')) fail('DoRoute hook: SpiRouteHook before the walk');
if (!between(src('CloudedRecloud.cs'), 'static string RcOut(ulong id)', 'RcStage("census').includes('SpiRecloudRefusal(id)')) fail('RcOut: sliced refusal');
// P4 interface (docs/384 §12.2)
for (const sig of ['public static void SpiRequest(ulong id, int prio, double etaMs, float distM, string why)', 'public static bool SpiCancel(ulong id)', 'public static int SpiState(ulong id)', 'public static long SpiLoadedAtUs(ulong id)'])
  if (!sl.includes(sig)) fail('interface: ' + sig);

// stale queued entry (docs/370, 1208t hbdock): the readers go through SpiPipeline, whole page-ins cancel, the purge runs before CbStep's early return
if (!sl.includes('static bool SpiPipeline(ulong id) { return CloudedSlicedCore.Pipeline(sSpiLoading.ContainsKey(id), sSpiFlight == id, sSpiQueue, sSpiWantId, id, sSpiCloudedNow); }')) fail('SpiPipeline: queued entries count only while their row is clouded');
if (!sl.includes('public static bool SpiCancel(ulong id) { return CloudedSlicedCore.Cancel(sSpiQueue, sSpiWantId, id) > 0; }')) fail('SpiCancel: queued entries only');
if (!/SpiOwnsDest\(Lot lot\) \{ return lot != null && SpiEtaOn\(\) && SpiPipeline\(lot\.LotId\); \}/.test(sl) || !between(sl, 'static bool SpiRunHook(', 'static void SpiRouteHook(').includes('!SpiPipeline(lot.LotId)')) fail('SpiOwnsDest and SpiRunHook read SpiPipeline (stale entries ignored through it)');
if (/sSpiQueue\.Exists\(/.test(sl.split('\n').filter((l) => !l.trim().startsWith('//')).join('\n'))) fail('no reader may test the raw queue (stale entries): use SpiPipeline / Queued');
if (!pin.includes('if (CbCount() <= 0 || CbIndex(id) < 0) { sCbAfterFlush.Done(id); SpiCancel(id); return true; }')) fail('CbPageIn: an already-whole lot cancels its queued entry');
if (!/sCbChecks\.Add\(k\);\s+RtIn\(id, why\);[^\n]*\n\s+try \{ FailMemoPageIn\(id\); \} catch \(Exception x\) \{[^\n{}]*\}[^\n]*\n\s+SpiCancel\(id\);[^\n]*\n\s+return true;/.test(pin)) fail('CbPageIn success branch: SpiCancel(id) (unit partner, sync, every whole page-in)');
{
  const hb = src('CloudedHouseboats.cs');
  if (!between(hb, 'static bool HbPageUnit(', 'static void HbSplitCheck()').includes('CbPageIn(ids[i], why')) fail('HbPageUnit pages every member through CbPageIn (the cancel point)');
  const early = born.indexOf('static void CbStep(double tickMs)'), sp = born.indexOf('SpiPurgeStale();', early), ret = born.indexOf('if (n <= 0 || sSaveBarrier) return;', early);
  if (sp < 0 || sp > ret) fail('CbStep: SpiPurgeStale before the early return');
  if (!between(sl, 'static bool SpiStep(double tickMs, bool paused)', 'static bool SpiStart(').includes('SpiPurgeStale();')) fail('SpiStep purges stale entries');
}
{
  // mutants of the pure half: each must turn cloudedsliced-test red
  const coreSrc = src('CloudedSlicedCore.cs');
  const mutants: [string, string, string][] = [
    ['stale entry counts', 'return clouded(id);', 'return true;'],
    ['loading ignored', 'if (loading || flight) return true;', 'if (flight) return true;'],
    ['flight ignored', 'if (loading || flight) return true;', 'if (loading) return true;'],
    ['cancel drops every entry', 'if (idOf(q[i]) == id) { q.RemoveAt(i); n++; }', '{ q.RemoveAt(i); n++; }'],
    ['cancel misses', 'if (idOf(q[i]) == id) { q.RemoveAt(i); n++; }', 'if (idOf(q[i]) == id) { n++; }'],
    ['purge keeps stale', 'if (!live(idOf(q[i]))) { q.RemoveAt(i); n++; }', 'if (false) { q.RemoveAt(i); n++; }'],
    ['purge drops live', 'if (!live(idOf(q[i]))) { q.RemoveAt(i); n++; }', 'if (live(idOf(q[i]))) { q.RemoveAt(i); n++; }'],
  ];
  let killed = 0;
  for (const [name, from, to] of mutants) {
    if (!coreSrc.includes(from)) { fail('mutant anchor missing: ' + name); continue; }
    const mf = join(out, 'CloudedSlicedCore.mutant.cs'), me = join(out, 'cloudedsliced-mutant.exe');
    writeFileSync(mf, coreSrc.replace(from, to));
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, join(import.meta.dirname, 'CloudedSlicedTest.cs'), mf], { stdio: 'ignore' });
    try { execFileSync(me, [], { stdio: 'ignore' }); fail('mutant survived: ' + name); } catch { killed++; }
  }
  console.log(`cloudedsliced stale-queue mutants killed ${killed}/${mutants.length}`);
}

// queue regexes match the lines the code writes
const reAct = /^sliced-pagein: activated lot=0x[0-9A-F]{16} ticks=[0-9]+ max-tick-ms=[0-9.]+ hidden=[1-9][0-9]* restored=[0-9]+ total-ms=[0-9]+ path=(single|sliced)$/;
const reCeilAct = /^sliced-pagein: activated lot=0x[0-9A-F]{16} .* path=ceiling$/;
const reWait = /^sliced-pagein: hh-wait lot=0x[0-9A-F]{16} ms=[0-9]+ why=run$/;
const reCeil = /^sliced-pagein: hh-ceiling lot=0x[0-9A-F]{16} left-ms=[0-9]+$/;
const rePaused = /^clouded-sliced: paused-load lot=0x[0-9A-F]{16} ms=[0-9]+$/;
const reReveal = /^clouded-sliced: reveal-at-unpause n=[1-9][0-9]*$/;
const reUnpAct = /^sliced-pagein: activated lot=0x[0-9A-F]{16} ticks=[0-9]+ max-tick-ms=[0-9.]+ hidden=[1-9][0-9]* restored=[1-9][0-9]* total-ms=[0-9]+ path=unpause$/;
const reQuitCancel = /^sliced-pagein: quit-cancel lot=0x[0-9A-F]{16} loading=[0-9]+ queued=[0-9]+ \(no flush at quit\)$/;
const cases: [RegExp, string, boolean][] = [
  [reQuitCancel, lines[8], true], [reQuitCancel, lines[7], false],
  [reAct, lines[0], true], [reAct, lines[1], false], [reCeilAct, lines[1], true], [reCeilAct, lines[0], false],
  [rePaused, lines[5], true], [rePaused, lines[6], false], [reReveal, lines[6], true], [reReveal, 'clouded-sliced: reveal-at-unpause n=0', false],
  [reUnpAct, lines[7], true], [reUnpAct, lines[0], false],
  [reWait, lines[2], true], [reCeil, lines[3], true], [reCeil, lines[2], false],
  [reAct, 'sliced-pagein: activated lot=0x7D6F001A00D62480 ticks=1 max-tick-ms=612.4 hidden=0 restored=0 total-ms=1840 path=single', false],
];
for (const [re, l, want] of cases) if (re.test(l) !== want) fail(`regex ${re} on "${l}" should be ${want}`);
const qf = join(ROOT, 'tools', 'harness', 'queues', 'clouded-sliced-pagein-1207.json');
if (!existsSync(qf)) fail('queue clouded-sliced-pagein-1207 missing');
else {
  const jobs = JSON.parse(readFileSync(qf, 'utf8')).jobs as { id: string; logRequire?: Record<string, number> }[];
  for (const j of jobs) for (const k of Object.keys(j.logRequire ?? {}).filter((k) => /sliced-pagein: (activated|hh-wait|hh-ceiling|p2 missing)|clouded-sliced: (paused-load|reveal-at-unpause)/.test(k))) {
    const re = new RegExp(k.replace(/^\^ts3fixes: /, '^'));
    if (!lines.some((l) => re.test(l))) fail(`queue ${j.id}: ${k} matches no line the code writes`);
  }
}
if (bad) process.exit(1);
console.log('cloudedsliced wiring ok');
