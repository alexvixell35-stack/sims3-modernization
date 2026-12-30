// Offline self-check of the save-load deferred catch-up (docs/418 §4.1): held objects' alarms parked at the hold, restored at
// page-in so the replay makes exactly vanilla's steps from the save clock; the save never writes them parked.
// Windows (.NET Framework csc).
//   node tools/selftest/csldeferredcatchup/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
{   // on-proof line (docs/handoff/proof-lines-1231.md): it must stay in the gated branch
  const { readFileSync: rd } = await import('node:fs');
  const src = rd(new URL('../../../mods/ts3fixes/src/CloudedCatchUp.cs', import.meta.url), 'utf8');
  if (!/if \(a\.Once && threw == job\.Threw && a\.Name\.StartsWith\("once:"\) && sApFired < 5\)\s*CbDiag\("clouded-alarmpark: kCloudedAlarmPark/.test(src)) { console.log('FAIL proof line missing or ungated in CloudedCatchUp.cs'); process.exit(1); }
}

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'CslDeferredCatchUpTest.cs');
const deps = ['UnloadDesimCore.cs', 'CloudedHouseboatsCore.cs', 'CloudedWorldTypesCore.cs', 'CloudedSlicedCore.cs'].map((f) => join(SRC, f));
const exe = join(out, 'csldeferredcatchup-test.exe');
const csc = (o: string, core: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${o}`, test, core, ...deps], { stdio });
csc(exe, join(SRC, 'CloudedCore.cs'), 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');
const body = (src: string, name: string) => { const i = src.indexOf(name); return i < 0 ? '' : src.slice(i, src.indexOf('\n        }', i)); };

// wiring by source text (the game DLLs are not loadable here)
const csl = rd('CloudedSaveLoad.cs'), born = rd('CloudedBorn.cs'), cx = rd('CloudedCatchUp.cs'), sb = rd('CloudedSaveBarrier.cs'), dr = rd('CloudedDayReplay.cs');
const hold = body(csl, 'static bool CslHold(');
if (!hold.includes('CslAlarmPark(tables);')) fail('CslHold must park the held objects\' alarms');
const park = body(csl, 'static void CslAlarmPark(');
const held = body(csl, 'static GameObject CslHeldTarget(');
if (!held.includes('g is Sim || !sCslIndex.ContainsKey(g)') || !held.includes('AcClosure(tg, new AcRec())') || !park.includes('GameObject tg = CslHeldTarget(cb);')) fail('park must skip Sim targets and helpers that hold a Sim');
// AlarmManager.Global: parked in both load orders (it is already Global, or still only the world lot's manager), never tied to a lot
if (park.includes('m == null || ReferenceEquals(m, AlarmManager.Global)')) fail('park must not skip the global manager');
if (!park.includes('CloudedAlarmCarryCore.ParkGlobal(ReferenceEquals(m, AlarmManager.Global), world)') || !park.includes('lots.Add(null);')) fail('park must know Global in both load orders');
if (!park.includes('a.Deferred = !global && CslDeferred(lid);')) fail('a parked Global alarm must go back at CslFinish at the latest');
const alBack = body(csl, 'static void CslAlarmBack(');
if (!/== CloudedAlarmCarryCore\.kBackSaved; \}, false\);/.test(alBack) || !/== CloudedAlarmCarryCore\.kBackReplay; \}, model\);/.test(alBack)) fail('a Global alarm goes back at its saved time, never through the catch-up model');
if (!/a\.Mgr = CslAlMgr\(a\);\s*a\.Mgr\.UpdateAlarmTime\(a\.Handle, -kCslParkH/.test(body(csl, 'static int CslAlarmBackIf('))) fail('the manager must be resolved at the give-back');
const finish = body(born, 'static bool CbFinish(') + body(born, 'static void CbJudge(');
const back = finish.indexOf('CslAlarmBack(id, lot,'), cu = finish.indexOf('CxCatchUp(');
if (back < 0 || cu < 0 || back > cu) fail('CbFinish: CslAlarmBack before CxCatchUp');
if (!/if \(csl\) CslT0Note\(id\);/.test(body(born, 'static bool CbPageIn('))) fail('CbPageIn must note the save clock T0 of a deferred lot');
if (!body(born, 'static void CbWorldQuit(').includes('CslAlarmReset();')) fail('CbWorldQuit must reset the parked list');
// data-loss guard: the save snapshot puts every parked alarm back to its ORIGINAL time first, before anything is written
const snap = body(sb, 'static void SbSnapshot(');
const net = snap.indexOf('CslAlarmBackRaw(true,');
if (net < 0 || net > snap.indexOf('CbClock()') || net > snap.indexOf('CbSaveSnapTake()')) fail('SbSnapshot must put parked alarms back first');
if (!/snapshot\(\);\s*r = write\(\);/.test(sb)) fail('SaveBarrierCore.Run: snapshot right before the write');
const backIf = body(csl, 'static int CslAlarmBackIf(');
if (!backIf.includes('a.Mgr.UpdateAlarmTime(a.Handle, -kCslParkH, TimeUnit.Hours);') || !/if \(model && dtH > 0\)/.test(backIf)) fail('raw back = the exact inverse of the park (saved time), the model move only when model');
if (!body(csl, 'static void CslAlarmBackRaw(').includes('CslAlarmBackIf(delegate(CslAl a) { return all || !a.Deferred; }, false, got)')) fail('raw back never moves an alarm (model false)');
if (!/const float kCslParkH = 438000f;/.test(csl)) fail('park offset constant');
if (!backIf.includes('if (CloudedCore.CslDueAtT0(vH, a.PeriodH)) sCslAtOff[a.Handle] = a.Lot;')) fail('model back must tag a day alarm due at the save (AtOff)');
if (!/a\.AtOff = CslAtOff\(e\.Key\);/.test(cx) || !/CloudedCore\.CatchUpBegin\(job\.St, snap\);\s*CslAtOffDrop\(id\);/.test(cx)) fail('catch-up snapshot reads the AtOff tag and drops it after Begin');
if (!/CslT0Take\(id\)/.test(cx) || !/CslT0Peek\(id\)/.test(dr)) fail('catch-up takes, day replay peeks the save clock T0');
// household / unknown scope: no model move (EA's late fire, as the alarm was saved)
if (!body(csl, 'static void CslAlarmBack(').includes('lot == null || Household.ActiveHousehold == null || lot.Household == Household.ActiveHousehold')) fail('household / unknown scope never model-moved');
// re-park after the write: the snapshot's restored alarms are remembered, parked again (+kCslParkH, back into the list) in the barrier's finally
// mutant: ["re-park order and call not checked","/try \\{ CslAlarmRepark\\(\\); \\} catch \\(Exception\\) \\{ \\}/.test(sbT) && sbT.indexOf('CslAlarmRepark();') < sbT.indexOf('ScAfterSave(paged')","true"]
// mutant: ["restored list not checked","/sCslSaveBack = got;/.test(cslT)","true"]
// mutant: ["re-list not checked","/a\\.Mgr\\.UpdateAlarmTime\\(a\\.Handle, kCslParkH, TimeUnit\\.Hours\\); sCslAl\\.Add\\(a\\);/.test(cslT)","true"]
const reparkOk = (sbT: string, cslT: string) =>
  /try \{ CslAlarmRepark\(\); \} catch \(Exception\) \{ \}/.test(sbT) && sbT.indexOf('CslAlarmRepark();') < sbT.indexOf('ScAfterSave(paged')
  && /sCslSaveBack = got;/.test(cslT) && /into\.Add\(a\);/.test(cslT)
  && /a\.Mgr\.UpdateAlarmTime\(a\.Handle, kCslParkH, TimeUnit\.Hours\); sCslAl\.Add\(a\);/.test(cslT);
if (!reparkOk(sb, csl)) fail('the save must re-park the restored alarms after the write (CslAlarmRepark in the barrier finally)');
const wmut: [string, string, string][] = [
  ['no re-park after save', sb.replace('try { CslAlarmRepark(); } catch (Exception) { }', ''), csl],
  ['re-park does not re-list', sb, csl.replace('sCslAl.Add(a); n++;', 'n++;')],
  ['snapshot keeps no restored list', sb, csl.replace('sCslSaveBack = got;', '')],
];
for (const [n, a, b] of wmut) if (reparkOk(a, b)) fail('wiring mutant survived: ' + n);
// saveload-pageone (1212e smoke, sv-core-saveload "equal no objects 2/2"): the op only starts the page-in; the lot is compared in
// CbFinish, after the objects' script init and before the catch-up, and the repro polls saveload-pageone-result for that line
const pageOneOk = (bornT: string, cslT: string) => {
  const one = body(cslT, 'static string CslPageOne('), fin = body(bornT, 'static bool CbFinish(') + body(bornT, 'static void CbJudge('), res = body(cslT, 'static string CslPageOneResult(');
  const set = one.indexOf('sCslPageOne = id; sCslPageOneLine = null;'), pin = one.indexOf('CbPageIn(id, "harness saveload-pageone")');
  const judged = fin.indexOf('sCbPageIn[id] ='), j = fin.indexOf('CslPageOneJudge(lot, id, sCbPageIn[id]);'), cuAt = fin.indexOf('CxCatchUp(');
  return !one.includes('CbStateMk(') && !/ equal /.test(one) && set >= 0 && set < pin && one.includes('" started"')
    && judged >= 0 && judged < j && j < cuAt
    && /if \(id != sCslPageOne \|\| sCslPageOneLine != null\) return;/.test(cslT) && /" check " \+ \(judged \? "ok" : "failed"\)/.test(cslT)
    && /return sCslPageOneLine \?\? .* \+ " pending";/.test(res) && res.includes('"cloudedsaveload: pageone none started"')
    && bornT.includes('sCbPageIn.Clear(); CslPageOneReset();')
    && bornT.includes('if (op == "saveload-pageone-result") return CslPageOneResult();');
};
if (!pageOneOk(born, csl)) fail('saveload-pageone must only start the page-in; CbFinish judges it and saveload-pageone-result reports it');
const pmut: [string, string, string][] = [
  ['census taken in the starting call again', born, csl.replace('string r = "cloudedsaveload: pageone lot=0x" + id.ToString("X16") + " started"', 'CbStateMk(lot, id, CbSpawned(), "pageone"); string r = "cloudedsaveload: pageone lot=0x" + id.ToString("X16") + " started"')],
  ['CbFinish does not judge the harness lot', born.replace('CslPageOneJudge(lot, id, sCbPageIn[id]);', ''), csl],
  ['result answers before the check', born, csl.replace(' + " pending";', ' + " in yes equal yes";')],
  ['old result survives a new world', born.replace('sCbPageIn.Clear(); CslPageOneReset();', 'sCbPageIn.Clear();'), csl],
  ['a second check rewrites the line', born, csl.replace('if (id != sCslPageOne || sCslPageOneLine != null) return;', 'if (id != sCslPageOne) return;')],
  ['result op not wired', born.replace('if (op == "saveload-pageone-result") return CslPageOneResult();', ''), csl],
];
for (const [n, a, b] of pmut) { if (a === born && b === csl) fail('wiring mutant anchor missing: ' + n); if (pageOneOk(a, b)) fail('wiring mutant survived: ' + n); }
// the repros: every saveload-pageone step is a start, then a poll of the result that fails when no check ever judges, then the strict line
{
  const repros = JSON.parse(readFileSync(join(SRC, '..', '..', '..', 'tools', 'harness', 'repros.json'), 'utf8')) as any[];
  const DONE = '^cloudedsaveload: pageone lot=0x[0-9A-F]{16} in (yes|no)( |$)';
  const lines = { pending: 'cloudedsaveload: pageone lot=0x6C11001B58EF05C0 pending', bad: 'cloudedsaveload: pageone lot=0x6C11001B58EF05C0 in yes equal no objects 2/2 census 811c9dc5/e0d1208f check failed', good: 'cloudedsaveload: pageone lot=0x6C11001B58EF05C0 in yes equal yes objects 2/2 census 811c9dc5/811c9dc5 check ok' };
  let n = 0, strict = 0;
  const walk = (id: string, steps: any[]) => steps.forEach((s, i) => {
    if (s.loop?.steps) walk(id, s.loop.steps);
    const op = s.args?.args?.[0];
    if (s.cmd !== 'reflect_call' || (op !== 'saveload-pageone' && op !== 'saveload-pageone:alarms')) return;
    n++;
    const poll = steps[i + 1], read = steps[i + 2];
    if (!/ started/.test(s.mustMatch ?? '') || new RegExp(s.mustMatch).test(lines.good)) fail(id + ': saveload-pageone must expect the start line only');
    if (poll?.until?.args?.args?.[0] !== 'saveload-pageone-result' || poll.until.all?.[0]?.matches !== DONE || !(poll.until.maxS > 0 && poll.until.maxS <= 300)) fail(id + ': no bounded poll of saveload-pageone-result after the start');
    if (read?.args?.args?.[0] !== 'saveload-pageone-result' || typeof read.mustMatch !== 'string') fail(id + ': the judged line is not checked');
    const re = new RegExp(read.mustMatch);
    if (re.test(lines.pending)) fail(id + ': a pending result passes');
    if (/equal yes/.test(read.mustMatch)) { strict++; if (re.test(lines.bad) || !re.test(lines.good)) fail(id + ': equal yes is not strict'); }
  });
  for (const r of repros) if (r.steps) walk(r.id, r.steps);
  if (new RegExp(DONE).test(lines.pending) || !new RegExp(DONE).test(lines.bad)) fail('the poll must wait through pending and end on a judged line');
  if (n < 12 || strict < 9) fail(`repros.json: ${n} saveload-pageone steps, ${strict} strict (expected >= 12 / >= 9)`);
  console.log(`csldeferredcatchup pageone ok (${n} repro steps, ${strict} strict, ${pmut.length} wiring mutants)`);
}
console.log('csldeferredcatchup wiring ok');

// mutants of the core: each must fail the test
const core = readFileSync(join(SRC, 'CloudedCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['drop the ceil wrap', 'if (left < 0) left += Math.Ceiling(-left / periodH) * periodH;', ''],
  ['raw vH - dtH', 'double left = vH - dtH;', 'double left = vH - dtH; return left;'],
  ['drop the vH < 0 clamp', 'if (vH < 0) vH = 0;', ''],
  ['CatchUpT0 ignores cslT0', 'return cslT0 >= 0 ? cslT0 : bornT0', 'return bornT0'],
  ['edge: due at T0 not counted (<= as <)', 'return periodH > 0 && periodH % 24.0 == 0 && vH <= 0;', 'return periodH > 0 && periodH % 24.0 == 0 && vH < 0;'],
  ['edge: atOff ignored', 'if (f < 0 || (f == 0 && !atOff)) f += periodH;', 'if (f <= 0) f += periodH;'],
  ['edge: a whole period after T0 counted', 'return periodH > 0 && periodH % 24.0 == 0 && vH <= 0;', 'return periodH > 0 && periodH % 24.0 == 0 && vH % periodH == 0;'],
  ['Begin drops AtOff', 'a.Next = CatchUpFirst(a.LeftH, a.PeriodH, a.Off, dtH, a.AtOff && a.Off == 0);', 'a.Next = CatchUpFirst(a.LeftH, a.PeriodH, a.Off, dtH);'],
  ['replay N+1 (Next < dt as <=)', 'if (a.Next <= dtH && (due == null', 'if (a.Next <= dtH + 24 && (due == null'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) fail('mutant anchor missing: ' + name);
  const mf = join(out, 'CslDeferredCore.mutant.cs'), me = join(out, 'csldeferredcatchup-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    csc(me, mf, 'ignore');
    return testPasses(me, name, 120_000);
  })) killed++;
}
killed += wmut.length;
if (killed !== mutants.length + wmut.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length + wmut.length}`);
