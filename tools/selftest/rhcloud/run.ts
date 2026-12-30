// Offline self-check of the partial re-cloud of rabbit-hole lots (mods/ts3fixes/src/CloudedRhCloudCore.cs, docs/1003).
// Windows (.NET Framework csc).
//   node tools/selftest/rhcloud/run.ts            rules (RhCloudTest.cs) + game-side / native source shape
//   node tools/selftest/rhcloud/run.ts --mutate   each mutation of the core must make the rules FAIL (prints survivors)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const NAT = join(ROOT, 'native', 'ts3native');
const OUT = join(ROOT, 'build', 'selftest');
mkdirSync(OUT, { recursive: true });
const nl = (t: string) => t.replace(/\r\n/g, '\n');
const core = nl(readFileSync(join(SRC, 'CloudedRhCloudCore.cs'), 'utf8')).replace(/^[ \t]*\/\/ mutant:.*\n/gm, '');   // the marker lines of run-mutants.ts repeat the anchors

function run(src: string, tag: string): boolean {
  const c = join(OUT, `rhcloud-core${tag}.cs`), exe = join(OUT, `rhcloud-test${tag}.exe`);
  writeFileSync(c, src);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'RhCloudTest.cs'), c, join(SRC, 'CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs')], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
}

// mutants: each one alone must make RhCloudTest fail
const MUT: [string, string, string][] = [
  ['off ignored', '            if (!on) return kOff;\n', ''],
  ['unknown facts cloud', 'if (!known || playerInside', 'if (playerInside'],
  ['household inside clouds', 'playerInside > 0 || carryBlockers', 'carryBlockers'],
  ['map tag clouds', 'carryBlockers > 0 || kept', 'kept'],
  ['empty keep set clouds', 'kept <= 0 || atDoor', 'atDoor'],
  ['one kept object is no keep set', 'kept <= 0', 'kept <= 1'],
  ['trim keeps kept ids', 'return keep.ContainsKey(v);', 'return false;'],
  ['trim drops everything', 'return keep.ContainsKey(v);', 'return true;'],
  ['trim without null guard on keep', 'if (vector == null || keep == null || keep.Count == 0) return 0;', 'if (vector == null) return 0;'],
  ['left ignores kept', 'return keptLive > 0 && onLot >= keptLive ? onLot - keptLive : onLot;', 'return onLot;'],
  ['at the door clouds', ' || atDoor > 0 ||', ' ||'],
  ['ceremony clouds', ' || ceremony) return kKeep;', ') return kKeep;'],
  ['hidden with the switch off', 'return on && !player && listed', 'return !player && listed'],
  ['household hidden', 'on && !player && listed', 'on && listed'],
  ['unlisted hidden', '!player && listed && distSq', '!player && distSq'],
  ['visible hidden', 'listed && distSq < kHideM * kHideM', 'listed'],
  ['hide radius not squared', 'kHideM * kHideM', 'kHideM'],
  ['kept NPCs count as Sims on the lot', 'other || listed + kept == 0', 'other || listed == 0'],
  ['listed hidden NPCs count', 'other || listed + kept == 0', 'other || kept == 0'],
  ['another Sim on the lot ignored', 'other || listed + kept == 0', 'listed + kept == 0'],
  ['unexplained count ignored', 'other || listed + kept == 0', 'other'],
  ['visible Sim passed over', 'return hidden && (!armed || counted);', 'return !armed || counted;'],
  ['late worker passed over', 'return hidden && (!armed || counted);', 'return hidden;'],
  ['hidden worker holds the pre-check', 'return hidden && (!armed || counted);', 'return hidden && counted;'],
  ['exit of a live lot pages in', 'rowOut && (player || seen)', '(player || seen)'],
  ['household exit waits', '(player || seen)', '(seen)'],
  ['seen exit waits', '(player || seen)', '(player)'],
  ['in for a Sim without null guard', 'why != null && (why.Contains', '(why.Contains'],
  ['in for a Sim on the lot not counted', 'why.Contains(simsOn) || ', ''],
  ['in for a Sim on its way not counted', ' || why.Contains(simRefers)', ''],
  ['a late child of a kept object is dropped', 'keep[v] = own; grew = true;', 'continue;'],
  ['only direct late children are kept', 'keep[v] = own; grew = true;', 'keep[v] = own;'],
  ['the second keep set is lost', 'r[e.Key] = e.Value;', ';'],
  ['one keep set alone is lost', 'return a ?? b;', 'return null;'],
  ['kept rabbit holes are not counted', 'return sail(o) || (rh != null && rh.ContainsKey(o));', 'return sail(o);'],
  ['the hull is not counted', 'return sail(o) || (rh != null && rh.ContainsKey(o));', 'return rh != null && rh.ContainsKey(o);'],
  ['what a kept NPC carries is content', 'i = parent[i], hops++', 'i = -1, hops++'],
  ['effects of the live hole are compared', '(content && !fx)', 'content'],
  ['a dead rabbit hole is hidden', '(content && !fx)', 'false'],
  ['a kept object stays on the destroy list', 'return kept(idOf(o));', 'return false;'],
  ['left can go negative', 'keptLive > 0 && onLot >= keptLive ?', 'keptLive > 0 ?'],
];

