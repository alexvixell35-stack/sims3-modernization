// Offline self-check of the re-cloud alarm carry (mods/ts3fixes/src/CloudedAlarmCarry*.cs, docs/clouded-mutations-objtime.md §4).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedalarmcarry/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedalarmcarry-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AlarmCarryTest.cs'), join(SRC, 'CloudedAlarmCarryCore.cs')], { stdio: 'inherit' });
let bad = 0;
try { process.stdout.write(execFileSync(exe, [], { encoding: 'utf8' })); } catch (e: any) { process.stdout.write(String(e.stdout ?? '')); bad++; }

const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
const src = (f: string) => readFileSync(join(SRC, f), 'utf8');
const between = (s: string, a: string, b: string) => { const i = s.indexOf(a); return i < 0 ? '' : s.slice(i, s.indexOf(b, i + a.length)); };
// switch: default off, in the tuning XML, needs cloudedborn
if (!src('Instantiator.cs').includes('[Tunable] public static bool kCloudedAlarmCarry = true;')) fail('kCloudedAlarmCarry must exist, default on');
if (!readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kCloudedAlarmCarry value="True" />')) fail('kCloudedAlarmCarry missing from TUNING_XML');
const ac = src('CloudedAlarmCarry.cs');
if (!ac.includes('Instantiator.kCloudedAlarmCarry && ShortcutOn("cloudedborn")')) fail('carry must need cloudedborn');
// household / unknown scope: both entries check the scope
if ((ac.match(/AcScopeOk\(lot\)/g) ?? []).length < 2) fail('capture and apply must both check the household / unknown scope');
if (!ac.includes('Household.ActiveHousehold != null')) fail('unknown scope (no active household) must refuse');
// order: capture before the drop, apply before the catch-up
const rc = src('CloudedRecloud.cs');
const cap = rc.indexOf('AcCapture(lot, id, rkDrop);'), drop = rc.indexOf('RcStage("destroy");');
if (!(cap > 0 && cap < drop)) fail('RcOut: AcCapture must run before the drop');
const fin = between(rc, 'static void RcFinish(CbCheck k, Lot lot)', 'RcHullRebind();');
const ap = fin.indexOf('AcApply(lot, k.Id, r.OutT);'), cx = fin.indexOf('CxRecloud(lot, k.Id, r.OutT');
if (!(ap > 0 && ap < cx)) fail('RcFinish: AcApply must run before CxRecloud');
// a failed reattach (`why`) skips nothing: the real end of RcFinish, compiled with stubs, runs all four steps whenever the lot is in
const tail = fin.slice(fin.indexOf('\n', fin.indexOf('FpoKillAfterPageIn(k.Id);')), fin.indexOf('HsFinish(k.Id, k.Rc);'));
writeFileSync(join(out, 'rcfinishtail.cs'), `using System;
using System.Collections.Generic;
using Ts3Fixes;
public class Lot { }
public class CbCheck { public ulong Id = 1; public int Rc; }
public class RcLot { public long OutT = 5; }
public delegate void CxFail(); public delegate void CxThen();
static class T {
  static string log; static bool equal = true; const int kRcInOk = 0, kRcInDiffer = 1;
  static void DiagLine(string s) { log += "diag "; }
  // docs/370 sec. 106: the owed spawn clear of RcFinish
  static Dictionary<ulong, List<ulong>> sSgDue = new Dictionary<ulong, List<ulong>>(); static string skip;
  static string SgClearSkip(Lot l) { return skip; }
  static void SgClear(Lot l, object spawned, string via, List<ulong> owed) { log += "clear "; }
  static void CbDiag(string s) { log += "skipped "; }
  static void AcApply(Lot l, ulong id, long t) { log += "alarms "; }
  static void CphPageIn(Lot l, string w) { log += "placeholder "; }
  static void CphCheckKids(Lot l, ulong id) { log += "kids "; }
  static void CxRecloud(Lot l, ulong id, long t, CxFail f, CxThen then) { log += "catchup "; then(); }
  static void CbSeasonRecloud(Lot l, ulong id, long t) { log += "season "; }
  static string Tail(int rc, string why, Lot lot) {
    log = ""; CbCheck k = new CbCheck(); k.Rc = rc; RcLot r = new RcLot(); int[] c = new int[2]; bool inOk = why == null;
${tail}
    return log.Trim();
  }
  static int bad;
  static void Is(string name, string got, string want) { if (got != want) { bad++; Console.WriteLine("FAIL RcFinish " + name + ": ran [" + got + "], want [" + want + "]"); } }
  static int Main() {
    const string all = "alarms placeholder kids catchup season"; Lot lot = new Lot();
    Is("whole", Tail(0, null, lot), all);
    Is("whole, count differed", Tail(-21, null, lot), all);
    Is("failed reattach", Tail(0, "kept 0/1", lot), all);
    Is("failed reattach, count differed", Tail(-21, "reattach threw", lot), all);
    Is("page-in failed", Tail(-7, "page-in rc -7", lot), "");
    Is("no lot", Tail(0, null, null), "");
    sSgDue[1] = new List<ulong>();
    Is("owed, failed reattach", Tail(0, "kept 0/1", lot), all);
    equal = false; Is("owed, census differs", Tail(0, null, lot), all); equal = true;
    Is("owed, page-in failed", Tail(-7, "page-in rc -7", lot), "");
    Is("owed", Tail(0, null, lot), "alarms clear placeholder kids catchup season");
    Is("owed only once", Tail(0, null, lot), all);
    sSgDue[1] = new List<ulong>(); skip = "household";
    Is("owed, lot skipped", Tail(0, null, lot), "alarms skipped placeholder kids catchup season");
    return bad;
  }
}
`);
const tailExe = join(out, 'rcfinishtail-test.exe');
execFileSync(CSC, ['/nologo', '/nowarn:0219', '/platform:x86', '/langversion:5', `/out:${tailExe}`, join(out, 'rcfinishtail.cs'), join(SRC, 'CloudedIdentityCore.cs')], { stdio: 'inherit' });
try { execFileSync(tailExe, [], { encoding: 'utf8' }); } catch (e: any) { process.stdout.write(String(e.stdout ?? e)); bad++; }
if (!rc.includes('AcWorldReset();')) fail('world load / quit must drop captured alarms');
// no double fire: the startup check runs before any restore
if (!ac.includes('object made = ownerBack && targetBack ? AcStartupMade(m, owner, target, r, taken) : null;')) fail('apply must skip an alarm the startup already made');
// one startup timer answers for one carried alarm, and a timer the carry put back answers for none
if (!ac.includes('startup++; taken[made] = true;') || !/sAcAdd\.Invoke\(m, new object\[\] \{ t \}\);\s*taken\[t\] = true;/.test(ac)) fail('matched and restored timers must both be taken');
if (!ac.includes('new Dictionary<object, bool>(new CslRefEq())')) fail('taken must be keyed by the Timer object');
if (!ac.includes('r.Period = AcPeriod(t);') || !ac.includes('AcPeriod(t), r.Ticks, r.Period, day, minute)')) fail('the startup check must compare due time and period');
// §4.2 wide carry: sibling switch default off, needs the base switch; Global scanned only under it; stale removed; restored on its own manager
if (!src('Instantiator.cs').includes('[Tunable] public static bool kCloudedAlarmCarryAll = true;')) fail('kCloudedAlarmCarryAll must exist, default on');
if (!readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8').includes('<kCloudedAlarmCarryAll value="True" />')) fail('kCloudedAlarmCarryAll missing from TUNING_XML');
if (!ac.includes('return AcOn() && Instantiator.kCloudedAlarmCarryAll;')) fail('wide carry must need kCloudedAlarmCarry');
if (!/if \(all && AlarmManager\.Global != null\) seen \+= AcScan\(AlarmManager\.Global/.test(ac)) fail('Global scanned only under the wide switch');
if (!ac.includes('mgr.RemoveAlarm((AlarmHandle)sAcHandle.GetValue(t));')) fail('stale Global / owner-less timers must be removed at capture');
if (!ac.includes('AlarmManager m = r.Global ? AlarmManager.Global : mgr;') || !ac.includes('sAcAdd.Invoke(m, new object[] { t });')) fail('restore must go back to its own manager');
if (!ac.includes('owner != null || sCxOwner.GetValue(t) == null')) fail('an owner-less restore must look at owner-less timers only');
if (!ac.includes('kind == CloudedAlarmCarryCore.kTargetOther && CloudedAlarmCarryCore.RemoveStale(global, ownerRaw == null)')) fail('a Global timer EA would still fire must be left to EA');
if (!ac.includes('CloudedAlarmCarryCore.Replays(r.Global, owner != null, r.Data, ')) fail('Global and yielding alarms are never replayed by CxRun');
// §4.4 yielding alarms: the yielding bit goes back with the timer, a running callback holds the page-out, unequal counts are logged
if (!ac.includes('r.Data = (byte)(data & ~0x20);') || !ac.includes('sCxData.SetValue(t, r.Data);')) fail('the yielding bit must come back with the timer');
const wait = rc.indexOf('AcRunning(lot, vector)');
if (!(wait > 0 && wait < rc.indexOf('CloudedIc.OutBegin(lo, hi)', wait) && wait < cap)) fail('RcOut must wait for a running yielding alarm before anything is written');
if (!ac.includes('"clouded-alarmcarry: alarms unequal lot=0x"')) fail('carried and back unequal must be logged');
// the wait is per lot: it starts at the first refusal and ends when nothing runs, and at a world load
if (!ac.includes('if (cb == null) { sAcWait.Remove(lot.LotId); return null; }') || !/static void AcWorldReset\(\) \{[^}]*\bsAcWait\.Clear\(\);[^}]*\}/.test(ac)) fail('the running-alarm wait must be cleared when nothing runs and at a world load');
if (!ac.includes('if (!sAcWait.TryGetValue(lot.LotId, out since)) sAcWait[lot.LotId] = since = now;')) fail('the running-alarm wait must count from the first refusal');
// the trigger and the save loop look for this exact word
if (!src('CloudedSaveAll.cs').includes('answer.Contains("(retry)")') || !src('CloudedRecloudTrigger.cs').includes('SaveAllCore.After(own, sRtFirst, now)')) fail('the trigger must read "(retry)" from the answer');
// §4.4 ChildPlaceholder: EA's own StartAlarm, never a Sim call; after the carry at the page-in, at the world start, at a born / deferred page-in
const cph = src('ChildPlaceholderAlarm.cs');
if (!cph.includes('sCphStart.Invoke(p, null);') || !cph.includes('GetMethod("StartAlarm", kInstAll)')) fail('the placeholder must get its alarm from EA code');
if (/Rematerialize\(|Instantiate\(|\.Destroy\(|SetObjectToReset|SetPosition/.test(cph.replace(/\/\/.*/g, ''))) fail('the placeholder repair must never make, move, reset or delete anything');
const ph = fin.indexOf('CphPageIn(lot, "recloud"); CphCheckKids(lot, k.Id);');
if (!(ph > ap && rc.indexOf('CphNote(lot, id, rkDrop);') > cap)) fail('placeholder: noted at the page-out, repaired after AcApply');
const born = src('CloudedBorn.cs');
if (!born.includes('CphPageIn(lot, "pagein");') || !born.includes('CphWorldStart();')) fail('placeholder: repaired at the world start and at a deferred home\'s page-in');
if (!cph.includes('"childplaceholder: resident child without body and without placeholder sim="')) fail('a lost child must be logged');
console.log(bad === 0 ? 'cloudedalarmcarry run: PASS' : `cloudedalarmcarry run: ${bad} FAIL`);
process.exit(bad === 0 ? 0 : 1);
