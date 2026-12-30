// Offline self-check of the frozen re-cloud page-out S1 (mods/ts3fixes/src/CloudedFrozenPageOut*.cs, docs/399). Windows (.NET Framework csc).
//   node tools/selftest/frozenpageout/run.ts [--mutate] [--coverage]
// Always: compile + run the pure core (FrozenTest.cs), wiring pins, queue-regex cases. --mutate: every core / wiring mutant must be caught.
// --coverage: statement coverage of the core (every statement line instrumented, hit counts printed).
import { execFileSync, CSC } from '../csc-shim.ts';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'frozenpageout');
mkdirSync(out, { recursive: true });
const MUTATE = process.argv.includes('--mutate'), COVER = process.argv.includes('--coverage');
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedFrozenPageOutCore.cs');

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };

// compile + run the core with the test; returns exit code 0 = pass
function runCore(coreSrc: string, tag: string, quiet: boolean): { ok: boolean; text: string } {
  const cf = join(out, `core-${tag}.cs`), exe = join(out, `test-${tag}.exe`);
  writeFileSync(cf, coreSrc);
  try {
    execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FrozenTest.cs'), cf], { stdio: quiet ? 'pipe' : 'inherit' });
  } catch { return { ok: false, text: 'compile failed' }; }
  try { return { ok: true, text: execFileSync(exe, [], { encoding: 'utf8' }) }; }
  catch (e) { return { ok: false, text: String((e as { stdout?: string }).stdout ?? e) }; }
}

const base = runCore(core, 'base', false);
process.stdout.write(base.text.split('\n').filter((l) => !l.startsWith('LINE ')).join('\n'));
if (!base.ok) { fail('core test failed'); }
const lines = base.text.split(/\r?\n/).filter((l) => l.startsWith('LINE ')).map((l) => l.slice(5));

// ---- the queue regexes match the lines the code writes ----
const reCheck = /^recloud: frozen-check lot=0x[0-9A-F]{16} census=(\d+) dropped=\1 ok$/;
const reEnd = /^recloud: frozen (cancel|done) lot=0x[0-9A-F]{16} step=[\w-]+ ms=\d+(\.\d)? max-slice-ms=\d+(\.\d)?( why=[\w-]+)?$/;
const reMaxSlice = /max-slice-ms=(\d|1[0-5])\.\d( |$)/;
const rePath = /^recloud: frozen path=(clean|dirty) lot=0x[0-9A-F]{16}$/;
const reFail = /FAIL frozen-check/;
const reGame = /^recloud: FAIL frozen-check\+? lot=0x[0-9A-F]{16}( census=\d+ dropped=\d+)? game-destroyed\+?=\[[0-9A-F]{16}(,[0-9A-F]{16})*\]$/;
const reArrive = /^recloud: farrive who=(npc|household) phase=(F|D) lot=0x[0-9A-F]{16} queued=[01] gate=[\w -]+$/;
const reArriveF = /^recloud: farrive who=household phase=F lot=0x[0-9A-F]{16} queued=1 gate=/;
const cases: [RegExp, string, boolean][] = [
  [reCheck, lines[0], true], [reCheck, lines[1], false], [reCheck, 'recloud: frozen-check lot=0x7D6F001A00D62480 census=5 dropped=4 ok', false],
  [reCheck, 'recloud: frozen-check lot=0x7D6F001A00D62480 census=5 dropped=5', false],
  [reFail, lines[1], true], [reFail, lines[0], false],
  [reEnd, lines[4], true], [reEnd, lines[5], true], [reEnd, 'recloud: frozen done lot=0x7D6F001A00D62480 step=drop ms=1', false], [reEnd, lines[0], false],
  [reMaxSlice, lines[4], true], [reMaxSlice, 'recloud: frozen done lot=0x7D6F001A00D62480 step=drop ms=1.0 max-slice-ms=16.0', false], [reMaxSlice, 'max-slice-ms=9.9', true], [reMaxSlice, 'max-slice-ms=19.0', false],
  [reGame, lines[lines.length - 3], true], [reGame, lines[1], false], [reGame, "recloud: FAIL frozen-check lot=0x7D6F001A00D62480 census=5 dropped=5 game-destroyed=[]", false], [reGame, "recloud: FAIL frozen-check lot=0x7D6F001A00D62480 census=5 dropped=5 game-destroyed=[0000000000000101] x", false],
  [reArrive, lines[lines.length - 1], true], [reArrive, "recloud: farrive who=sim phase=F lot=0x7D6F001A00D62480 queued=1 gate=x", false], [reArrive, "recloud: farrive who=npc phase=E lot=0x7D6F001A00D62480 queued=1 gate=x", false],
  [reArriveF, lines[lines.length - 1], true], [reArriveF, "recloud: farrive who=household phase=D lot=0x7D6F001A00D62480 queued=1 gate=x", false], [reArriveF, "recloud: farrive who=npc phase=F lot=0x7D6F001A00D62480 queued=1 gate=x", false],
  [rePath, lines[6], true], [rePath, 'recloud: frozen path=wet lot=0x7D6F001A00D62480', false],
];
for (const [re, l, want] of cases) if (re.test(l) !== want) fail(`regex ${re} on "${l}" should be ${want}`);
const qf = join(ROOT, 'tools', 'harness', 'queues', 'archive', 'clouded-frozen-pageout-s4-1210.json');
if (!existsSync(qf)) fail('queue clouded-frozen-pageout-s4-1210 missing');
else {
  const q = JSON.parse(readFileSync(qf, 'utf8'));
  const emitted = [...lines, 'recloud: frozen refuse lot=0x7D6F001A00D62480 queue'];
  for (const j of q.jobs as { id: string; logRequire?: Record<string, number>; logForbid?: Record<string, number> }[]) {
    if (!(j.logRequire ?? {})['^ts3fixes: settings on: (.*, )?kCloudedFrozenPageOut(, |$)']) fail(`queue ${j.id}: settings read-back of kCloudedFrozenPageOut missing`);
    if (j.logForbid?.['FAIL frozen-check'] !== 0) fail(`queue ${j.id}: FAIL frozen-check must be forbidden`);
    for (const k of Object.keys(j.logRequire ?? {}).filter((k) => /frozen|farrive/.test(k) && !/settings on/.test(k))) {
      const re = new RegExp(k.replace(/^\^ts3fixes: /, '^'));
      if (!emitted.some((l) => re.test(l))) fail(`queue ${j.id}: ${k} matches no line the code writes`);
    }
  }
}