// game side and native: pinned by text (the game DLLs are not loadable here)
function shape(): [string, boolean][] {
  const rh = readFileSync(join(SRC, 'CloudedRabbitHoleLive.cs'), 'utf8'), rc = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8'), rt = readFileSync(join(SRC, 'CloudedRecloudTrigger.cs'), 'utf8');
  const ud = readFileSync(join(SRC, 'UnloadDesim.cs'), 'utf8'), ci = readFileSync(join(SRC, 'CloudedIdentity.cs'), 'utf8');
  const hb = readFileSync(join(SRC, 'CloudedHbSailLive.cs'), 'utf8');
  const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8'), cl = readFileSync(join(NAT, 'clouded.cpp'), 'utf8');
  const ini = readFileSync(join(NAT, 'ts3native.ini'), 'utf8');
  return [
    ['switch [Clouded] RabbitHoleCloud=0 in the shipped ini, read only with the keep gate', /^RabbitHoleCloud=0\r?$/m.test(ini)
      && /g_clRhCloud = g_clKeepOn && GetPrivateProfileIntW\(L"Clouded", L"RabbitHoleCloud", 0, ini\) == 1;/.test(cl)],
    ['a houseboat port with a rabbit hole: both sets are recounted at the page-in and known to the drop', /k\.Rh = RkOn\(port\) \? sRkKeep : null;/.test(hb) && /CloudedRhCloudCore\.KeptNow\(r, .*, k\.Rh\);/.test(hb)
      && /int n = HsLotKept\(port, k\)\.Count;/.test(hb) && /RkWith\(vector, CloudedRhCloudCore\.Join\(s\.RkKept, s\.RhIds\)\)/.test(rc)],
    ['switch read-back in the native log line', /KeepObjects=%d RabbitHoleCloud=%d/.test(cl)],
    ['managed reads the switch through native op 15 (IC 14, merge 1212)', /RhCloudOn\(\) \{ return Fixes\.CbLive\(\) && CloudedNative\.Version\(\) >= 14 && CloudedNative\.Mark\(15,/.test(born)
      && /CL_IC_VERSION = (1[4-9]|2[0-9])/.test(cl)],
    ['keep set by type (rabbit hole + door jig), KeepPlan closure', /kind\[i\] = g is RabbitHole \|\| g is Sims3\.Gameplay\.Abstracts\.RabbitHoleDoorJig;/.test(rh) && /CloudedCore\.KeepPlan\(parent, kind, pins\)/.test(rh)],
    ['City Hall AwardJig read into the refusal, answered "(retry)"', /if \(hall != null && hall\.AwardJig != null\) ceremony = true;/.test(rh) && /keep\.Count, door, ceremony\);/.test(rh) && /"award ceremony at City Hall \(retry\)"/.test(rh)],
    ['household / selected / unknown scope inside keeps the lot', /if \(UdPlayer\(s\) \|\| s == Sim\.ActiveActor\) player\+\+;/.test(rh)],
    ['RkBegin right after the first census, trims after every re-census', /List<string> before = RcCensus\(id, vector\);\s*string rkWhy = RkBegin\(lot, id, vector\);/.test(rc)
      && (rc.match(/before = RcCensus\(id, vector\); RkTrim\(id, vector\);/g) ?? []).length === (rc.match(/(?<!List<string> )before = RcCensus\(/g) ?? []).length && /before = RcCensus\(id, vector\); RkTrim/.test(rc) && /RkTrim\(id, now\);/.test(rc)],
    ['inside NPCs never judged, desimmed or cancelled', /Sim\[\] sims = RkSims\(lot\.LotId, w\.Sims\);/.test(rc) && /!RkStays\(id, s\)\)\)/.test(rc) && /RkStays\(lot\.LotId, s\)\) continue;/.test(ud)],
    ['the Sims-on-lot rule knows the kept NPCs RkSims took out of the list', /else if \(RkStays\(lot\.LotId, e\.Key\)\) kept\+\+;[^]{0,400}CloudedRhCloudCore\.SimsOn\(listed, kept, other\);/.test(rh)],
    ['gate: armed lot skips the settle refusal and the job detach', /if \(RkOn\(lot\.LotId\)\) return MtRecloudRefusal\(lot\);/.test(rh)],
    ['native arm before OutWrite, abort on refusal', /string rkArm = RkArm\(id\);[^]{0,300}CloudedIc\.OutAbort\(\);[^]{0,600}RcStage\("write"\);/.test(rc)],
    ['drop left check counts live kept objects', /CloudedRhCloudCore\.Left\(CloudedIc\.LotCount\(lo, hi\), s\.RhKept \? CloudedIc\.KeptOn\(id\) : 0\)/.test(rc)],
    ['identity walk: kept objects are no holders', /if \(on && RkKeptRef\(g, cl\)\) on = false;/.test(ci)],
    ['native: page row carries CL_KEEPS only when armed for this lot', /row->flags = ClPageRowFlags\(keeps\)/.test(cl) && /ClPagedRowPut\(g_clOut\.page, &h, keeps, &row\)/.test(cl) && /const bool rhKeeps = ClRhArmTake\(g_clOut\.id\);/.test(cl) && /const bool keeps = rhKeeps \|\| rckKeeps;/.test(cl) && /ClRhArmTake\(ClU64 outId\) \{ const bool k = g_clOutKeep != 0 && g_clOutKeep == outId; g_clOutKeep = 0; return k; \}/.test(cl) && /ClRhArmBegin\(\);  \/\/ docs\/1003: an arm belongs to one cycle/.test(cl)],
    ['counters 9236-9243, 9246-9247 (registry fixes-9236) inside kCounterSlots', /kRkArmed = 9236, kRkPlayerInside = 9237, kRkKeptOther = 9238, kRkInsideNpc = 9239, kRkKeptObjects = 9240, kRkArmFailed = 9241, kRkExitPageIn = 9242, kRkErrors = 9243, kRkPagedIn = 9246, kRkPagedInSim = 9247;/.test(rh)
      && /c\[kRkArmed\]\+\+;/.test(rh) && /\[kRkArmFailed\]\+\+;/.test(rh)
      && Number((readFileSync(join(SRC, 'Fixes.cs'), 'utf8').match(/const int kCounterSlots = (\d+);/) ?? [])[1]) > 9247],
    ['a world load or quit drops every kept id, managed and native', (rc.match(/sRcBorn\.Clear\(\); RkWorldReset\(\);/g) ?? []).length === 2
      && /RkWorldReset\(\) \{ sRkKeep = null; sRkInside = null; sRkScan = null; sRkLot = 0; \}/.test(rh) && /ClKeptReset\(\), g_clOutKeep = 0;  \/\/ an id of this world/.test(cl)],
    ['page-in churn counted once per lot of ours', /if \(r\.RhKept\) RkIn\(k\.Why\);/.test(rc) && /static RcLot RcLotOf\(RcSlice s\)\s*\{[^}]*r\.RhKept = s\.RhKept;/.test(rc)],
    ['harness picks read a lot as RcOut does, and put the keep state back', /string rkWhy = RkBegin\(lot, lot\.LotId, ids, true\);[^]{0,300}rkWhy \?\? RcObjectsRefusal\(lot, ids\)[^]{0,200}finally \{ sRkKeep = keep; sRkInside = inside; sRkLot = rk; \}/.test(rc)
      && /if \(RcWouldRefuse\(lots\[i\]\) \|\| CloudedIc\.Carry\(22, [^\n]*\) == 1\) continue;/.test(rc) && /if \(RcPickOk\(lot, out d, out obj\)\) return lot\.LotId;/.test(rc) && /return !RcPickOk\(lot, out d, out obj\);/.test(rc)],
    ['real re-cloud entries (after a save, second pass) name the lot and let RcOut decide', /RcHand\("recloud:0x" \+ next/.test(readFileSync(join(SRC, 'CloudedSaveAll.cs'), 'utf8'))   // AW33: the hand-off sets the begin state
      && /RcHarness\("recloud:0x" \+ id/.test(readFileSync(join(SRC, 'CloudedSecondMark.cs'), 'utf8'))],
    ['the in-play trigger passes over hidden NPCs: ready rule, references (pre-check and sliced walk), facts, hold', /if \(RtOccupied\(lot\)\) \{ v = RecloudTriggerCore\.kWait; occupied = true; \}/.test(rt)
      && /RkScanBegin\(\);[^\n]*\n\s*try \{ p\.Refs = CldSimRefs\(p\.Sims, out p\.RefsKnown\); \} finally \{ sRkScan = null; \}/.test(rt)
      && /RkScanBegin\(\);[^\n]*\n\s*try \{ W\.Refs = CldSimRefs\(W\.Sims, out W\.RefsKnown\); \} finally \{ sRkScan = null; \}/.test(rc)
      && /RkScanBegin\(\);[^\n]*\n\s*try \{ CldFacts\(f, lot, [^\n]*\}\s*finally \{ sRkScan = null; \}/.test(rt)
      && /RkScanBegin\(\);[^]{0,900}StaysInside\(RkHiddenOn\(s, lot\), RtOurs\(lot\.LotId\) && RkOn\(lot\.LotId\), RkStays\(lot\.LotId, s\)\)\) continue;[^]{0,450}RtCrosses\(x, m\.Box\)[^]{0,900}finally \{ sRkScan = null; \}/.test(rt)],
    ['hidden NPCs leave only the scan and the re-cloud facts', /RkScanBegin\(\);[^]{0,120}try \{ CbScanBody\(\); \} finally \{ sRkScan = null; \}/.test(born) && /try \{ return RcFactsBody\(lot, ids, kept\); \} finally \{ sRkScan = null; \}/.test(rc)],
    ['hidden / walk-out: household, selected, unknown scope count', /Hidden\(CloudedIc\.RhCloudOn\(\), UdPlayer\(s\) \|\| s == Sim\.ActiveActor, listed/.test(rh) && /bool out1 = false, player = true, seen = true;/.test(rh)],
    ['native: each page-out starts the identity over, a full table refuses before the twin-all rule', /if \(g_clKeptFull\) return -2;\s*if \(g_clOutKeep != lot\) ClKeptForget\(lot\);/.test(cl)],
    ['no save path of ours (no mod data in the .sims3)', !/SaveGame|Persistable|ISaveable/.test(core)],
  ];
}

// docs/1003 sec. 12, the two callers of Spare: [name, line without which a kept object is destroyed, the order it must hold]
const BORN: [string, string, RegExp][] = [
  ['the placeholder destroy spares kept objects', 'CloudedRhCloudCore.Spare(e, g => g.ObjectId.Value, CbKeptLive(id));', /List<GameObject> e = CbEnsureObjects\(lot\)[^\n]*\n\s*CloudedRhCloudCore\.Spare\(e, [^\n]*CbKeptLive\(id\)\);[^]*?CbDestroyGated\(g\); PatchCounters\(\)\[6012\]/],
  ['the twin drop spares kept objects without a page record', 'CloudedRhCloudCore.Spare(lotIds, o => o, o => !live.ContainsKey(o) && CloudedIc.IsKept(id, o));', /!\(g is Sim\) && !g\.HasBeenDestroyed\) lotIds\.Add[^\n]*\n\s*CloudedRhCloudCore\.Spare\(lotIds, [^\n]*\n\s*ulong\[\] pair[^\n]*\n\s*if \(CbSpotPair\(w, lotIds, pair\)/],
];
const bornSrc = nl(readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8'));

const args = process.argv.slice(2);
if (args.includes('--mutate')) {
  const survivors: string[] = [];
  for (const [i, [name, a, b]] of MUT.entries()) {
    if (!isKilled(name, () => run(once(core, a, b), `-m${i}`))) survivors.push(name);
  }
  for (const [name, line, re] of BORN) if (re.test(once(bornSrc, line, ''))) survivors.push(name);
  const all = MUT.length + BORN.length;
  console.log(`rhcloud mutation: ${all - survivors.length}/${all} killed` + (survivors.length ? '; SURVIVED: ' + survivors.join(', ') : ''));
  process.exit(survivors.length ? 1 : 0);
}
let bad = 0;
const sh = shape();
sh.push(['stale check compares without the kept rabbit holes', /RkTrim\(id, now\);[^\n]*\n\s*g = RcGen\(id\);[\s\S]{0,200}SameIds\(census, now\)/.test(readFileSync(join(import.meta.dirname, '../../../mods/ts3fixes/src/CloudedRecloud.cs'), 'utf8'))]);
sh.push(['short page-in check leaves the kept NPCs out', /r\.Census = CloudedRhCloudCore\.Compared\(r\.Census, r\.RhIds\);[^\n]*\n\s*SgHalve\(k\.Id, r\.Census\);[\s\S]{0,120}e\.Source = r\.Census;/.test(readFileSync(join(import.meta.dirname, '../../../mods/ts3fixes/src/CloudedSaveGuard.cs'), 'utf8'))]);
for (const [name, , re] of BORN) sh.push([name, re.test(bornSrc)]);
for (const [name, ok] of sh) if (!ok) { bad++; console.log('FAIL shape: ' + name); }
console.log(`rhcloud shape: ${sh.length - bad}/${sh.length}`);
if (!run(core, '')) bad++;
process.exit(bad ? 1 : 0);
