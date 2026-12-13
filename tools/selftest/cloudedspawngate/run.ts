// Offline self-check of the clouded spawn gate (mods/ts3fixes/src/CloudedSpawnGate*.cs, docs/370 §106).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedspawngate/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { existsSync, mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedspawngate-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CloudedSpawnGateTest.cs'), join(SRC, 'CloudedSpawnGateCore.cs')], { stdio: 'inherit' });
const text = execFileSync(exe, [], { encoding: 'utf8' });
process.stdout.write(text.split('\n').filter((l) => !l.startsWith('LINE ')).join('\n'));
const lines = text.split(/\r?\n/).filter((l) => l.startsWith('LINE ')).map((l) => l.slice(5));

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
const src = (f: string) => readFileSync(join(SRC, f), 'utf8');
const between = (s: string, a: string, b: string) => { const i = s.indexOf(a); return i < 0 ? '' : s.slice(i, s.indexOf(b, i + a.length)); };

// switch: default on, needs cloudedborn, in the tuning XML
if (!src('Instantiator.cs').includes('[Tunable] public static bool kCloudedSpawnGate = true;')) fail('kCloudedSpawnGate must exist, default on');
if (!readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kCloudedSpawnGate value="True" />')) fail('kCloudedSpawnGate missing from TUNING_XML');
const gate = src('CloudedSpawnGate.cs');
if (!gate.includes('Instantiator.kCloudedSpawnGate && ShortcutOn("cloudedborn")')) fail('gate must need cloudedborn');
// order on the born path: clear, then the mark census
const mark = between(src('CloudedBorn.cs'), 'static void CbMark()', 'static void CbDiag(');
const clr = mark.indexOf('SgClear(lot, markSp, "born");'), mk = mark.indexOf('CbStateMk(lot, lot.LotId, markSp, "mark")');
if (!(clr >= 0 && clr < mk)) fail('CbMark: SgClear must run right before the mark census');
// re-cloud: clear only once the lot will page out, then the census again, all before the page set and OutBegin
const rc = between(src('CloudedRecloud.cs'), 'static string RcOut(ulong id)', 'static Dictionary<object, bool> RcDeadOutside()');
const rclr = rc.search(/if \(why == null && SgClear\(lot, null, "recloud"\) > 0\)\s*\{\s*vector\.Clear\(\); before = RcCensus\(id, vector\);/);
if (!(rclr > rc.indexOf('CloudedCore.RecloudDecide(rf)') && rclr < rc.indexOf('RcPageSet(sHsKeepPort.ContainsKey(id) ? rkDrop : vector, kept, out why)') && rclr < rc.indexOf('CloudedIc.OutBegin('))) fail('RcOut: SgClear after the decision, before the page set and OutBegin');
// keep re-cloud: the drop list is read again from the fresh vector inside the SgClear block, and a lost kept object refuses before the page set
const keepOrder = (s: string) => {
  const at = s.indexOf('SgClear(lot, null, "recloud") > 0'), blk = at < 0 ? '' : s.slice(at, s.indexOf('List<RcKept> kept', at));
  const trim = blk.indexOf('RkTrim(id, vector);'), drop = blk.indexOf('rkDrop = CloudedCore.RecloudKeepDrop(vector, rkKept);');
  return trim > 0 && drop > trim && blk.indexOf('if (vector.Count - rkDrop.Count != rkKept.Count) why = ') > drop;
};
if (!keepOrder(rc)) fail('RcOut: rkDrop must be rebuilt after the SgClear census, with a refusal when a kept object is gone');
for (const cut of ['rkDrop = CloudedCore.RecloudKeepDrop(vector, rkKept);', 'if (vector.Count - rkDrop.Count != rkKept.Count) why = ']) {
  const i = rc.lastIndexOf(cut);   // the last one is the rebuild; the first build of rkDrop stays
  if (i < 0 || keepOrder(rc.slice(0, i) + rc.slice(i + cut.length))) fail('mutant not caught: ' + cut);
}
// enumeration (1207b): SgClear and the repro helper share SgSpawners (class + interface + per-lot queries); the interface-only query found no spawner in the repro run
const clearBody = between(gate, 'static int SgClear(', 'static ');
if (!clearBody.includes('in SgSpawners()') || clearBody.includes('GetObjects<ICauseEffectSpawner>')) fail('SgClear must enumerate through SgSpawners(), not the interface query alone');
const chk = src('CloudedSpawnGateCheck.cs');
if (!between(chk, 'static List<ObjectSpawner> SgSpawners()', 'static IDictionary SgSet(').includes('GetObjects<ObjectSpawner>()') || !chk.includes('lot.GetObjects<ObjectSpawner>()')) fail('SgSpawners must include the class query and every lot query');
// page-in line
if (!between(src('CloudedBorn.cs'), 'static bool CbPageIn(', 'static void CbWbdNote').includes('SgPagedIn(id);')) fail('CbPageIn: blocked-count line missing');
// the gate runs at every exit of the spawner placement hook (3 exits)
const hook = between(src('SpawnerMapTag79.cs'), 'public void PlaceHook(', 'public void PlaceOrig(');
if ((hook.match(/SgGate\(sp, ref retObj\);/g) ?? []).length !== 3) fail('PlaceHook: SgGate must run at all 3 exits');
// never during a page-in or its checks; never an inventory / held / Sim-linked spawn
if (!gate.includes('static bool SgOn() { return Instantiator.kCloudedSpawnGate && ShortcutOn("cloudedborn") && CbLive(); }')) fail('SgOn must need clouding live: CloudedNative is unregistered with Born=0 (docs/370 §113)');
if (!gate.includes('if (retObj == null || sCdOwn > 0 || !SgOn()) return;')) fail('SgGate must stand aside while a page-in or its checks run');
if (!gate.includes('CloudedSpawnGateCore.Clearable(g.InInventory, g.Parent != null, g.InUse, hh)') || !gate.includes('if (IsPlayerSim(s)) hh = true;') || gate.includes('HouseholdExempt(')) fail('SgClear must keep inventory / held / InUse / household-referenced spawns (IsPlayerSim: unknown = household, HouseholdToo never lifts a clear)');
if (!gate.includes('GetMethod("ClearSpawnedObjects"') || !gate.includes('if (!CloudedSpawnGateCore.ClearWhole(all, clear != null)) { kept += sn;')) fail('cause-effect spawners clear through EA ClearSpawnedObjects, only when every member passes');
if (!gate.includes('((Soil)g).GetPlant()')) fail('crystal-plant soil must go with its plant');
if (!gate.includes('SgExcluded(g)) return;')) fail('the gate must leave class C alone');
// class B (§105, Rodney 2026-12-07): same skips, cleared before the mark, creates into a clouded lot blocked through the create swap
if (!gate.includes('CloudedSpawnGateCore.OneShotClearable(g.InInventory, g.Parent != null, g is Weeds, g.InUse, hh)')) fail('class B must keep inventory / held / InUse / household-referenced objects');
if (!gate.includes('!CloudedSpawnGateCore.OneShotPick(SgOneShot(g, out madeOnly), madeOnly, sSgMade.ContainsKey(g.ObjectId))) continue;')) fail('TrashPile / HayPile cleared only when made this session');
if (!gate.includes('lot.FireManager.EmergencyFireSituation != FireManager.FireSituationTypes.None) return false;')) fail('rubble of a live fire emergency stays (class C)');
if (!gate.includes('if (CloudedSpawnGateCore.Blocks(sCdOwn > 0, lot, sCdOwn == 0 && lot != 0 && HpCloudedNpc(lot)) && SgOneShotClearable(')) fail('class B block: clouded lot, not during a page-in, same skips');
const cc = src('CloudedCreate.cs');
if ((cc.match(/SgSaw\(g\);\s*CdSaw\(g\);/g) ?? []).length !== 2) fail('CdHooks: SgSaw before CdSaw on both swaps');
if (!cc.includes('if (!Instantiator.kCloudedCreateDetect && !Instantiator.kCloudedSpawnGate) return;')) fail('the create swap must install for the spawn gate too');
if (!between(cc, 'static void CdQuit()', 'static void CdStep()').includes('SgReset();')) fail('CdQuit must reset the gate');
const step = between(src('CloudedBorn.cs'), 'static void CbStep(', 'CiGhostTick();');
if (!(step.indexOf('SgStep();') >= 0 && step.indexOf('SgStep();') < step.indexOf('CdStep();'))) fail('CbStep: SgStep before CdStep');

// queue regexes (logRequire / logForbid keys naming spawngate) match the lines the code writes
const q = join(ROOT, 'tools', 'harness', 'queues', 'clouded-spawngate-1207b.json');
if (existsSync(q)) {
  const jobs = JSON.parse(readFileSync(q, 'utf8')).jobs as { id: string; logRequire?: Record<string, number>; logForbid?: Record<string, number> }[];
  let n = 0;
  for (const j of jobs) for (const k of Object.keys(j.logRequire ?? {}).filter((k) => k.includes('spawngate'))) {
    n++;
    if (!lines.some((l) => new RegExp(k).test(l))) fail(`queue ${j.id}: ${k} matches no spawngate line`);
    if (new RegExp(k).test('cloudedborn: spawngate blocked 0 while clouded lot=0x5DE5005541097CC0') && k.includes('cleared')) fail(`queue ${j.id}: ${k} matches the blocked line`);
  }
  for (const j of jobs) for (const k of Object.keys(j.logForbid ?? {}).filter((k) => k.includes('spawngate'))) {
    if (lines.some((l) => new RegExp(k).test(l))) fail(`queue ${j.id}: forbid ${k} matches a good spawngate line`);
    if (!new RegExp(k).test('cloudedborn: spawngate cleared 2 oneshot 1 native-drop=2 lot=0x5DE5005541097CC0 via=born kept=0 hh=0 sum=3')) fail(`queue ${j.id}: forbid ${k} misses a short native drop`);
  }
  if (n === 0) fail('queue clouded-spawngate-1207b has no spawngate requirement');
}
// §116: a spawner inside a clouded lot creates nothing (pre-gate before EA's SpawnObject); the block check proves world-delta 0
{
  const hook = between(src('SpawnFix.cs'), 'public void TrySpawnHook()', 'TrySpawnOrig();');
  if (!/^public void TrySpawnHook\(\)\s*\{\s*if \(SgPreBlock\(/.test(hook)) fail('TrySpawnHook must call SgPreBlock first, before any EA create');
  const pre = between(gate, 'static bool SgPreBlock(', 'static void SgBlockedAdd(');
  if (!pre.includes('sCdOwn > 0') || !pre.includes('!SgOn()') || !pre.includes('HpCloudedNpc(lot)') || !pre.includes('SgBlockedAdd(lot, 0)')) fail('SgPreBlock: page-in owns (sCdOwn), switch, clouded lot only, counted as blocked');
  const chk = src('CloudedSpawnGateCheck.cs');
  if (!chk.includes('sSgBlockWorldDelta == 0 ? "ok" : "FAIL"') || !chk.includes('case "held":')) fail('block check must FAIL on a world-delta != 0; held check must exist');
  const reBlock = /^cloudedborn: spawngate check block ok lot=0x[0-9A-F]{16} blocked-delta=[1-9][0-9]* world-delta=0 spawner=\w+$/;
  const reHeld = /^cloudedborn: spawngate check held ok lot=0x[0-9A-F]{16} clouded=1 paged-in=0 world-delta=0$/;
  const cases: [RegExp, string, boolean][] = [
    [reBlock, 'cloudedborn: spawngate check block ok lot=0x6C11001C113080A0 blocked-delta=1 world-delta=0 spawner=InsectSpawner3', true],
    [reBlock, 'cloudedborn: spawngate check block FAIL lot=0x6C11001C113080A0 blocked-delta=2 world-delta=2 spawner=InsectSpawner3', false],
    [reBlock, 'cloudedborn: spawngate check block ok lot=0x6C11001C113080A0 blocked-delta=2 spawner=InsectSpawner3', false],
    [reHeld, 'cloudedborn: spawngate check held ok lot=0x6C11001C113080A0 clouded=1 paged-in=0 world-delta=0', true],
    [reHeld, 'cloudedborn: spawngate check held FAIL lot=0x6C11001C113080A0 clouded=1 paged-in=1 world-delta=0', false],
  ];
  for (const [re, l, want] of cases) if (re.test(l) !== want) fail(`§116 regex ${re} on "${l}" should be ${want}`);
  // docs/370 §223 seed-keep: every exemption and the drop-list check stand before the AshPile counts as seeded, and a refused lot loses it again
  const seedOk = (t: string) => {
    const f = between(t, 'static string SgSeedKeep(', 'static string SgCheck('), make = f.indexOf('CreateObjectOutOfWorld("AshPile")'), set = f.indexOf('sSgKeepLot = id');
    const first = ['sRcKeepWant.TryGetValue(id', 'RkHouseholdLot(lot, hh) || RkExemptSimOn(lot)', 'RcPreDecide(lot, ids)'].every(x => f.indexOf(x) >= 0 && f.indexOf(x) < make);
    const back = f.indexOf('if (why != null) { try { a.Destroy(); }');
    return first && f.indexOf('RkPlan(lot, ids, out kept') > make && back > make && back < set && t.includes('if (sCb2Pending) return "wait') && t.includes('k[2] == k[0] + k[1] && !sRcDamaged');
  };
  if (!seedOk(chk)) fail('seed-keep: exemptions before the AshPile, drop-list check and clean-up after it, verify-keep reads sRcDamaged');
  for (const cut of ['RkHouseholdLot(lot, hh) || RkExemptSimOn(lot)', 'if (why != null) { try { a.Destroy(); }', ' && !sRcDamaged', 'RkPlan(lot, ids, out kept']) if (seedOk(chk.replaceAll(cut, ''))) fail('seed-keep mutant not caught: ' + cut);
  if (!gate.includes('sSgKeepLot = 0; sSgKeepAsh = null;')) fail('SgReset must drop the keep seed (no object of an old world is held)');
  const rp = JSON.parse(readFileSync(join(ROOT, 'tools', 'harness', 'repros.json'), 'utf8'));
  const sv = (Array.isArray(rp) ? rp : rp.repros ?? []).find((r: { id?: string }) => r.id === 'clouded-spawngate-sv-b');
  const musts = JSON.stringify(sv ?? {});
  if (!musts.includes(JSON.stringify(reBlock.source).slice(1, -1)) || !musts.includes(JSON.stringify(reHeld.source).slice(1, -1))) fail('repro clouded-spawngate-sv-b must require block world-delta=0 and the held step');
}
// docs/389 S1a: venue hooks build the reason only past the checks; spawn gate uses the per-Type verdict
{
  const vn = src('CloudedVenues.cs');
  const rh = between(vn, 'public bool RunHook()', 'public bool RunOrig()') + between(vn, 'public bool InsertHook(', 'public bool InsertOrig(');
  if (/"(run|queue) " \+/.test(rh) || (rh.match(/VnLotOf\(/g) ?? []).length !== 2) fail('S1a: H1/H2 must read VnLotOf once each and build no reason string');
  { const d = between(vn, 'static void VnDestOf(Lot lot, string pre, object inst, Sim actor)', 'static int sVnCostN'), k = d.indexOf('if (!VnDestPass(lot, actor, null, pre, inst)) return;'); if (k < 0 || d.indexOf('"venue " + pre') < k) fail('S1a: VnDestOf checks (VnDestPass) before the string'); }
  if (/SgChain\(/.test(between(gate, 'static bool SgOneShot(', 'static bool SgOneShotClearable(')) || !gate.includes('static bool SgExcluded(GameObject g) { return SgVerdict(g).Excluded; }')) fail('S1a: class verdict must come from the per-Type cache');
}
if (bad) process.exit(1);
console.log('cloudedspawngate wiring ok');