// ---- wiring pins (source shape) ----
const SRCS = ['CloudedArrive.cs', 'CloudedTeleportGate.cs', 'CloudedFrozenPageOut.cs', 'CloudedRecloud.cs', 'CloudedVenues.cs', 'FarHold.cs', 'Instantiator.cs', 'FarObj.cs', 'CloudedSpawnGate.cs', 'CloudedBorn.cs', 'DeadRefsPerLot.cs', 'Fixes.cs', 'PlayerSims.cs', 'SpawnerMapTag79.cs', 'CloudedVenueGate.cs'];
function pins(s: Record<string, string>, xml: string): string[] {
  const f: string[] = [];
  const need = (ok: boolean, m: string) => { if (!ok) f.push(m); };
  const fp = s['CloudedFrozenPageOut.cs'], rc = s['CloudedRecloud.cs'], vn = s['CloudedVenues.cs'], fh = s['FarHold.cs'], inst = s['Instantiator.cs'];
  // switch: default on, in the tuning XML, needs kCloudedRecloud's switch
  need(inst.includes('[Tunable] public static bool kCloudedFrozenPageOut = true;'), 'switch must default on');
  need(xml.includes('<kCloudedFrozenPageOut value="True" />'), 'switch missing from TUNING_XML (True)');
  need(fp.includes('static bool FpoOn() { return Instantiator.kCloudedFrozenPageOut && RecloudOn(); }'), 'FpoOn: switch + RecloudOn');
  // Hook A: the frozen lot's manager is read before the farhold switch gate
  const hk = fh.indexOf('if (sFpoId != 0 && FpoSkip(this)) return;'), gate = fh.indexOf('if (FarHoldCore.Lots != 0 && (sFhOn || sFhShadow) && FhSkip(this)) return;');
  need(hk > 0 && gate > hk, 'Hook A: FpoSkip before the farhold switch gate');
  need(/static bool FpoSkip\(object am\)[\s\S]*?FrozenPageOutCore\.SkipManager\(true, true, FarLotExempt\(LotManager\.GetLot\(id\)\)\)/.test(fp), 'FpoSkip re-reads the household exemption on every call');
  // the Vn hooks refuse an NPC before the flush
  const ru = vn.indexOf('FpoGate(vl, ii.InstanceActor as Sim, ii, true)'), ruF = vn.indexOf('RcSliceFlushLot(vl, "run")');
  // R12: the insert refusal is the venue gate's (VgInsert: frozen read as FpoGate did, counters kFpo+6/7 kept; tools/selftest/venuegate)
  const qu = vn.indexOf('VgInsert(entry, vl)'), quF = vn.indexOf('RcSliceFlushLot(vl, "queue")');
  need(ru > 0 && ru < ruF && vn.slice(ru, ruF).includes('return false;'), 'VnRunGate.RunHook (fallback) refuses before the flush');
  need(qu > 0 && qu < quF && vn.slice(qu, quF).includes('return false;'), 'VnQueue.InsertHook refuses before the flush');
  const vg = s['CloudedVenueGate.cs'];
  need(vg.includes('f.Frozen = forced == 1 || FpoOn() && FpoFrozen(vl.LotId);') && vg.includes('if (why == VenueGateCore.kWhyFrozen) c[kFpo + (stage == VenueGateCore.kStageTest ? 7 : 6)]++;') && vg.includes('f.Linked = !f.Player && HhLinkedNpc(a, ii);'), 'venue gate: frozen lot, FpoGate counters, linked NPC = household');
  need(/static bool FpoGate\(Lot vl, Sim actor, InteractionInstance ii, bool run\)[\s\S]*?bool hh = IsPlayerSim\(actor\);[\s\S]*?FrozenPageOutCore\.InsertAct\(FpoOn\(\), true, hh\) != FrozenPageOutCore\.kActRefuse\) return false;/.test(fp), 'FpoGate: household / selected / unknown scope (IsPlayerSim) is never refused');
  // census after the freeze: the wrapper freezes first, then the old body runs
  const w = fp.slice(fp.indexOf('static string RcOut(ulong id, bool sliced)'), fp.indexOf('static bool FpoBegin'));
  need(w.indexOf('FpoBegin(id)') > 0 && w.indexOf('FpoBegin(id)') < w.indexOf('RcOutBody(id, sliced)'), 'RcOut wrapper: freeze before the body (and its census)');
  need(rc.includes('static string RcOutBody(ulong id, bool sliced)') && !/static string RcOut\(ulong id, bool sliced\)/.test(rc), 'RcOutBody is the old body, RcOut only in the wrapper');
  need(rc.indexOf('RcCensus(id, vector)') > rc.indexOf('static string RcOutBody'), 'the census lives in the body');
  need(w.includes('catch (Exception) { if (frozen) FpoCancel(id, "error"); throw; }') && w.includes('sRcSlice == null) FpoCancel('), 'wrapper cancels on an exception and on a refusal');
  need(/static bool FpoBegin\(ulong id\)[\s\S]*?FarLotExempt\(lot\)\) return false;[\s\S]*?sFpoId = id;/.test(fp), 'FpoBegin: an exempt lot is never frozen');
  need(/static bool FpoBegin\(ulong id\)[\s\S]*?!sFhIn[\s\S]*?return false;/.test(fp), 'FpoBegin: no freeze without Hook A');
  // end check + release
  need(rc.includes('fpoBad = FpoEnd(s, left);') && rc.includes('left != 0 || fpoBad)'), 'RcSliceEnd: end check, FAIL on a bad one');
  need(rc.includes('rl2.OutT = FrozenPageOutCore.OutClock(FpoFrozen(id), sFpoTicks,'), 'RcLot.OutT = the freeze clock');
  need(rc.indexOf('FpoDropGate(s)') > 0 && rc.indexOf('FpoDropGate(s)') < rc.indexOf('RcSliceTick(s, RtBudget(s.Id, RecloudCore.kSliceBudgetUs)); return;'), 'RcSliceStep: cap / household gate before a slice');
  need(rc.includes('RcSliceFlush(s.Id, fw)'), 'the gate flushes the drop');
  need(rc.includes('sRcDamaged = true; RcDropThrew(s, x); FpoRelease(id); r = "recloud: FAIL slice flush threw ') && rc.includes('sRcDamaged = true; RcDropThrew(s, x); FpoRelease(s.Id); r = "recloud: FAIL slice threw '), 'a throwing slice releases the freeze');
  need(rc.includes('FpoReset(); sRcLots.Clear();'), 'world reset ends the freeze');
  need(fp.slice(fp.indexOf('static void FpoRelease(ulong id, bool dropped)'), fp.indexOf('static void FpoCancel(')).includes('lot.AlarmManager.UpdateAlarmTime((AlarmHandle)h, SimClock.ConvertFromTicks(hd, TimeUnit.Minutes), TimeUnit.Minutes)') && /static void FpoRelease\(ulong id, bool dropped\)\s*\{\s*if \(!FpoFrozen\(id\)\) return;/.test(fp), 'release shifts the lot timers by the frozen time');
  need(/FpoEnd\(RcSlice s, int left\)[\s\S]*?EndCheck\(id, census, remain, game\)[\s\S]*?FpoRelease\(id, true\)/.test(fp), 'FpoEnd: end check then release');
  need(/i < n; i\+\+\) remain\.Add[\s\S]*?Spare\(remain, o => o, keep\.ContainsKey\)[\s\S]*?EndCheck\(/.test(fp) && fp.includes('Join(s.RkKept, s.RhIds)'), 'FpoEnd: kept objects are not extras');
  // counters stay inside the reserved block 6513-6549 (was 6125-6161)
  const offs = [...fp.matchAll(/\[kFpo \+ ([^\]]*)\]/g)].flatMap((m) => [...m[1].matchAll(/\d+/g)].map((d) => +d[0]));
  need(fp.includes('const int kFpo = 6513;') && offs.length >= 8 && offs.every((n) => n <= 36), 'counters inside 6513-6549');
  // ---- S2 ----
  const fo = s['FarObj.cs'], sg = s['CloudedSpawnGate.cs'];
  const iter = rc.slice(rc.indexOf('static IEnumerator<bool> RcOutIter'), rc.indexOf('// ---- sliced drop (docs/370'));
  need(/IEnumerator<bool> it = RcOutTry\(id, sliced, ans, false\);\r?\n            while \(it\.MoveNext\(\)\) \{ \}/.test(rc), 'RcOutBody drives the iterator to its end (one body for both ways)');
  need(/static IEnumerator<bool> RcOutTry\(ulong id, bool sliced, string\[\] ans, bool stepped\)\s*\{\s*IEnumerator<bool> it = RcOutIter\(id, sliced, ans, stepped\);\s*while \(it\.MoveNext\(\)\) yield return it\.Current;\s*UhRefused\(id, ans\[0\], false\);\s*\}/.test(rc), 'RcOutTry: passes every step of the one body on, then asks the refusal release');
  need((iter.match(/if \(stepped[^\n]*yield return true;/g) ?? []).length >= 4 && !/\breturn\b[^;\n]*;/.test(iter.replace(/delegate\([^)]*\)\s*\{[^{}]*\}|yield return (true|false);|yield break;/g, '')), 'RcOutIter: F steps yield only when stepped, no plain return left');
  need(iter.indexOf('FrozenPageOutCore.SameIds(vector, now)') > 0 && iter.indexOf('FrozenPageOutCore.SameIds(vector, now)') < iter.indexOf('RhRecloudGate(lot)') && iter.indexOf('FpoGlobalRelease(id, true)') < iter.indexOf('RhRecloudGate(lot)'), 'census guard and Global release come before the gates that change the world');
  need(iter.indexOf('FpoGlobalHold(vector)') > iter.indexOf('RcCensus(id, vector)') && iter.indexOf('FpoGlobalRelease(id, true)') > 0 && iter.indexOf('FpoGlobalRelease(id, true)') < iter.indexOf('AcCapture(lot, id, rkDrop)'), 'Global hold after the census, release before AcCapture');
  need(iter.slice(iter.indexOf('SameIds(vector, now)'), iter.indexOf('AcCapture(lot, id, rkDrop)')).indexOf('yield return') < 0, 'no yield between the census guard and the drop start (the native write is one step, S7)');
  need(rc.includes('r = inF ? FpoFDrive() : RcRun(op); if (r == null && (sRcSlice != null || sFpoIt != null))') && rc.includes('if (sRcSlice == null && sFpoIt == null) sRcJob = null;'), 'RcStep: F goes on through FpoFDrive, the job stays while F is pending');
  need(rc.includes('FpoFCancel(l.LotId, why); if (sRcSlice != null) RcSliceFlush(l.LotId, why);') && rc.includes('if (sFpoIt != null) FpoFCancel(sFpoItId, why);'), 'a reader flush cancels F (household Sim insert / run, save, quit, travel)');
  const fcw = fp.slice(fp.indexOf('static string FpoFCancelWhy()'), fp.indexOf('static void FpoFCancel('));
  need(fcw.includes('FarLotExempt(lot)) return "household";') && fcw.includes('SaveInProgress()) return "save";') && fcw.includes('TimedOut(sFpoUs, CbNowUs())) return "frozen-timeout";'), 'F cancel check: household exemption re-read, save, cap');
  need(/Drive\(sFpoIt, RtBudget\(id, FrozenPageOutCore\.kFBudgetUs\), [\s\S]*?FpoFCancelWhy, out why, out steps\)/.test(fp), 'FpoFDrive: 10 ms budget (1 ms for a triggered job, docs/416) with the cancel check');
  need(/frozen && sliced\)[\s\S]*?RcOutTry\(id, true, sFpoAns, true\)[\s\S]*?return FpoFDrive\(\);/.test(fp), 'RcOut: a frozen sliced op steps its F');
  need(/if \(sFpoRunning\) \{ sFpoCancelWhy = /.test(fp) && fp.includes('string late = sFpoCancelWhy;'), 'a cancel asked while a step runs waits for the step');
  need(fo.indexOf('public void ReactHook(float timePassed, bool simulateFullLot)') > 0 && /ReactHook\(float timePassed, bool simulateFullLot\)\s*\{ if \(FpoReactSkip\(\(Lot\)\(object\)this\)\) return;/.test(fo), 'FoLotHook.ReactHook skips the frozen lot first (O6: FarObj owns the body)');
  need(fp.slice(fp.indexOf('static bool FpoReactSkip(Lot lot)'), fp.indexOf('static bool FpoReactSkip(Lot lot)') + 260).includes('sFpoId != lot.LotId || FarLotExempt(lot)) return false;'), 'reactions skip only the frozen lot and never an exempt one');
  need(!/HpClouded\(lot\)/.test(sg) && (sg.match(/HpCloudedNpc\(lot\)/g) ?? []).length === 3, 'spawn gate reads HpCloudedNpc (3 sites)');
  need(fp.includes('return FrozenPageOutCore.NpcClouded(cl, fr);'), 'HpCloudedNpc = clouded or frozen');
  need(/static void FpoGlobalHold\(List<ulong> vector\)[\s\S]*?owner is Sim[\s\S]*?0x20\) != 0[\s\S]*?UpdateAlarmTime\(\(AlarmHandle\)h, minutes/.test(fp), 'Global hold: lot objects only, never a Sim, never a cleared timer');
  need(/FpoGlobalEnd\(dt, dropped\);\s*\n\s*if \(dt <= 0\) return;/.test(fp), 'release gives the Global timers back before the dt guard');
  need(fp.includes('sFpoIt = null; sFpoRunning = false; sFpoCancelWhy = null; sFpoHeld.Clear(); sFpoHeldState = 0;'), 'world reset clears the F state');
  // ---- S3 ----
  const ar = s['CloudedArrive.cs'], tg = s['CloudedTeleportGate.cs'];
  const rsAt = iter.indexOf('FpoResetIter(lot, vector, rw, rn)');
  need(rsAt > iter.indexOf('FpoGlobalHold(vector)') && rsAt < iter.indexOf('RcStage("facts') && /if \(stepped\)\s*\{\s*\/\/ F step 6[\s\S]*?FpoResetIter\(lot, vector, rw, rn\)[\s\S]*?while \(rs\.MoveNext\(\)\) yield return true;/.test(iter), 'S3: the reset step sits between the census / Global hold and the facts, stepped only, one yield per MoveNext');
  need(/if \(rn\[0\] > 0\) \{ vector\.Clear\(\); before = RcCensus\(id, vector\); RkTrim\(id, vector\); pose = RcPose\(id, RkOn\(id\) \? sRkKeep : null\); fieldRefs = RcRefs\(vector\); FpoGlobalHold\(vector\); \}/.test(iter) && /if \(rw\[0\] != null\)[\s\S]*?yield break;/.test(iter), 'S3: a reset reads the census again, a refusal ends the op');
  need(iter.includes('if (stepped) FpoGlobalRehold(id);') && iter.indexOf('FpoGlobalRehold(id)') > iter.indexOf('AcCapture(lot, id, rkDrop)') && iter.indexOf('FpoGlobalRehold(id)') < iter.indexOf('MrpMark(lot, id, true)'), 'S3: the Global hold goes on right after AcCapture (stepped only)');
  need(/FpoGlobalEnd[\s\S]*?else if \(sFpoHeldState == 1\) FpoGlobalShift\(FrozenPageOutCore\.GlobalRelease\(dt, FrozenPageOutCore\.kGlobalHoldTicks, false\), dtPart\);/.test(fp), 'S3: the drop end gives a survivor hold plus the frozen time back');
  need(/static void FpoGlobalRehold\(ulong id\)\s*\{\s*if \(sFpoHeldState != 2 \|\| !FpoFrozen\(id\)\) return;/.test(fp), 'S3: rehold only after the release, only for the frozen lot');
  const sc = fp.slice(fp.indexOf('static string FpoResetScan('), fp.indexOf('static IEnumerator<bool> FpoResetIter('));
  need(sc.indexOf('if (IsPlayerSim(u)) { c[kFpo + 22]++; return FrozenPageOutCore.HouseholdUser') > 0 && sc.indexOf('IsPlayerSim(u)') < sc.indexOf('CancelAllInteractions') && sc.indexOf('IsPlayerSim(u)') < sc.indexOf('UdFade(u)'), 'S3: a household / selected / unknown-scope user refuses the pass before any cancel or fade');
  need(sc.includes('FrozenPageOutCore.UserStep(false, !TownieUnseen(u, null), cancelled, cancelled ? CbNowUs() - t : 0)') && sc.includes('if (wait > 0) return FrozenPageOutCore.UsersWait(wait);') && sc.indexOf('if (wait > 0)') < sc.indexOf('ResetExcluded(FpoTypeNames(g), thr)') && sc.indexOf('ResetExcluded(FpoTypeNames(g), thr)') < sc.indexOf('todo.Add(g);'), 'S3: users first (wait), the exclusion list before an object joins the reset list');
  need(sc.includes('!FpoBusy(g)') && sc.includes('g is Sim'), 'S3: only transient lot objects, never a Sim');
  const ri = fp.slice(fp.indexOf('static IEnumerator<bool> FpoResetIter('), fp.indexOf('static bool FpoArriveCancel('));
  need(ri.indexOf('FpoResetScan(lot, vector, todo)') < ri.indexOf('g.SetObjectToReset()') && /foreach \(GameObject g in todo\)[\s\S]*?g\.SetObjectToReset\(\)/.test(ri) && (ri.match(/g\.SetObjectToReset\(\)/g) ?? []).length === 1, 'S3: SetObjectToReset only on the scanned reset list');
  need(ri.includes('if (!FrozenPageOutCore.PostCount(before, after))') && ri.includes('if (!g.HasBeenDestroyed && FpoBusy(g)) { why[0] = FrozenPageOutCore.StillBusy(g.GetType().Name);') && ri.indexOf('PostCount') > ri.indexOf('SetObjectToReset'), 'S3: post-reset checks (still busy, lot grew)');
  need(ri.includes('catch (Exception x) { refuse = "frozen: reset scan threw ') && /yield return true;\s*if \(refuse != null\)/.test(ri) && /catch \(Exception x\) \{ why\[0\] = "frozen: reset threw/.test(ri), 'S3: own yield point after the scan; a throwing reset refuses');
  need(ar.includes('RcSlicing(id) || FpoFrozen(id) || (sRcJob != null && sRcClearLot == id)') && tg.includes('RcSlicing(id) || FpoFrozen(id) || (sRcJob != null && sRcClearLot == id)'), 'S3: CaState / TgState see a frozen lot as Unloading');
  // docs/416 sec. 1: a household / selected / unknown-scope Sim always ends F; an NPC only when the job is the in-play trigger's (else it is held)
  need(/static bool FpoArriveCancel\(Lot lot, Sim sim\)\s*\{\s*if \(lot == null \|\| !FpoInF\(lot\.LotId\)\) return false;\s*bool player = IsPlayerSim\(sim\);\s*if \(!player && !RtOurs\(lot\.LotId\)\) return false;[^\n]*\n\s*PatchCounters\(\)\[kFpo \+ 26\]\+\+;\s*FpoFCancel\(lot\.LotId, player \? "household" : "npc arrives \(retry\)"\);\s*return true;/.test(fp), 'S3: a household / selected / unknown-scope Sim always ends F; an NPC only for a job of the in-play trigger');
  need(tg.indexOf('FpoArriveCancel(lot, sim)') > tg.indexOf('static int TgHold(') && tg.indexOf('FpoArriveCancel(lot, sim)') < tg.indexOf('TpGateCore.Holds(st) || !Simulator'), 'S3: the teleport gate asks FpoArriveCancel before it would wait');
  need(ar.includes('if (FpoInF(lot.LotId)) PatchCounters()[kFpo + 25]++;') && ar.indexOf('kFpo + 25') < ar.indexOf('RcSliceFlushLot(lot, "arrive")'), 'S3: arrival at a lot in F is counted and flushed (F ends) as for any lot being clouded');
  // ---- S4 ----
  const fe = fp.slice(fp.indexOf('static bool FpoEnd(RcSlice s, int left)'), fp.indexOf('static string FpoDropGate('));
  const r0 = 'sFpoRing0 = CloudedIc.DestroyRec(0, 0);';
  need(fp.includes(r0) && fp.indexOf(r0) > fp.indexOf('sFpoId = id; sFpoTicks = SimClock.CurrentTicks;') && fp.indexOf(r0) < fp.indexOf('c[kFpo]++;'), 'S4: the ring head is taken at the freeze');
  need(/List<ulong> game = FpoGameDestroyed\(id, census, s\.RingOn \? s\.Seq0 : int\.MaxValue, kill\);[\s\S]*?EndCheck\(id, census, remain, game\);[\s\S]*?c\[kFpo \+ 28\] \+= game\.Count;[\s\S]*?FpoRelease\(id, true\)/.test(fe), 'S4: FpoEnd reads the game destroys, feeds the end check, counts, then releases');
  need(/static List<ulong> FpoGameDestroyed\(ulong id, List<ulong> census, int seq0, List<ulong> kill\)\s*\{\s*if \(sFpoRing0 < 0\) return null;[\s\S]*?RecloudCore\.RingIntact\(sFpoRing0, head, CloudedIc\.DestroyRec\(3, 0\)\) && FrozenPageOutCore\.GameCensus\(sFpoRing0, seq0, head, sRcRecFlag, sRcRecId, census, FpoForgive, kill, found\)\) return found;\s*kill\.Clear\(\);[\s\S]*?kFpo \+ 29\]\+\+;\s*DiagLine\([^\n]*\n\s*return null;/.test(fp), 'S4: game destroys from the freeze head, an overran ring is counted and not a FAIL');
  // S4 addendum (docs/399 sec. 14.4): Dispose cascade kids
  const dr = s['DeadRefsPerLot.cs'];
  need(rc.includes('bool fz = FpoFrozen(s.Id), noteOnly = false;') && /if \(fz\) FpoOwnNote\(g\);\n(?:(?![^\n]*(?:Destroy\(\)|\bcontinue\b|\byield\b))[^\n]*\n)*?\s*(?:long d0 [^\n]*\n\s*)?try \{ g\.Destroy\(\); s\.Destroyed\+\+; \}/.test(rc), 'S4a: a frozen drop notes the owner kids before its Destroy');
  need(dr.indexOf('if (sFpoOwn.Count > 0 && id != 0) FpoCascadeSeen(id);') > 0 && dr.indexOf('FpoCascadeSeen(id)') < dr.indexOf('try { DestroyOrig(); } finally'), 'S4a: the Destroy hook sees the cascade before the original runs');
  need(fp.includes('FrozenPageOutCore.CascadeKid(true, FpoDisposeOnStack(owners))) sFpoCasc[id] = true;'), 'S4a: a kid counts only with the owner Dispose on the stack');
  need(fp.includes('dt == typeof(GameObject) || dt.Name == "ScriptObject") continue;') && fp.includes('if (FrozenPageOutCore.AnyOwner(owners, delegate (Type o) { return dt.IsAssignableFrom(o); })) return true;'), 'S4a: the Dispose frame is the owner type own, not the base chain');
  need(/static bool FpoForgive\(ulong id\)\s*\{\s*(if \(MgForgive\(id\)\) return true;[^\n]*\s*)?if \(!sFpoCasc\.ContainsKey\(id\)\) return false;/.test(fp), 'S4a: only noted cascade kids are forgiven');
  need(fp.includes('sFpoId = 0; sFpoOwn.Clear(); sFpoCasc.Clear();') && fp.includes('sFpoOwn.Clear(); sFpoCasc.Clear(); sFpoSpawnRe.Clear(); sFpoId = id;'), 'S4a: the cascade notes end with the freeze');
  need(fcw.indexOf('if (sFpoArriveWho != 0 && FrozenPageOutCore.ArriveDue(true, sFpoArriveSteps++)) FpoArriveRun(true);') > 0 && fcw.indexOf('FpoArriveRun(true)') < fcw.indexOf('if (sFpoCancelWhy != null) return sFpoCancelWhy;'), 'S4: the arrival runs between two F steps, before the cancel read');
  need(rc.includes('if (sFpoArriveWho != 0 && FpoFrozen(s.Id)) FpoArriveRun(false);') && rc.indexOf('FpoArriveRun(false)') < rc.indexOf('string fw = FpoDropGate(s);') && rc.includes('if (op.StartsWith("recloud-farrive:")) return FpoArriveOp(op.Substring(16));'), 'S4: farrive op dispatch + D fallback before the first slice');
  const ao = fp.slice(fp.indexOf('static string FpoArriveOp('));
  need(ao.indexOf('if (!FpoOn()) return') > 0 && ao.indexOf('if (!FpoOn()) return') < ao.indexOf('RcHarnessOp("recloud:') && /who == FrozenPageOutCore\.kArriveHousehold \? Sim\.ActiveActor : TgPickNpc\(id\)/.test(ao) && ao.includes('TgHold(sim, lot, "farrive")') && ao.includes('kFpo + (inF ? 30 : 31)'), 'S4: the op needs the switch, picks the Sim by kind, asks the arrival gate, counts F / D');
  need(/static void FpoRelease\(ulong id, bool dropped\)\s*\{\s*if \(!FpoFrozen\(id\)\) return;\s*if \(sFpoArriveWho != 0\) \{[^\n]*not fired[^\n]*sFpoArriveWho = 0; \}/.test(fp) && fp.includes('sFpoRing0 = -1; sFpoArriveWho = 0; sFpoId = 0;'), 'S4: a pending arrival is cleared at the release and the world reset');
  // ---- S5 ----
  const fsm = fp.slice(fp.indexOf('static bool FpoSame('), fp.indexOf('static bool FpoOn()'));
  need(rc.includes('bool same = FpoSame(id, RecloudCore.Unchanged(before, born, kept.Count));'), 'S5: the write stage takes its same flag from FpoSame');
  need(fsm.includes('FrozenPageOutCore.SameFlag(true, marked, unchanged)') && fsm.includes('sFpoDirty.ContainsKey(id)') && fsm.includes('if (!frozen) return unchanged;') && fsm.includes('DiagLine(FrozenPageOutCore.PathLine(id, same))'), 'S5: FpoSame: not frozen = today, frozen = census equal and not marked, logs the path');
  need(!fp.slice(fp.indexOf('static bool FpoBegin('), fp.indexOf('static void FpoRelease(ulong id) {')).includes('PathLine'), 'S5: the path line is the final one at the write stage, not a guess at the freeze');
  need(!/sFpoDirty\.Remove|sFpoDirty = (?!new)/.test(fp + rc), 'S5: the dirty mark is sticky (cleared only by a world reset / quit)');
  need(fp.includes('static void FpoReset() { sFpoDirty.Clear();') && rc.includes('sFpoDirty.Clear(); sRcLots.Clear(); sRcStereoOff.Clear(); sRcBorn.Clear(); RkWorldReset(); sRcMoved.Clear();'), 'S5: world load and quit clear the marks with the born baselines');
  need(/static void FpoDirtyArrive\(Sim sim, Lot lot\) \{ if \(Instantiator\.kCloudedFrozenPageOut && sim != null && FrozenPageOutCore\.MarksDirty\(IsPlayerSim\(sim\)\)\) FpoMarkDirty\(lot, 32\); \}/.test(fp), 'S5: arrival marks only for a household-scope Sim, switch first');
  need(/static void FpoDirtyRun\(Lot lot, Sim actor\) \{ if \(Instantiator\.kCloudedFrozenPageOut && FrozenPageOutCore\.MarksDirty\(IsPlayerSim\(actor\)\)\) FpoMarkDirty\(lot, 33\); \}/.test(fp), 'S5: an interaction marks only for a household-scope actor (null = unknown = marks)');
  need(/FrozenPageOutCore\.BuildMarks\(Instantiator\.kCloudedFrozenPageOut, GameStates\.IsBuildBuyLikeState\)\) return;\s*FpoMarkDirty\(LotManager\.ActiveLot, 34\);/.test(fp) && !/IsEditTownState/.test(fp), 'S6: Build/Buy marks the active lot only; Edit Town open marks nothing');
  // ---- S6 Edit Town: the lots the player changed ----
  need(fp.includes('static void FpoEtMark(Lot lot) { if (FrozenPageOutCore.EditTownMarks(Instantiator.kCloudedFrozenPageOut, lot != null, true)) FpoMarkDirty(lot, 34); }'), 'S6: Edit Town mark = switch + known lot');
  need(fp.includes('Patch(sFpoEtModel, "EndPlaceLotContents", typeof(FpoEtHook), "EndPlaceHook", "EndPlaceOrig");') && fp.includes('Patch(sFpoEtModel, "EndMoveRotateLotContents", typeof(FpoEtHook), "EndMoveHook", "EndMoveOrig");'), 'S6: place and move/rotate commits are hooked');
  need(fp.includes('Patch(sFpoEtModel, "ChangeLotType", new Type[] { typeof(ulong), typeof(bool), typeof(LotType), typeof(CommercialLotSubType), typeof(ResidentialLotSubType) }, typeof(FpoEtHook), "TypeHook", "TypeOrig");') && fp.includes('Patch(sFpoBinCommon, "BulldozeLot", new Type[] { typeof(Lot), typeof(bool), typeof(bool) }, typeof(FpoEtBin), "BulldozeHook", "BulldozeOrig");'), 'S6: lot type and bulldoze are hooked');
  need(fp.includes('public void EndPlaceHook() { try { FpoEtMarkPlacement(this, false); } catch (Exception) { } EndPlaceOrig(); }') && fp.includes('public void EndMoveHook() { try { FpoEtMarkPlacement(this, true); } catch (Exception) { } EndMoveOrig(); }'), 'S6: the commit hooks mark BEFORE the original (it nulls the placement fields) and always call it');
  need(/bool ok = TypeOrig\(lotId, deleteInvalidObjects, newType, c, r\);\s*if \(ok\) \{ try \{ FpoEtMark\(LotManager\.GetLot\(lotId\)\); \} catch \(Exception\) \{ \}\s*\}\s*return ok;/.test(fp), 'S6: a lot type change marks only when it happened, and returns the original result');
  need(/try \{ FpoEtMark\(lot\); \} catch \(Exception\) \{ \}\s*(MgLot\(ModGuardCore\.kE11, lot\);[^\n]*\s*)?BulldozeOrig\(lot, bAllowDestruction, bRestartLotRenderer\);/.test(fp), 'S6: bulldoze marks the lot, then runs the original');
  need(fp.includes('object info = source ? FpoEtGet(model, "mPlacementInfo") : null;') && fp.includes('FpoEtMark(LotManager.GetLot((ulong)id))'), 'S6: a move marks its source lot too');
  need(s['Fixes.cs'].includes('ApplyFrozenEditTown();  //'), 'S6: the Edit Town hooks are applied');
  need(/FpoMarkDirty\(Lot lot, int counter\)\s*\{\s*if \(lot == null \|\| !Instantiator\.kCloudedFrozenPageOut\) return;/.test(fp), 'S5: no mark with the switch off');
  const cv = s['CloudedVenues.cs'], cbn = s['CloudedBorn.cs'];
  need(cv.includes('try { FpoDirtyArrive((Sim)(object)this, lot); } catch (Exception) { }') && cv.indexOf('FpoDirtyArrive(') < cv.indexOf('CaArrive((Sim)(object)this, lot,') && cv.indexOf('FpoDirtyArrive(') > cv.indexOf('public void SetLotHook(Lot lot)') && cv.indexOf('FpoDirtyArrive(') < cv.indexOf('SetLotOrig(lot);\n            }'), 'S5: SetLotHook marks before the arrival guard, always runs the original');
  need(cv.includes('if (FpoGate(vl, ii.InstanceActor as Sim, ii, true)) return false; FpoDirtyRun(vl, ii.InstanceActor as Sim);'), 'S5: RunHook marks after the gate');
  need(cbn.includes('FpoDirtyPoll();') && cbn.indexOf('FpoDirtyPoll();') > cbn.indexOf('static void CbStep(double tickMs)') && cbn.indexOf('FpoDirtyPoll();') < cbn.indexOf('if (GameStates.IsWorldShuttingDown || GameStates.IsGameShuttingDown) return;', cbn.indexOf('static void CbStep(double tickMs)')) && cbn.indexOf('FpoDirtyPoll();') < cbn.indexOf('if (GameStates.IsTravelling)', cbn.indexOf('static void CbStep(double tickMs)')), 'S5: CbStep polls Build/Buy before its early return');
  need(rc.includes('if (op.StartsWith("recloud-dirty:")) return FpoDirtyOp(op.Substring(14));') && /static string FpoDirtyOp\(string arg\)\s*\{\s*ulong id;\s*if \(!FpoOn\(\)\) return/.test(fp), 'S5: the test op needs the switch');
  need(!/\bFunc<|\bAction</.test(core + fp), 'no Func / Action in game code (no System.Core in the game runtime)');
  need(!/^using Sims3/m.test(core), 'the core has no game types');
  // ---- docs/399 sec. 10.2 gap fixes ----
  // O1-a: the household pre-decide runs after the first census and before the Global hold and the reset step
  const pd = rc.indexOf('try { pre = RcPreDecide(lot, vector); if (pre == null && !sRcKeepWant.ContainsKey(id) && !sHsKeepPort.ContainsKey(id)) pre = OhRefusal(lot, vector, null, ohSeen); }'), gh = rc.indexOf('FpoGlobalHold(vector); yield return true;'), rsI = rc.indexOf('IEnumerator<bool> rs = FpoResetIter(lot, vector, rw, rn);'), cen = rc.indexOf('List<string> before = RcCensus(id, vector);');
  need(cen > 0 && pd > cen && gh > pd && rsI > pd, 'O1-a: pre-decide between the census and the Global hold / reset');
  need(/if \(pre != null\)\s*\{[^}]*ans\[0\] = "recloud: " \+ rp; yield break;/.test(rc), 'O1-a: a pre-decide refusal ends the op');
  need(/catch \(Exception x\) \{ pre = "check threw[^}]*unknown scope/.test(rc), 'O1-a: a throw refuses (unknown scope)');
  need(/static string RcPreDecide[\s\S]*?f\.WorldLot, known, f\.ActiveLot, f\.HouseholdHome, f\.HouseholdProperty, f\.Houseboat, f\.HouseholdNear, f\.SelectedNear, CldHeld\(lot, Household\.ActiveHousehold, false\)/.test(rc), 'O1-a: every household fact + held');
  need(rc.includes('CloudedCore.kWorldLot, CloudedCore.kNoHousehold, CloudedCore.kActive, CloudedCore.kHome, CloudedCore.kHouseholdProperty, CloudedCore.kHouseboat, CloudedCore.kHouseholdNear, CloudedCore.kSelectedNear, CloudedCore.kHouseholdHeld'), 'O1-a: reasons in fact order');
  need(rc.includes('f.HouseholdKnown == CloudedCore.kYes ? CloudedCore.kNo : f.HouseholdKnown == CloudedCore.kNo ? CloudedCore.kYes : CloudedCore.kUnknown'), 'O1-a: household known inverted');
  // O1-b: linked NPCs take the household path in FpoGate; the shared predicate reads linked interaction + situations, a throw = household
  need(/bool hh = IsPlayerSim\(actor\);\s*if \(!hh && FpoOn\(\) && HhLinkedNpc\(actor, ii\)\)/.test(fp) && fp.includes('FrozenPageOutCore.InsertAct(FpoOn(), true, hh)'), 'O1-b: FpoGate asks HhLinkedNpc');
  const ps = s['PlayerSims.cs'];
  need(/HhLinkedNpc[\s\S]*?catch \(Exception\) \{ return FrozenPageOutCore\.Linked\(false, false, true\); \}/.test(ps), 'O1-b: a throw counts as linked (unknown scope)');
  need(ps.includes('IsPlayerSim(li.InstanceActor)') && ps.includes('HhInSituation(s, npc)') && /if \(one != npc && IsPlayerSim\(one\)\) return true;/.test(ps) && /if \(m != null && m != npc && IsPlayerSim\(m\)\) return true;/.test(ps), 'O1-b: linked actor and situation Sims read with IsPlayerSim');
  // O1-c: notes at both spawn blocks, replay on the F cancel only, forgotten at the drop end, run from CbStep
  const sgo = s['CloudedSpawnGate.cs'];
  need((sgo.match(/FpoSpawnNote\(lot, sp\);/g) || []).length === 2 && sgo.includes('static void SgGate(ObjectSpawner sp, ref IGameObject retObj)') && !s['SpawnerMapTag79.cs'].includes('SgGate(ref retObj)'), 'O1-c: both blocks note the spawner');
  need(/FpoRelease\(id\);\s*sFpoSpawnDue\.AddRange\(sFpoSpawnRe\); sFpoSpawnRe\.Clear\(\);/.test(fp), 'O1-c: the F cancel queues the replay');
  need(/FpoRelease\(id, true\);\s*sFpoSpawnRe\.Clear\(\);/.test(fp), 'O1-c: the drop end forgets (catch-up owns them)');
  need(fp.includes('FrozenPageOutCore.ReplayNote(FpoFrozen(lot), HpClouded(lot))') && fp.includes('!GameStates.IsLiveState || RcPaused()') && cbn.includes('FpoDirtyPoll(); FpoSpawnReplay();'), 'O1-c: note only frozen-not-clouded, replay live and unpaused from CbStep');
  // O3-a: CbFirst cancels F at its top, before the CbCount gate
  const cf0 = cbn.indexOf('static void CbFirst(Lot lot, string why)'), cff = cbn.indexOf('FpoFirst(lot, why);', cf0), cfg = cbn.indexOf('if (lot == null || CbCount() <= 0) return;', cf0);
  need(cf0 > 0 && cff > cf0 && cfg > cff, 'O3-a: FpoFirst first in CbFirst');
  need(/static void FpoFirst\(Lot lot, string why\)\s*\{\s*if \(lot == null \|\| !FpoInF\(lot\.LotId\)\) return;[\s\S]*?FpoFCancel\(lot\.LotId, FrozenPageOutCore\.FirstWhy\(why\)\);/.test(fp), 'O3-a: FpoFirst cancels F');
  // O4: day-period handles skip the lot shift and the dt part of the Global shift
  need(fp.includes('if (FpoDayHandle(ts)) { PatchCounters()[kFpoGap + 4]++; continue; }'), 'O4: lot timers of a day period not shifted');
  need(fp.includes('long t = FrozenPageOutCore.HandleShift(ticks, dtPart, day);') && (fp.match(/, dtPart\)/g) || []).length >= 3, 'O4: Global end shifts pass the dt part');
  need(/if \(!FrozenPageOutCore\.DayPeriod\(rep, per, day\)\) return false;\s*\}\s*return live > 0;/.test(fp), 'O4: every live timer must be a day period');
  // docs/399 sec. 10.3
  need(fp.includes('try { return g.GetScriptExecuteType() == ScriptExecuteType.Threaded; } catch (Exception) { return true; }') && fp.includes('bool thr = FpoThreaded(g);') && fp.includes('if (thr) c[kFpoGap2 + 3]++;'), 'O2: threaded objects (a throw = threaded) refuse the pass, counted');
  const fe2 = fp.slice(fp.indexOf('static bool FpoEnd(RcSlice s, int left)'), fp.indexOf('static List<ulong> FpoGameDestroyed('));
  need(/List<ulong> kill = new List<ulong>\(\);[\s\S]*?if \(game != null && kill\.Count > 0\)[\s\S]*?sFpoKill\[id\] = kill; c\[kFpoGap2\] \+= kill\.Count;\s*foreach \(string kl in FrozenPageOutCore\.KillLines\(id, kill\)\) DiagLine\(kl\);[\s\S]*?EndCheck\(id, census, remain, game\)/.test(fe2), 'O3-b: FpoEnd stores and logs the kill list before the end check');
  const ka = fp.slice(fp.indexOf('static void FpoKillAfterPageIn(ulong lot)'), fp.indexOf('static readonly Dictionary<object, long> sFpoLotH'));
  need(ka.includes('sFpoKill.Remove(lot);') && ka.includes('if (g == null || g.HasBeenDestroyed || g is Sim) { absent++; continue; }') && ka.includes('g.Destroy(); done++; PatchCounters()[kFpoGap2 + 1]++;'), 'O3-b: kill once, never a Sim, counted');
  const rf = rc.slice(rc.indexOf('static void RcFinish(CbCheck k, Lot lot)'));
  need(rf.indexOf('try { FpoKillAfterPageIn(k.Id); } finally { CbDestroyLeave(dg); }') > rf.indexOf('FpRcIn(lot, k.Id') && rf.indexOf('try { FpoKillAfterPageIn(k.Id); } finally { CbDestroyLeave(dg); }') < rf.indexOf('AcApply(lot, k.Id, r.OutT)') && rf.indexOf('FpRcIn(lot, k.Id') > 0, 'O3-b: the kill runs after the census and identity diff, before AcApply, inside the docs/405 §9 destroy gate');
  need(rc.includes('if (!ends && !RecloudCore.SavePageIn(st) && !FpoKillPending(id)) {'), 'O3-b (a): a save pages a lot with a kill list in first (the kill runs before EA writes)');
  need(fp.includes('sFpoSpawnDue.Clear(); sFpoKill.Clear(); sFpoLotH.Clear();'), 'sec. 10.3: world reset forgets the kill lists and the handle snapshot');
  need(fp.includes('sFpoLotH.Clear(); FpoLotSnap(id, sFpoTicks);') && fp.includes('sFpoRunning = false;\n            FpoLotSnap(id, SimClock.CurrentTicks);') && rc.includes('if (fz) FpoLotSnap(s.Id, Sims3.Gameplay.Utilities.SimClock.CurrentTicks);'), 'O4: snapshot at the freeze, after each F drive and each frozen slice');
  need(fp.includes('long hd = FrozenPageOutCore.HandleDt(now, sFpoTicks, known, st);') && fp.includes('Dictionary<object, long> starts = new Dictionary<object, long>(sFpoLotH); sFpoLotH.Clear();'), 'O4: the release shifts each handle from its own start');
  const st0 = rc.indexOf('static bool RcSliceTick(RcSlice s, long budgetUs)'), pn = rc.indexOf('if (fz && FrozenPageOutCore.PreNote(true, s.OwnNext, s.Vector.Count)) noteOnly = FpoOwnNoteSlice(s, t0, budgetUs);', st0);
  need(st0 > 0 && pn > st0 && pn < rc.indexOf('if (s.RingOn) CloudedIc.DestroyRec(2, 1);', st0) && rc.includes('while (!noteOnly && s.Next < n && RecloudCore.SliceMore(', st0), 'cascade: the pre-pass runs before the first destroy of a frozen drop; a note-only slice destroys nothing');
  need(fp.includes('s.OwnNext = FrozenPageOutCore.NoteSlice(s.Vector.Count, s.OwnNext, t0, budgetUs, CbNowUs, delegate (int i) { GameObject g = RcObj(s.Vector[i]); if (g == null || g.HasBeenDestroyed) return; FpoOwnNote(g); s.OwnObjs++; });') && fp.includes('bool done = s.OwnNext >= s.Vector.Count;\n            if (done)\n') && fp.includes('return FrozenPageOutCore.NoteOnly(done, CbNowUs() - t0, budgetUs);'), 'cascade: the pre-pass resumes at its cursor within the slice budget, skips objects the game destroyed between slices, logs once at its end');
  need(fp.includes('" ms=" + (s.OwnUs / 1000.0).ToString("F1", ci) + " slices=" + s.OwnSlices + " max-slice-ms=" + (s.OwnMaxUs / 1000.0).ToString("F1", ci)'), 'cascade: the own-note line keeps the total ms, adds slices and the max slice');
  need(fp.includes('if (FrozenPageOutCore.OwnAdd(sFpoOwn, id, ownerType, FrozenPageOutCore.kOwnPerKid)) PatchCounters()[kFpoCasc]++;') && fp.includes('PatchCounters()[kFpoGap2 + 4]++;') && fp.includes('"recloud: frozen own-note lot=0x"'), 'cascade: multi-owner notes, the pre-pass counted and logged');
  return f;
}
const srcs: Record<string, string> = {};
for (const f of SRCS) srcs[f] = rd(f);
const xml = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
for (const m of pins(srcs, xml)) fail('pin: ' + m);

// ---- coverage: every statement line of the core counted ----
if (COVER) {
  const ls = core.split('\n'); const hits: number[] = []; const stm: number[] = [];
  let prevEnd = true;   // the previous code line closed a statement or a block: this line starts one
  const outL = ls.map((l, i) => {
    const t = l.trim();
    if (t === '' || t.startsWith('//')) return l;
    const starts = prevEnd; prevEnd = /[;{}]$/.test(t.replace(/\s*\/\/.*$/, ''));
    if (!starts || !t.includes(';') || /^(const|using|\[|else\b|namespace|public (class|static class))/.test(t)) return l;
    if (/^(public|static)\b/.test(t)) { const b = l.indexOf('{ '); if (b < 0 || !/\)\s*\{ /.test(l)) return l; stm.push(i); return l.slice(0, b + 2) + `Cov.H(${stm.length - 1}); ` + l.slice(b + 2); }
    stm.push(i); return l.replace(/^(\s*)/, `$1Cov.H(${stm.length - 1}); `);
  });
  const src = outL.join('\n').replace('namespace Ts3Fixes\n{', `namespace Ts3Fixes\n{\n    public static class Cov { public static int[] N = new int[${ls.length + 5}]; public static void H(int i) { N[i]++; } public static string Dump() { System.Text.StringBuilder b = new System.Text.StringBuilder(); for (int i = 0; i < N.Length; i++) b.Append(N[i]).Append(','); return b.ToString(); } }`);
  const cf = join(out, 'core-cov.cs'), exe = join(out, 'test-cov.exe');
  writeFileSync(cf, src);
  const tf = join(out, 'FrozenTestCov.cs');
  writeFileSync(tf, readFileSync(join(import.meta.dirname, 'FrozenTest.cs'), 'utf8').replace('return sFail == 0 ? 0 : 1;', 'Console.WriteLine("COV " + Ts3Fixes.Cov.Dump()); return sFail == 0 ? 0 : 1;'));
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, tf, cf], { stdio: 'pipe' });
  const t = execFileSync(exe, [], { encoding: 'utf8' });
  const arr = (t.split('\n').find((l) => l.startsWith('COV ')) ?? '').slice(4).split(',').map(Number);
  const missed = stm.map((ln, i) => ({ ln, n: arr[i] })).filter((x) => !x.n);
  console.log(`coverage: ${stm.length - missed.length}/${stm.length} statement lines hit (${((100 * (stm.length - missed.length)) / stm.length).toFixed(1)}%)`);
  for (const m of missed) console.log('  not hit: line ' + (m.ln + 1) + ': ' + ls[m.ln].trim().slice(0, 100));
}

// ---- mutants ----
if (MUTATE) {
  const cm: [string, string, string][] = [
    ['household user steps on', 'if (playerScope) return kUsRefuse;', ''],
    ['no cancel before the wait', 'if (!cancelled) return kUsCancel;', ''],
    ['seen NPC reset', 'if (seen) return sinceCancelUs >= kSeenCeilingUs ? kUsFade : kUsWait;', 'if (seen) return sinceCancelUs >= kSeenCeilingUs ? kUsReset : kUsWait;'],
    ['seen NPC no ceiling', 'if (seen) return sinceCancelUs >= kSeenCeilingUs ? kUsFade : kUsWait;', 'if (seen) return kUsWait;'],
    ['unseen NPC no wait', 'return sinceCancelUs >= kUnseenWaitUs ? kUsReset : kUsWait;', 'return kUsReset;'],
    ['unseen NPC never reset', 'return sinceCancelUs >= kUnseenWaitUs ? kUsReset : kUsWait;', 'return kUsWait;'],
    ['unseen wait boundary', 'sinceCancelUs >= kUnseenWaitUs', 'sinceCancelUs > kUnseenWaitUs'],
    ['seen ceiling boundary', 'sinceCancelUs >= kSeenCeilingUs', 'sinceCancelUs > kSeenCeilingUs'],
    ['unseen wait 5 s', 'kUnseenWaitUs = 1000000L', 'kUnseenWaitUs = 5000000L'],
    ['seen ceiling 4 s', 'kSeenCeilingUs = 2000000L', 'kSeenCeilingUs = 4000000L'],
    ['idle object transient', 'return inUse || users > 0 || refs > 0 || routing > 0;', 'return true;'],
    ['in use alone not transient', 'return inUse || users > 0 || refs > 0 || routing > 0;', 'return users > 0 || refs > 0 || routing > 0;'],
    ['reference list ignored', 'return inUse || users > 0 || refs > 0 || routing > 0;', 'return inUse || users > 0 || routing > 0;'],
    ['routing list ignored', 'return inUse || users > 0 || refs > 0 || routing > 0;', 'return inUse || users > 0 || refs > 0;'],
    ['nothing excluded', 'if (Array.IndexOf(kResetNever, n) >= 0) return true;', 'if (false) return true;'],
    ['everything excluded', 'return false;\n        }\n\n        // after the reset', 'return true;\n        }\n\n        // after the reset'],
    ['cow plant not excluded', '"CowPlant", ', ''],
    ['minor pet not excluded', ', "MinorPet" }', ' }'],
    ['lot may grow', 'return after <= before;', 'return true;'],
    ['equal count refused', 'return after <= before;', 'return after < before;'],
    ['wait line cannot retry', '" user Sims in flight (retry)"', '" user Sims waiting"'],
    ['household line retries', '"frozen: household user on " + cls', '"frozen: household user on " + cls + " in flight"'],
    ['end check ignores extra ids', 'r.Ok = r.Missing.Count == 0 && r.Extra.Count == 0 && r.Game.Count == 0;', 'r.Ok = r.Missing.Count == 0 && r.Game.Count == 0;'],
    ['end check ignores missing ids', 'r.Ok = r.Missing.Count == 0 && r.Extra.Count == 0 && r.Game.Count == 0;', 'r.Ok = r.Extra.Count == 0 && r.Game.Count == 0;'],
    ['missing computed from the wrong set', 'foreach (ulong id in c.Keys) if (left.ContainsKey(id)) r.Missing.Add(id);', 'foreach (ulong id in c.Keys) if (!left.ContainsKey(id)) r.Missing.Add(id);'],
    ['extra never listed', 'foreach (ulong id in left.Keys) if (!c.ContainsKey(id)) r.Extra.Add(id);', 'foreach (ulong id in left.Keys) if (false) r.Extra.Add(id);'],
    ['dropped count wrong', 'r.Dropped = c.Count - r.Missing.Count;', 'r.Dropped = c.Count;'],
    ['household refused', 'return actorPlayerScope ? kActFlush : kActRefuse;', 'return actorPlayerScope ? kActRefuse : kActFlush;'],
    ['NPC not refused', 'return actorPlayerScope ? kActFlush : kActRefuse;', 'return actorPlayerScope ? kActFlush : kActNone;'],
    ['refuses with the switch off', 'if (!on || !frozen) return kActNone;', 'if (!frozen) return kActNone;'],
    ['refuses a lot that is not frozen', 'if (!on || !frozen) return kActNone;', 'if (!on) return kActNone;'],
    ['cancel skips the shift', 'return nowTicks > freezeTicks ? nowTicks - freezeTicks : 0;', 'return 0;'],
    ['shift can go negative', 'return nowTicks > freezeTicks ? nowTicks - freezeTicks : 0;', 'return nowTicks - freezeTicks;'],
    ['AcCapture uses now instead of tFreeze', 'dueTicks - (frozen ? freezeTicks : nowTicks)', 'dueTicks - nowTicks'],
    ['OutT uses now when frozen', 'return frozen ? freezeTicks : nowTicks; }\n\n        // the Hook A', 'return nowTicks; }\n\n        // the Hook A'],
    ['manager skipped for a household lot', 'return frozen && thisLot && !lotExempt;', 'return frozen && thisLot;'],
    ['every manager skipped', 'return frozen && thisLot && !lotExempt;', 'return frozen && !lotExempt;'],
    ['freeze survives (not frozen never skips)', 'return frozen && thisLot && !lotExempt;', 'return false;'],
    ['cap too short', 'kCapUs = 30000000L', 'kCapUs = 10000000L'],
    ['cap boundary', 'return nowUs - t0Us > kCapUs;', 'return nowUs - t0Us >= kCapUs;'],
    ['cap never', 'return nowUs - t0Us > kCapUs;', 'return false;'],
    ['line cap ignored', 'sb.Length + t.Length + 1 > kLineMax', 'sb.Length + t.Length + 1 > kLineMax * 4'],
    ['continuation not named', 'name + "+=["', 'name + "=["'],
    ['ids cut', 'sb = new StringBuilder(cont + " " + name + "+=["); n = 0; t = id.ToString("X16"); }', 'sb = new StringBuilder(cont + " " + name + "+=["); n = 0; t = ""; }'],
    ['ok line gets FAIL', '"recloud: frozen-check " + l + counts + " ok"', '"recloud: FAIL frozen-check " + l + counts + " ok"'],
    ['done line says cancel', '"recloud: frozen " + (cancel ? "cancel" : "done")', '"recloud: frozen cancel"'],
    ['why dropped', '(why != null ? " why=" + why : "")', '""'],
    ['path line says dirty', '"recloud: frozen path=" + PathWord(same) + " lot=0x"', '"recloud: frozen path=dirty" + " lot=0x"'],
    ['dirty mark ignored when frozen', 'return unchanged && !(frozen && marked);', 'return unchanged;'],
    ['mark ignored also when not frozen', 'return unchanged && !(frozen && marked);', 'return unchanged && !marked;'],
    ['dirty lot is always clean', 'return unchanged && !(frozen && marked);', 'return !(frozen && marked);'],
    ['moved census passes as clean', 'return unchanged && !(frozen && marked);', 'return !(frozen && marked);'],
    ['unknown lot is clean', 'return marked || !bornKnown;', 'return marked;'],
    ['NPC marks a lot dirty', 'public static bool MarksDirty(bool simPlayerScope) { return simPlayerScope; }', 'public static bool MarksDirty(bool simPlayerScope) { return true; }'],
    ['household does not mark', 'public static bool MarksDirty(bool simPlayerScope) { return simPlayerScope; }', 'public static bool MarksDirty(bool simPlayerScope) { return false; }'],
    ['Build/Buy marks with the switch off', 'return on && buildBuyActive;', 'return buildBuyActive;'],
    ['Build/Buy never marks', 'return on && buildBuyActive;', 'return false;'],
    ['Edit Town marks with the switch off', 'return on && lotKnown && changed;', 'return lotKnown && changed;'],
    ['Edit Town marks an unknown lot', 'return on && lotKnown && changed;', 'return on && changed;'],
    ['Edit Town marks without a change', 'return on && lotKnown && changed;', 'return on && lotKnown;'],
    ['Edit Town never marks', 'return on && lotKnown && changed;', 'return false;'],
    ['path word swapped', 'return same ? "clean" : "dirty";', 'return same ? "dirty" : "clean";'],
    ['first step skipped on a tight budget', 'return stepsRun == 0 || elapsedUs < budgetUs;', 'return elapsedUs < budgetUs;'],
    ['budget ignored', 'return stepsRun == 0 || elapsedUs < budgetUs;', 'return true;'],
    ['budget boundary', 'return stepsRun == 0 || elapsedUs < budgetUs;', 'return stepsRun == 0 || elapsedUs <= budgetUs;'],
    ['one step a call', 'return stepsRun == 0 || elapsedUs < budgetUs;', 'return stepsRun == 0;'],
    ['budget 20 ms', 'kFBudgetUs = 5000L', 'kFBudgetUs = 20000L'],
    ['cancel never read', 'cancelWhy = cancel == null ? null : cancel();', 'cancelWhy = null;'],
    ['cancel read after the step', 'cancelWhy = cancel == null ? null : cancel();\n                if (cancelWhy != null) return kRunCancel;\n                steps++;\n                if (!it.MoveNext()) return kRunDone;', 'steps++;\n                if (!it.MoveNext()) return kRunDone;\n                cancelWhy = cancel == null ? null : cancel();\n                if (cancelWhy != null) return kRunCancel;'],
    ['steps not counted', 'steps++;\n                if (!it.MoveNext())', 'if (!it.MoveNext())'],
    ['done reported as more', 'if (!it.MoveNext()) return kRunDone;', 'if (!it.MoveNext()) return kRunMore;'],
    ['yield false ignored (docs/416)', 'if (!it.Current) return kRunMore;', ''],
    ['yield true ends the step (docs/416)', 'if (!it.Current) return kRunMore;', 'if (it.Current) return kRunMore;'],
    ['count change passes', 'if (census.Count != now.Count) return false;', ''],
    ['id change passes', 'if (census[i] != now[i]) return false;', ''],
    ['global release adds dt to the drop', 'return (toDrop ? 0 : (dtTicks > 0 ? dtTicks : 0)) - holdTicks;', 'return (dtTicks > 0 ? dtTicks : 0) - holdTicks;'],
    ['global cancel loses dt', 'return (toDrop ? 0 : (dtTicks > 0 ? dtTicks : 0)) - holdTicks;', 'return -holdTicks;'],
    ['global negative dt', 'return (toDrop ? 0 : (dtTicks > 0 ? dtTicks : 0)) - holdTicks;', 'return (toDrop ? 0 : dtTicks) - holdTicks;'],
    ['global hold 1 hour', 'kGlobalHoldTicks = 86400000L', 'kGlobalHoldTicks = 3600000L'],
    ['npc reader ignores the freeze', 'return clouded || frozen;', 'return clouded;'],
    ['npc reader only frozen', 'return clouded || frozen;', 'return frozen;'],
    ['game destroy ignored', 'found.Add(id);', ''],
    ['ours counted as game', 'if (f != 0 || !c.ContainsKey(id)', 'if (f < 0 || !c.ContainsKey(id)'],
    ['non-census counted as game', '|| !c.ContainsKey(id) ||', '||'],
    ['game id found twice', '|| found.Contains(id)) continue;', ') continue;'],
    ['gone record ignored', 'if (f < 0 || id == 0) return false;', 'if (id == 0) return false;'],
    ['id 0 record ignored', 'if (f < 0 || id == 0) return false;', 'if (f < 0) return false;'],
    ['ring window one too long', 'for (int q = from; q < head; q++)', 'for (int q = from; q <= head; q++)'],
    ['ring window starts one late', 'for (int q = from; q < head; q++)', 'for (int q = from + 1; q < head; q++)'],
    ['game destroy is not a FAIL', 'r.Ok = r.Missing.Count == 0 && r.Extra.Count == 0 && r.Game.Count == 0;', 'r.Ok = r.Missing.Count == 0 && r.Extra.Count == 0;'],
    ['game list takes non-census ids', 'if (c.ContainsKey(id) && !r.Game.Contains(id)) r.Game.Add(id);', 'if (!r.Game.Contains(id)) r.Game.Add(id);'],
    ['game list repeats an id', 'if (c.ContainsKey(id) && !r.Game.Contains(id)) r.Game.Add(id);', 'if (c.ContainsKey(id)) r.Game.Add(id);'],
    ['game line starts as a continuation', 'Split(used ? cont : first, cont, "game-destroyed", r.Game)', 'Split(cont, cont, "game-destroyed", r.Game)'],
    ['game line never written', 'if (r.Game.Count > 0) r.Lines.AddRange(', 'if (false) r.Lines.AddRange('],
    ['extra line reuses the first line', 'Split(used ? cont : first, cont, "extra", r.Extra)', 'Split(first, cont, "extra", r.Extra)'],
    ['arrive at step 0', 'kArriveAfterSteps = 1;', 'kArriveAfterSteps = 0;'],
    ['arrive after 3 steps', 'kArriveAfterSteps = 1;', 'kArriveAfterSteps = 3;'],
    ['arrive when nothing pending', 'return pending && stepsRun >= kArriveAfterSteps;', 'return stepsRun >= kArriveAfterSteps;'],
    ['arrive kinds swapped', 'a == "npc" ? kArriveNpc : a == "household" ? kArriveHousehold', 'a == "npc" ? kArriveHousehold : a == "household" ? kArriveNpc'],
    ['arrive unknown kind is an NPC', ': kArriveNone; }', ': kArriveNpc; }'],
    ['arrive line phase swapped', '(inF ? "F" : "D")', '(inF ? "D" : "F")'],
    ['arrive line without the gate', '" gate=" + gate;', '" gate=x";'],
    ['cascade forgiven before the drop start', 'if (q >= seq0 && cascade != null && cascade(id)) continue;', 'if (cascade != null && cascade(id)) continue;'],
    ['cascade never forgiven', 'if (q >= seq0 && cascade != null && cascade(id)) continue;', ''],
    ['everything after the drop start forgiven', 'if (q >= seq0 && cascade != null && cascade(id)) continue;', 'if (q >= seq0) continue;'],
    ['cascade kid without the Dispose frame', 'return linked && ownerDisposeOnStack;', 'return linked;'],
    ['cascade kid without the owner link', 'return linked && ownerDisposeOnStack;', 'return ownerDisposeOnStack;'],
    ['seq0 boundary off by one', 'q >= seq0 && cascade', 'q > seq0 && cascade'],
    ['O1-a unknown passes', 'return vals[i] == 1 ? reasons[i] : unknownReason;', 'if (vals[i] != 1) continue; return reasons[i];'],
    ['O1-a never refuses', 'if (vals[i] == 0) continue;', 'continue;'],
    ['O1-a last refusal wins', 'for (int i = 0; i < vals.Length; i++)\n            {\n                if (vals[i] == 0) continue;', 'for (int i = vals.Length - 1; i >= 0; i--)\n            {\n                if (vals[i] == 0) continue;'],
    ['O1-b situation ignored', 'return linkedActorHousehold || situationHousehold || unknown;', 'return linkedActorHousehold || unknown;'],
    ['O1-b unknown not household', 'return linkedActorHousehold || situationHousehold || unknown;', 'return linkedActorHousehold || situationHousehold;'],
    ['O1-b linked ignored', 'return linkedActorHousehold || situationHousehold || unknown;', 'return situationHousehold || unknown;'],
    ['O1-c clouded noted', 'return frozen && !clouded;', 'return frozen;'],
    ['O1-c unfrozen noted', 'return frozen && !clouded;', 'return !clouded;'],
    ['O3-a spaces kept', "char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '-'", "char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == ' ' ? ch : '-'"],
    ['O3-a no prefix', 'new StringBuilder("first")', 'new StringBuilder()'],
    ['O3-a no cap', 'return b.Length > 60 ? b.ToString(0, 60) : b.ToString();', 'return b.ToString();'],
    ['O4 any period', 'periodTicks % ticksPerDay == 0', 'true'],
    ['O4 non-repeating kept', 'return repeating && periodTicks > 0', 'return periodTicks > 0'],
    ['O4 zero period', 'periodTicks > 0 && ticksPerDay > 0', 'ticksPerDay > 0'],
    ['O4 day handle shifted', 'return dayPeriod ? ticks - dtPart : ticks;', 'return ticks;'],
    ['O4 every handle unshifted', 'return dayPeriod ? ticks - dtPart : ticks;', 'return ticks - dtPart;'],
    ['O3-b kill goes to found', 'if (q >= seq0 && killD != null) { if (!killD.Contains(id)) killD.Add(id); continue; }', ''],
    ['O3-b kill before the drop start', 'if (q >= seq0 && killD != null)', 'if (killD != null)'],
    ['O3-b kill id twice', 'if (!killD.Contains(id)) killD.Add(id);', 'killD.Add(id);'],
    ['O3-b kill line name', '"kill-after-pagein"', '"kill"'],
    ['O4 unseen handle shifted', 'if (!known) return 0;', ''],
    ['O4 handle from the freeze only', 'startTicks > freezeTicks ? startTicks : freezeTicks', 'freezeTicks'],
    ['O4 handle from its start only', 'startTicks > freezeTicks ? startTicks : freezeTicks', 'startTicks'],
    ['cascade pre-pass off', 'return frozen && next < count;', 'return false;'],
    ['cascade pre-pass every slice', 'return frozen && next < count;', 'return frozen;'],
    ['cascade pre-pass budget ignored', 'if (now() - t0 >= budgetUs) break;', ''],
    ['cascade pre-pass restarts at 0', 'public static int NoteSlice(int count, int next, long t0, long budgetUs, FNow now, FVisit note)\n        {\n', 'public static int NoteSlice(int count, int next, long t0, long budgetUs, FNow now, FVisit note)\n        {\n            next = 0;\n'],
    ['cascade pre-pass checks the budget first', 'note(next); next++;\n                if (now() - t0 >= budgetUs) break;', 'if (now() - t0 >= budgetUs) break;\n                note(next); next++;'],
    ['cascade unfinished pass destroys', 'return !done || usedUs >= budgetUs;', 'return usedUs >= budgetUs;'],
    ['cascade pass over budget destroys', 'return !done || usedUs >= budgetUs;', 'return !done;'],
    ['cascade first owner only', 'if (l.Count < max && !l.Contains(ownerType)) l.Add(ownerType);', ''],
    ['cascade owner cap ignored', 'if (l.Count < max && !l.Contains(ownerType))', 'if (!l.Contains(ownerType))'],
    ['cascade kid counted on every note', 'l.Add(ownerType);\n            return false;', 'l.Add(ownerType);\n            return true;'],
    ['cascade first owner checked only', 'foreach (T t in owners) if (onStack(t)) return true;', 'if (owners.Count > 0 && onStack(owners[0])) return true;'],
    ['cascade null owners', 'if (owners == null) return false;', ''],
    ['O2 threaded ignored', 'return threaded || ResetExcluded(typeAndBaseNames);', 'return ResetExcluded(typeAndBaseNames);'],
    ['O2 every object threaded', 'return threaded || ResetExcluded(typeAndBaseNames);', 'return true;'],
  ];
  let caught = 0, total = 0;
  for (const [n, a, b] of cm) {
    total++;
    if (!core.includes(a)) { fail('mutant anchor missing: ' + n); continue; }
    const r = runCore(core.replace(a, b), 'm' + total, true);
    if (r.ok) fail('core mutant survived: ' + n); else { caught++; console.log('mutant caught: ' + n); }
  }
  const wm: [string, string, string, string][] = [
    ['CloudedFrozenPageOut.cs', 'Hook A reads the household exemption never', 'FarLotExempt(LotManager.GetLot(id))', 'false'],
    ['FarHold.cs', 'Hook A after the farhold gate', 'if (sFpoId != 0 && FpoSkip(this)) return;   // docs/399: the frozen re-cloud lot, before the farhold switch gate\n                if (FarHoldCore.Lots != 0 && (sFhOn || sFhShadow) && FhSkip(this)) return;', 'if (FarHoldCore.Lots != 0 && (sFhOn || sFhShadow) && FhSkip(this)) return;\n                if (sFpoId != 0 && FpoSkip(this)) return;'],
    ['CloudedVenues.cs', 'RunHook never refuses', 'if (FpoGate(vl, ii.InstanceActor as Sim, ii, true)) return false; ', ''],
    ['CloudedVenues.cs', 'InsertHook never refuses', 'if (VgInsert(entry, vl)) return false; ', ''],
    ['CloudedVenues.cs', 'InsertHook refuses after the flush', 'if (VgInsert(entry, vl)) return false; RcSliceFlushLot(vl, "queue");', 'RcSliceFlushLot(vl, "queue"); if (VgInsert(entry, vl)) return false;'],
    ['CloudedFrozenPageOut.cs', 'gate refuses household', 'bool hh = IsPlayerSim(actor);', 'bool hh = !IsPlayerSim(actor);'],
    ['CloudedFrozenPageOut.cs', 'freeze starts after the body', 'bool frozen = FpoBegin(id);\n            if (frozen && sliced)', 'bool frozen = false;\n            if (frozen && sliced)'],
    ['CloudedFrozenPageOut.cs', 'an exempt lot is frozen', 'if (lot == null || FarLotExempt(lot)) return false;', 'if (lot == null) return false;'],
    ['CloudedFrozenPageOut.cs', 'freeze without Hook A', 'if (!sFhIn) {', 'if (false) {'],
    ['CloudedFrozenPageOut.cs', 'switch alone freezes', 'Instantiator.kCloudedFrozenPageOut && RecloudOn()', 'Instantiator.kCloudedFrozenPageOut'],
    ['CloudedFrozenPageOut.cs', 'release without shift', 'lot.AlarmManager.UpdateAlarmTime((AlarmHandle)h, SimClock.ConvertFromTicks(hd, TimeUnit.Minutes), TimeUnit.Minutes)', 'hd++'],
    ['CloudedFrozenPageOut.cs', 'release unguarded', 'if (!FpoFrozen(id)) return;\n            if (sFpoArriveWho != 0)', 'if (sFpoArriveWho != 0)'],
    ['CloudedRecloud.cs', 'end check dropped', 'fpoBad = FpoEnd(s, left);', 'fpoBad = false;'],
    ['CloudedRecloud.cs', 'end check fail ignored', 'left != 0 || fpoBad)', 'left != 0)'],
    ['CloudedRecloud.cs', 'OutT = now', 'FrozenPageOutCore.OutClock(FpoFrozen(id), sFpoTicks,', 'FrozenPageOutCore.OutClock(false, sFpoTicks,'],
    ['CloudedRecloud.cs', 'cap gate removed', 'if (fw != null) { RcSliceFlush(s.Id, fw); return; }', ''],
    ['CloudedRecloud.cs', 'slice throw keeps the freeze', 'sRcDamaged = true; RcDropThrew(s, x); FpoRelease(s.Id); r = "recloud: FAIL slice threw ', 'sRcDamaged = true; RcDropThrew(s, x); r = "recloud: FAIL slice threw '],
    ['CloudedRecloud.cs', 'world reset keeps the freeze', 'FpoReset(); sRcLots.Clear();', 'sRcLots.Clear();'],
    ['Instantiator.cs', 'switch default off', 'kCloudedFrozenPageOut = true;', 'kCloudedFrozenPageOut = false;'],
    ['CloudedRecloud.cs', 'census guard dropped', 'if (!FrozenPageOutCore.SameIds(vector, now))', 'if (false)'],
    ['CloudedRecloud.cs', 'RcStep never drives F', 'r = inF ? FpoFDrive() : RcRun(op);', 'r = RcRun(op);'],
    ['CloudedRecloud.cs', 'job dropped while F pends', 'if (sRcSlice == null && sFpoIt == null) sRcJob = null;', 'if (sRcSlice == null) sRcJob = null;'],
    ['CloudedRecloud.cs', 'flush lot does not cancel F', 'FpoFCancel(l.LotId, why); if (sRcSlice', 'if (sRcSlice'],
    ['CloudedRecloud.cs', 'flush any does not cancel F', 'if (sFpoIt != null) FpoFCancel(sFpoItId, why); if (sRcSlice', 'if (sRcSlice'],
    ['CloudedRecloud.cs', 'Global release after AcCapture', 'if (why == null) FpoGlobalRelease(id, true);', ''],
    ['CloudedRecloud.cs', 'Global hold dropped', 'if (stepped) { FpoGlobalHold(vector); yield return true; }', 'if (stepped) { yield return true; }'],
    ['CloudedRecloud.cs', 'RcOutBody steps', 'RcOutTry(id, sliced, ans, false)', 'RcOutTry(id, sliced, ans, true)'],
    ['CloudedRecloud.cs', 'RcOutTry never steps', 'RcOutIter(id, sliced, ans, stepped)', 'RcOutIter(id, sliced, ans, false)'],
    ['CloudedRecloud.cs', 'reset step dropped', 'IEnumerator<bool> rs = FpoResetIter(lot, vector, rw, rn);', 'IEnumerator<bool> rs = new List<bool>().GetEnumerator();'],
    ['CloudedRecloud.cs', 'reset step on the one-call path', 'if (stepped)\n            {\n                // F step 6', 'if (true)\n            {\n                // F step 6'],
    ['CloudedRecloud.cs', 'reset step own yield dropped', 'while (rs.MoveNext()) yield return true;', 'while (rs.MoveNext()) { }'],
    ['CloudedRecloud.cs', 'reset refusal ignored', 'if (rw[0] != null)', 'if (false)'],
    ['CloudedRecloud.cs', 'census not read again after a reset', 'if (rn[0] > 0) { vector.Clear();', 'if (false) { vector.Clear();'],
    ['CloudedRecloud.cs', 'rehold dropped', 'if (stepped) FpoGlobalRehold(id);', ''],
    ['CloudedRecloud.cs', 'rehold on the one-call path', 'if (stepped) FpoGlobalRehold(id);', 'FpoGlobalRehold(id);'],
    ['CloudedFrozenPageOut.cs', 'drop end loses the frozen time', 'else if (sFpoHeldState == 1) FpoGlobalShift(FrozenPageOutCore.GlobalRelease(dt, FrozenPageOutCore.kGlobalHoldTicks, false), dtPart);', 'else if (sFpoHeldState == 1) FpoGlobalShift(-FrozenPageOutCore.kGlobalHoldTicks);'],
    ['CloudedFrozenPageOut.cs', 'rehold without a release', 'if (sFpoHeldState != 2 || !FpoFrozen(id)) return;\n            try { FpoGlobalShift(FrozenPageOutCore.kGlobalHoldTicks);', 'if (!FpoFrozen(id)) return;\n            try { FpoGlobalShift(FrozenPageOutCore.kGlobalHoldTicks);'],
    ['CloudedFrozenPageOut.cs', 'household user not refused', 'if (IsPlayerSim(u)) { c[kFpo + 22]++; return FrozenPageOutCore.HouseholdUser(g.GetType().Name); }', 'if (false) { c[kFpo + 22]++; return FrozenPageOutCore.HouseholdUser(g.GetType().Name); }'],
    ['CloudedFrozenPageOut.cs', 'household user refused only after the cancel', 'foreach (Sim u in FpoUsers(g)) if (IsPlayerSim(u)) { c[kFpo + 22]++; return FrozenPageOutCore.HouseholdUser(g.GetType().Name); }   // household / selected / unknown scope: no reset, no cancel', ''],
    ['CloudedFrozenPageOut.cs', 'household user treated as NPC', 'FrozenPageOutCore.UserStep(false, !TownieUnseen(u, null)', 'FrozenPageOutCore.UserStep(IsPlayerSim(u) && false, !TownieUnseen(u, null)'],
    ['CloudedFrozenPageOut.cs', 'exclusion list unused', 'if (FrozenPageOutCore.ResetExcluded(FpoTypeNames(g), thr)) {', 'if (false) {'],
    ['CloudedFrozenPageOut.cs', 'exclusion before the user wait', 'if (wait > 0) return FrozenPageOutCore.UsersWait(wait);', ''],
    ['CloudedFrozenPageOut.cs', 'Sims are reset objects', 'g == null || g is Sim || g.HasBeenDestroyed || !FpoBusy(g)', 'g == null || g.HasBeenDestroyed || !FpoBusy(g)'],
    ['CloudedFrozenPageOut.cs', 'idle objects reset', 'g == null || g is Sim || g.HasBeenDestroyed || !FpoBusy(g)', 'g == null || g is Sim || g.HasBeenDestroyed'],
    ['CloudedFrozenPageOut.cs', 'reset without the scan list', 'foreach (GameObject g in todo)\n            {\n                if (g.HasBeenDestroyed) continue;', 'foreach (GameObject g in new List<GameObject>())\n            {\n                if (g.HasBeenDestroyed) continue;'],
    ['CloudedFrozenPageOut.cs', 'post count ignored', 'if (!FrozenPageOutCore.PostCount(before, after))', 'if (false)'],
    ['CloudedFrozenPageOut.cs', 'still-busy check ignored', 'if (!g.HasBeenDestroyed && FpoBusy(g)) { why[0] = FrozenPageOutCore.StillBusy', 'if (false) { why[0] = FrozenPageOutCore.StillBusy'],
    ['CloudedFrozenPageOut.cs', 'scan without own yield', 'yield return true;\n            if (refuse != null)', 'if (refuse != null)'],
    ['CloudedFrozenPageOut.cs', 'scan throw ignored', 'catch (Exception x) { refuse = "frozen: reset scan threw', 'catch (Exception x) { refuse = null; string dropped = "frozen: reset scan threw'],
    ['CloudedArrive.cs', 'arrive does not see F', 'RcSlicing(id) || FpoFrozen(id) || (sRcJob', 'RcSlicing(id) || (sRcJob'],
    ['CloudedTeleportGate.cs', 'tpgate does not see F', 'RcSlicing(id) || FpoFrozen(id) || (sRcJob', 'RcSlicing(id) || (sRcJob'],
    ['CloudedFrozenPageOut.cs', 'a household arrival waits unless the job is the trigger\'s', 'if (!player && !RtOurs(lot.LotId)) return false;', 'if (!RtOurs(lot.LotId)) return false;'],
    ['CloudedFrozenPageOut.cs', 'an NPC ends F of any job', 'if (!player && !RtOurs(lot.LotId)) return false;', ''],
    ['CloudedFrozenPageOut.cs', 'a household arrival is not seen as one', 'bool player = IsPlayerSim(sim);\n            if (!player && !RtOurs', 'bool player = false;\n            if (!player && !RtOurs'],
    ['CloudedTeleportGate.cs', 'teleport household waits for F', 'if (FpoArriveCancel(lot, sim)) st = TgState(lot);', ''],
    ['CloudedFrozenPageOut.cs', 'F cancel ignores the household exemption', 'if (FarLotExempt(lot)) return "household";', ''],
    ['CloudedFrozenPageOut.cs', 'F cancel ignores a save', 'if (sSaveBarrier || SaveInProgress()) return "save";', ''],
    ['CloudedFrozenPageOut.cs', 'F cancel ignores the cap', 'return "off";\n            if (FrozenPageOutCore.TimedOut(sFpoUs, CbNowUs())) return "frozen-timeout";', 'return "off";'],
    ['CloudedFrozenPageOut.cs', 'F budget 1 s', 'RtBudget(id, FrozenPageOutCore.kFBudgetUs)', 'RtBudget(id, 1000000L)'],
    ['CloudedFrozenPageOut.cs', 'sliced op not stepped', 'if (frozen && sliced)', 'if (false)'],
    ['CloudedFrozenPageOut.cs', 'reactions skipped for a household lot', 'sFpoId != lot.LotId || FarLotExempt(lot)) return false;', 'sFpoId != lot.LotId) return false;'],
    ['CloudedFrozenPageOut.cs', 'reactions skip every lot', 'sFpoId != lot.LotId || FarLotExempt(lot)) return false;', 'FarLotExempt(lot)) return false;'],
    ['CloudedFrozenPageOut.cs', 'Global hold takes Sims', 'owner == null || owner is Sim || ', 'owner == null || '],
    ['CloudedFrozenPageOut.cs', 'Global hold takes cleared timers', ' || ((byte)sCxData.GetValue(t) & 0x20) != 0', ''],
    ['CloudedFrozenPageOut.cs', 'Global end skipped', 'FpoGlobalEnd(dt, dropped);', ''],
    ['CloudedFrozenPageOut.cs', 'late cancel ignored', 'string late = sFpoCancelWhy; sFpoCancelWhy = null;', 'string late = null; sFpoCancelWhy = null;'],
    ['CloudedFrozenPageOut.cs', 'npc reader plain HpClouded', 'return FrozenPageOutCore.NpcClouded(cl, fr);', 'return cl;'],
    ['FarObj.cs', 'reactions never skipped', '{ if (FpoReactSkip((Lot)(object)this)) return;', '{'],
    ['CloudedSpawnGate.cs', 'spawn gate ignores the freeze', 'HpCloudedNpc(lot)', 'HpClouded(lot)'],
    ['CloudedFrozenPageOut.cs', 'S4 ring head not taken', 'sFpoRing0 = CloudedIc.DestroyRec(0, 0);   //', 'sFpoRing0 = -1;   //'],
    ['CloudedFrozenPageOut.cs', 'S4 end check ignores game destroys', 'EndCheck(id, census, remain, game);', 'EndCheck(id, census, remain, null);'],
    ['CloudedFrozenPageOut.cs', 'S4 game FAIL not counted', 'c[kFpo + 28] += game.Count;', ''],
    ['CloudedFrozenPageOut.cs', 'S4 overran ring is a FAIL', 'PatchCounters()[kFpo + 29]++;\n            DiagLine("recloud: frozen-check lot=0x" + id.ToString("X16") + " ring overran from=" + sFpoRing0 + " head=" + head + " (game destroys not checked)");\n            return null;', 'PatchCounters()[kFpo + 29]++;\n            return new List<ulong> { id };'],
    ['CloudedFrozenPageOut.cs', 'S4 ring window not intact-checked', 'RecloudCore.RingIntact(sFpoRing0, head, CloudedIc.DestroyRec(3, 0)) && ', ''],
    ['CloudedFrozenPageOut.cs', 'S4 game scan from now not the freeze', 'GameCensus(sFpoRing0, seq0, head,', 'GameCensus(head, seq0, head,'],
    ['CloudedFrozenPageOut.cs', 'S4 arrival before the first step only', 'ArriveDue(true, sFpoArriveSteps++)) FpoArriveRun(true);', 'ArriveDue(true, sFpoArriveSteps++ + 1)) FpoArriveRun(true);'],
    ['CloudedFrozenPageOut.cs', 'S4 arrival after the cancel read', 'if (sFpoArriveWho != 0 && FrozenPageOutCore.ArriveDue(true, sFpoArriveSteps++)) FpoArriveRun(true);', ''],
    ['CloudedFrozenPageOut.cs', 'S4 farrive without the switch', 'if (!FpoOn()) return "recloud: REFUSED farrive', 'if (false) return "recloud: REFUSED farrive'],
    ['CloudedFrozenPageOut.cs', 'S4 household arrival picks an NPC', 'who == FrozenPageOutCore.kArriveHousehold ? Sim.ActiveActor : TgPickNpc(id)', 'TgPickNpc(id)'],
    ['CloudedFrozenPageOut.cs', 'S4 arrival gate not asked', 'string gate = TpGateCore.Name(TgHold(sim, lot, "farrive"));', 'string gate = "none";'],
    ['CloudedFrozenPageOut.cs', 'S4 pending arrival kept after the release', 'if (sFpoArriveWho != 0) { DiagLine("recloud: farrive lot=0x" + id.ToString("X16") + " not fired (the op ended first)"); sFpoArriveWho = 0; }', ''],
    ['CloudedRecloud.cs', 'S4 no D fallback', 'if (sFpoArriveWho != 0 && FpoFrozen(s.Id)) FpoArriveRun(false);', ''],
    ['CloudedRecloud.cs', 'S5 same flag not from FpoSame', 'bool same = FpoSame(id, RecloudCore.Unchanged(before, born, kept.Count));', 'bool same = RecloudCore.Unchanged(before, born, kept.Count);'],
    ['CloudedFrozenPageOut.cs', 'S5 mark ignored at the write', 'FrozenPageOutCore.SameFlag(true, marked, unchanged)', 'FrozenPageOutCore.SameFlag(true, false, unchanged)'],
    ['CloudedFrozenPageOut.cs', 'S5 path line never logged', 'DiagLine(FrozenPageOutCore.PathLine(id, same));', ''],
    ['CloudedFrozenPageOut.cs', 'S5 path guessed at the freeze', 'c[kFpo]++;\n', 'c[kFpo]++; DiagLine(FrozenPageOutCore.PathLine(id, false));\n'],
    ['CloudedFrozenPageOut.cs', 'S5 marks cleared never', 'static void FpoReset() { sFpoDirty.Clear();', 'static void FpoReset() {'],
    ['CloudedRecloud.cs', 'S5 quit keeps the marks', 'sFpoDirty.Clear(); sRcLots.Clear(); sRcStereoOff.Clear(); sRcBorn.Clear(); RkWorldReset();', 'sRcLots.Clear(); sRcStereoOff.Clear(); sRcBorn.Clear(); RkWorldReset();'],
    ['CloudedFrozenPageOut.cs', 'S5 arrival marks an NPC', 'MarksDirty(IsPlayerSim(sim))) FpoMarkDirty(lot, 32)', 'MarksDirty(true)) FpoMarkDirty(lot, 32)'],
    ['CloudedFrozenPageOut.cs', 'S5 interaction marks an NPC', 'MarksDirty(IsPlayerSim(actor))) FpoMarkDirty(lot, 33)', 'MarksDirty(true)) FpoMarkDirty(lot, 33)'],
    ['CloudedFrozenPageOut.cs', 'S5 mark with the switch off', 'if (lot == null || !Instantiator.kCloudedFrozenPageOut) return;', 'if (lot == null) return;'],
    ['CloudedFrozenPageOut.cs', 'S5 Build/Buy marks the wrong lot', 'FpoMarkDirty(LotManager.ActiveLot, 34);', 'FpoMarkDirty(null, 34);'],
    ['CloudedFrozenPageOut.cs', 'S6 Edit Town open marks the active lot', 'BuildMarks(Instantiator.kCloudedFrozenPageOut, GameStates.IsBuildBuyLikeState)', 'BuildMarks(Instantiator.kCloudedFrozenPageOut, GameStates.IsBuildBuyLikeState || GameStates.IsEditTownState)'],
    ['CloudedFrozenPageOut.cs', 'S6 Edit Town mark ignores the switch', 'EditTownMarks(Instantiator.kCloudedFrozenPageOut, lot != null, true)', 'EditTownMarks(true, lot != null, true)'],
    ['CloudedFrozenPageOut.cs', 'S6 place hook missing', 'Patch(sFpoEtModel, "EndPlaceLotContents", typeof(FpoEtHook), "EndPlaceHook", "EndPlaceOrig");', ''],
    ['CloudedFrozenPageOut.cs', 'S6 move hook missing', 'Patch(sFpoEtModel, "EndMoveRotateLotContents", typeof(FpoEtHook), "EndMoveHook", "EndMoveOrig");', ''],
    ['CloudedFrozenPageOut.cs', 'S6 bulldoze hook missing', 'Patch(sFpoBinCommon, "BulldozeLot", new Type[] { typeof(Lot), typeof(bool), typeof(bool) }, typeof(FpoEtBin), "BulldozeHook", "BulldozeOrig");', ''],
    ['CloudedFrozenPageOut.cs', 'S6 place marks after the original', 'try { FpoEtMarkPlacement(this, false); } catch (Exception) { } EndPlaceOrig();', 'EndPlaceOrig(); try { FpoEtMarkPlacement(this, false); } catch (Exception) { }'],
    ['CloudedFrozenPageOut.cs', 'S6 lot type marks a failed change', 'if (ok) { try { FpoEtMark(LotManager.GetLot(lotId)); }', 'if (true) { try { FpoEtMark(LotManager.GetLot(lotId)); }'],
    ['CloudedFrozenPageOut.cs', 'S6 move source not marked', 'object info = source ? FpoEtGet(model, "mPlacementInfo") : null;', 'object info = null;'],
    ['CloudedFrozenPageOut.cs', 'S6 bulldoze drops the original', 'BulldozeOrig(lot, bAllowDestruction, bRestartLotRenderer);\n            }', '}'],
    ['Fixes.cs', 'S6 Edit Town hooks not applied', 'ApplyFrozenEditTown();  //', '//'],
    ['CloudedVenues.cs', 'S5 arrival hook missing', 'try { FpoDirtyArrive((Sim)(object)this, lot); } catch (Exception) { }', ''],
    ['CloudedVenues.cs', 'S5 run hook missing', ' FpoDirtyRun(vl, ii.InstanceActor as Sim);', ''],
    ['CloudedBorn.cs', 'S5 poll missing', 'FpoDirtyPoll();', ''],
    ['CloudedFrozenPageOut.cs', 'S5 dirty op without the switch', 'ulong id;\n            if (!FpoOn()) return "recloud: REFUSED dirty', 'ulong id;\n            if (false) return "recloud: REFUSED dirty'],
    ['CloudedRecloud.cs', 'S5 dirty op not dispatched', 'if (op.StartsWith("recloud-dirty:")) return FpoDirtyOp(op.Substring(14));', ''],
    ['CloudedFrozenPageOut.cs', 'S5 mark removed again', 'static bool FpoSame(ulong id, bool unchanged)\n        {', 'static bool FpoSame(ulong id, bool unchanged)\n        {\n            sFpoDirty.Remove(id);'],
    ['CloudedRecloud.cs', 'S4a kids not noted', 'if (fz) FpoOwnNote(g);', ''],
    ['DeadRefsPerLot.cs', 'S4a hook not wired', 'if (sFpoOwn.Count > 0 && id != 0) FpoCascadeSeen(id);', ''],
    ['CloudedFrozenPageOut.cs', 'S4a Dispose frame not required', 'CascadeKid(true, FpoDisposeOnStack(owners))', 'CascadeKid(true, true)'],
    ['CloudedFrozenPageOut.cs', 'S4a any type Dispose', 'return dt.IsAssignableFrom(o);', 'return true;'],
    ['CloudedFrozenPageOut.cs', 'S4a base chain frame counts', ' || dt == typeof(GameObject) || dt.Name == "ScriptObject") continue;', ') continue;'],
    ['CloudedFrozenPageOut.cs', 'S4a every record forgiven', 'if (!sFpoCasc.ContainsKey(id)) return false;', ''],
    ['CloudedFrozenPageOut.cs', 'S4a ring-off forgives all', 's.RingOn ? s.Seq0 : int.MaxValue', 's.Seq0'],
    ['CloudedFrozenPageOut.cs', 'S4a notes kept after the release', 'sFpoId = 0; sFpoOwn.Clear(); sFpoCasc.Clear();', 'sFpoId = 0;'],
    ['CloudedFrozenPageOut.cs', 'S4a notes kept at the freeze', 'sFpoOwn.Clear(); sFpoCasc.Clear(); sFpoSpawnRe.Clear(); sFpoId = id;', 'sFpoSpawnRe.Clear(); sFpoId = id;'],
    ['CloudedRecloud.cs', 'O1-a pre-decide removed', 'pre = RcPreDecide(lot, vector); if (pre == null', 'if (pre == null'],
    ['CloudedRecloud.cs', 'O1-a throw goes on', 'catch (Exception x) { pre = "check threw " + x.GetType().Name + " (unknown scope)"; }', 'catch (Exception) { }'],
    ['CloudedRecloud.cs', 'O1-a held not read', ', CldHeld(lot, Household.ActiveHousehold, false) },', ' },'],
    ['CloudedRecloud.cs', 'O1-a household near not read', 'f.HouseholdNear, f.SelectedNear, CldHeld', 'f.SelectedNear, CldHeld'],
    ['CloudedFrozenPageOut.cs', 'O1-b linked not asked', 'if (!hh && FpoOn() && HhLinkedNpc(actor, ii))', 'if (false)'],
    ['PlayerSims.cs', 'O1-b throw refuses', 'catch (Exception) { return FrozenPageOutCore.Linked(false, false, true); }', 'catch (Exception) { return false; }'],
    ['PlayerSims.cs', 'O1-b situations not read', 'HhInSituation(s, npc)', 'false'],
    ['CloudedSpawnGate.cs', 'O1-c pre-block not noted', 'SgBlockedAdd(lot, 0);\n                FpoSpawnNote(lot, sp);   // docs/399 sec. 10.2 O1-c: replayed if the freeze is cancelled\n                return true;', 'SgBlockedAdd(lot, 0);\n                return true;'],
    ['CloudedFrozenPageOut.cs', 'O1-c cancel not replayed', 'sFpoSpawnDue.AddRange(sFpoSpawnRe); sFpoSpawnRe.Clear();', 'sFpoSpawnRe.Clear();'],
    ['CloudedFrozenPageOut.cs', 'O1-c replay while paused', '!GameStates.IsLiveState || RcPaused()', '!GameStates.IsLiveState'],
    ['CloudedBorn.cs', 'O1-c replay not ticked', 'FpoDirtyPoll(); FpoSpawnReplay();', 'FpoDirtyPoll();'],
    ['CloudedBorn.cs', 'O3-a CbFirst does not cancel', 'FpoFirst(lot, why);   //', '//'],
    ['CloudedFrozenPageOut.cs', 'O3-a FpoFirst any lot', 'if (lot == null || !FpoInF(lot.LotId)) return;\n            PatchCounters()[kFpoGap + 3]++;', 'if (lot == null) return;\n            PatchCounters()[kFpoGap + 3]++;'],
    ['CloudedFrozenPageOut.cs', 'O4 lot day handles shifted', 'if (FpoDayHandle(ts)) { PatchCounters()[kFpoGap + 4]++; continue; }', ''],
    ['CloudedFrozenPageOut.cs', 'O4 Global end without dt part', 'else if (sFpoHeldState == 2 && !dropped) FpoGlobalShift(dt, dtPart);', 'else if (sFpoHeldState == 2 && !dropped) FpoGlobalShift(dt);'],
    ['CloudedFrozenPageOut.cs', 'O2 threaded not passed', 'ResetExcluded(FpoTypeNames(g), thr)', 'ResetExcluded(FpoTypeNames(g), false)'],
    ['CloudedFrozenPageOut.cs', 'O2 throw not threaded', 'ScriptExecuteType.Threaded; } catch (Exception) { return true; }', 'ScriptExecuteType.Threaded; } catch (Exception) { return false; }'],
    ['CloudedFrozenPageOut.cs', 'O3-b kill not passed', 'census, FpoForgive, kill, found)', 'census, FpoForgive, null, found)'],
    ['CloudedFrozenPageOut.cs', 'O3-b kill not stored', 'sFpoKill[id] = kill;', ''],
    ['CloudedFrozenPageOut.cs', 'O3-b kills a Sim', 'g.HasBeenDestroyed || g is Sim)', 'g.HasBeenDestroyed)'],
    ['CloudedFrozenPageOut.cs', 'O3-b kill list kept', 'sFpoKill.Remove(lot);', ''],
    ['CloudedFrozenPageOut.cs', 'O3-b kill kept at world reset', 'sFpoKill.Clear(); sFpoLotH.Clear();', 'sFpoLotH.Clear();'],
    ['CloudedRecloud.cs', 'O3-b not applied at page-in', 'try { FpoKillAfterPageIn(k.Id); } finally', 'try { } finally'],
    ['CloudedRecloud.cs', 'O3-b save keeps a kill lot clouded', '!RecloudCore.SavePageIn(st) && !FpoKillPending(id)', '!RecloudCore.SavePageIn(st)'],
    ['CloudedFrozenPageOut.cs', 'O4 snapshot not at the freeze', 'sFpoLotH.Clear(); FpoLotSnap(id, sFpoTicks);', 'sFpoLotH.Clear();'],
    ['CloudedFrozenPageOut.cs', 'O4 snapshot not after F', 'sFpoRunning = false;\n            FpoLotSnap(id, SimClock.CurrentTicks);', 'sFpoRunning = false;'],
    ['CloudedRecloud.cs', 'O4 snapshot not after a slice', 'if (fz) FpoLotSnap(s.Id,', 'if (false) FpoLotSnap(s.Id,'],
    ['CloudedFrozenPageOut.cs', 'O4 release ignores the start', 'long hd = FrozenPageOutCore.HandleDt(now, sFpoTicks, known, st);', 'long hd = dt;'],
    ['CloudedRecloud.cs', 'cascade pre-pass not run', 'noteOnly = FpoOwnNoteSlice(s, t0, budgetUs);', 'noteOnly = false;'],
    ['CloudedRecloud.cs', 'cascade note-only slice destroys', 'while (!noteOnly && s.Next < n', 'while (s.Next < n'],
    ['CloudedFrozenPageOut.cs', 'cascade cursor not kept', 's.OwnNext = FrozenPageOutCore.NoteSlice(', 'FrozenPageOutCore.NoteSlice('],
    ['CloudedFrozenPageOut.cs', 'cascade dead object noted', 'if (g == null || g.HasBeenDestroyed) return; FpoOwnNote(g);', 'if (g == null) return; FpoOwnNote(g);'],
    ['CloudedFrozenPageOut.cs', 'cascade logged every slice', 'if (done)\n', 'if (true)\n'],
    ['CloudedFrozenPageOut.cs', 'cascade note slice ignores the budget', 'return FrozenPageOutCore.NoteOnly(done, CbNowUs() - t0, budgetUs);', 'return !done;'],
    ['CloudedFrozenPageOut.cs', 'cascade one owner checked', 'AnyOwner(owners, delegate (Type o)', 'AnyOwner(owners.GetRange(0, 1), delegate (Type o)'],
    ['CloudedFrozenPageOut.cs', 'cascade pre-pass not counted', 'PatchCounters()[kFpoGap2 + 4]++;', ''],
    ['CloudedFrozenPageOut.cs', 'O4 one day timer enough', 'if (!FrozenPageOutCore.DayPeriod(rep, per, day)) return false;', 'if (FrozenPageOutCore.DayPeriod(rep, per, day)) return true;'],
    ['CloudedRecloud.cs', 'S4 op not dispatched', 'if (op.StartsWith("recloud-farrive:")) return FpoArriveOp(op.Substring(16));', ''],
  ];
  for (const [file, n, a, b] of wm) {
    total++;
    if (!srcs[file].includes(a)) { fail('wiring mutant anchor missing: ' + n); continue; }
    const m = { ...srcs, [file]: srcs[file].replace(a, b) };
    if (pins(m, xml).length === 0) fail('wiring mutant survived: ' + n); else { caught++; console.log('mutant caught: ' + n); }
  }
  const xm = pins(srcs, xml.replace('<kCloudedFrozenPageOut value="True" />', '<kCloudedFrozenPageOut value="False" />')); total++;
  if (xm.length === 0) fail('mutant survived: XML default off'); else { caught++; console.log('mutant caught: XML default off'); }
  console.log(`mutants: ${caught}/${total} caught`);
}
if (bad) process.exit(1);
console.log('frozenpageout wiring ok');
