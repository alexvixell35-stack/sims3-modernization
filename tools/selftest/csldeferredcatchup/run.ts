// Offline self-check of the save-load deferred catch-up (docs/418 §4.1): held objects' alarms parked at the hold, restored at
// page-in so the replay makes exactly vanilla's steps from the save clock; the save never writes them parked.
// Windows (.NET Framework csc).
//   node tools/selftest/csldeferredcatchup/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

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
if (!park.includes('tg is Sim') || !park.includes('ReferenceEquals(m, AlarmManager.Global)')) fail('park must skip Sim targets and the global manager');
const finish = body(born, 'static void CbFinish(');
const back = finish.indexOf('CslAlarmBack(id, lot,'), cu = finish.indexOf('CxCatchUp(');
if (back < 0 || cu < 0 || back > cu) fail('CbFinish: CslAlarmBack before CxCatchUp');
if (!/if \(csl\) CslT0Note\(id\);/.test(body(born, 'static bool CbPageIn('))) fail('CbPageIn must note the save clock T0 of a deferred lot');
if (!body(born, 'static void CbWorldQuit(').includes('CslAlarmReset();')) fail('CbWorldQuit must reset the parked list');
// data-loss guard: the save snapshot puts every parked alarm back to its ORIGINAL time first, before anything is written
const snap = body(sb, 'static void SbSnapshot(');
const net = snap.indexOf('CslAlarmBackRaw(true,');
if (net < 0 || net > snap.indexOf('CbClock()') || net > snap.indexOf('CbSaveSnapTake()')) fail('SbSnapshot must put parked alarms back first');
if (!/snapshot\(\);\s*uint r = 1;\s*try \{ r = write\(\); \}/.test(sb)) fail('SaveBarrierCore.Run: snapshot right before the write');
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
  try { csc(me, mf, 'ignore'); } catch { killed++; continue; }
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
killed += wmut.length;
if (killed !== mutants.length + wmut.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length + wmut.length}`);
