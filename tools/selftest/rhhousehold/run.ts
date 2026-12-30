// Offline self-check of kCloudedRabbitHoleHousehold (docs/370 sec. 74): CloudedRhHouseholdCore rules, mutants, the reader table
// (readers.tsv: every reader classified, every G/S/P reader has its guard in CloudedRabbitHoleHousehold.cs) and the hook shape
// (household scope, fail closed). The game DLLs are not loadable here, so hooks are pinned by text.
//   node tools/selftest/rhhousehold/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RhHouseholdTest.cs');
const deps = [join(SRC, 'CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs')];
// csc of a mutant failed once in selftest-all (12-22), fine alone: a scanner can hold the just-run .exe that the next csc writes. The
// cloudinggates retry: only a csc write fault or a start without a status; a real compile error or a test exit never retries.
const transient = (e: any) => e?.status == null || /CS0016|being used by another process|cannot access the file/i.test(String(e?.stderr ?? '') + String(e?.stdout ?? ''));
function retrying(f: () => void): void {
  for (let i = 1; ; i++) {
    try { f(); return; } catch (e: any) {
      if (i < 4 && transient(e)) { Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 500 * i); continue; }
      console.log('csc: ' + String(e?.stdout ?? '').slice(0, 600)); throw e;
    }
  }
}
const build = (core: string, exe: string, stdio: 'inherit' | 'pipe') =>
  retrying(() => execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core, ...deps], { stdio }));
const exe = join(out, 'rhhousehold-test.exe');
build(join(SRC, 'CloudedRhHouseholdCore.cs'), exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const hh = readFileSync(join(SRC, 'CloudedRabbitHoleHousehold.cs'), 'utf8') + readFileSync(join(SRC, 'CloudedRhHhProSports.cs'), 'utf8');
const live = readFileSync(join(SRC, 'CloudedRabbitHoleLive.cs'), 'utf8');
const proxy = readFileSync(join(SRC, 'CloudedProxy.cs'), 'utf8');
const fixes = readFileSync(join(SRC, 'Fixes.cs'), 'latin1');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
must(/kCloudedRabbitHoleHousehold = true;/.test(inst), 'switch defaults on (1208r all-on)');
must(/<kCloudedRabbitHoleHousehold value="True" \/>/.test(bf), 'tuning xml lists the switch on');
must(/static bool RhHhOn\(\) \{ return RhLiveOn\(\) && Instantiator\.kCloudedRabbitHoleHousehold; \}/.test(hh), 'needs rh-live');
must(/ApplyCloudedRabbitHoleHousehold\(\);/.test(fixes), 'ApplyCloudedRabbitHoleHousehold called');
// scope: only household / selected / unknown-scope occupations park; NPCs keep the rh-live rule
must(/catch \(Exception\) \{ f\.Known = false; \}/.test(hh), 'fact throw = in (fail closed)');
must(/return RhScope\(kv\.Key\) == CloudedRhLiveCore\.kUnseen \? 'rabbit hole commute' : RhHhMust\(kv\.Key, o\)|RhHhMust\(kv\.Key, o\)/.test(live), 'household rows use the household rule');
must(/masked = RhHhMaskAll\(cm\);/.test(proxy) && /finally \{ if \(masked != null\) RhHhUnmask\(cm, masked\); \}/.test(proxy), 'FixHook masks household owner ids and always restores them');
// docs/370 sec. 159: every scope parks (the old household-only filter is gone); park needs the hold switch, every reader guard
// and every gate hook (RhParkOn), else the old hold (fail closed)
must(/sRhOwner\.SetValue\(c, ObjectGuid\.InvalidObjectGuid\)/.test(hh) && /if \(c == null \|\| c\.OwnerDescription == null\) continue;/.test(hh) && !/RhScope\(c\.OwnerDescription\) == CloudedRhLiveCore\.kUnseen\) continue;/.test(hh), 'every scope parks (sec. 159)');
must(/if \(!RhParkOn\(\) \|\| CbCount\(\) <= 0\) return null;/.test(hh), 'park off / readers not ok = no park (fail closed)');
must(/RhHhLotOf\(c\) == 0\) \{ CkNoMaskLog\([^;]*\); CbDiag\([^;]*\); continue; \}/.test(hh), 'a career with no unique out row is not masked (fail closed, logged)');
must(/RhHhNoPark\(c\) \? \"no-park\" : RhHhPsMaskThrows\(c\) \? \"ps-mask-throws\" : null;\s*if \(why != null\) \{ CkNoMaskLog\(c, why, g\); continue; \}/.test(hh) && hh.includes('static bool RhHhNoPark(Career c) { return c is ProSports && !RhHhPsOn(); }'), 'ProSports parks only with kCloudedRhHhProSports (docs/370 §130)');
// sv-clouded-proxy 1208: Career.OnStartup -> ScheduleCarpool runs inside EA's CareerManager.OnLoadFixup while the owner id is
// masked; the carpool guard must serve masked careers too, else the NRE aborts SimDescription.Fixup and PostLoadFixUp disposes the Sim
must(/sRhHhMasking\[c\] = g;/.test(hh) && /sRhOwner\.SetValue\(m\.C, m\.G\); sRhHhMasking\.Remove\(m\.C\);/.test(hh), 'masked careers are tracked for the fixup and dropped at unmask');
must(/if \(RhHhParkedOcc\(c\) \|\| sRhHhMasking\.ContainsKey\(c\)\)[^\n]*\n\s*\{\s*ulong id = RhHhLotOf\(c\);/.test(hh), 'carpool end lot comes from the row for a masked career (no NRE in the load fixup)');
must(/static void RhHhReset\(\) \{ sRhHhMasking\.Clear\(\);/.test(hh), 'mask set cleared on reset');
must(/c is ProSports && c\.OwnerDescription != null \? c\.OwnerDescription\.CreatedSim : null;\s*return s != null && s\.IsSelectable;/.test(hh), 'selectable ProSports is not masked (game-day carpool reads CareerLoc.Owner directly)');
must(/static bool RhHhPsOn\(\) \{ return RhHhOn\(\) && Instantiator\.kCloudedRhHhProSports; \}/.test(hh) && /kCloudedRhHhProSports = true;/.test(inst) && /<kCloudedRhHhProSports value="True" \/>/.test(bf), 'ProSports switch defaults on, needs the household switch');
must(/if \(c is ProSports && RhHhPsWindow\(\)\) f\.InWindow\+\+;/.test(hh), 'ProSports game-day window keeps the stadium in');
must(/RhHhPsOn\(\) && RhHhParkedOcc\(c\) \? RhHhPsLend\(c, "game-day carpool"\)/.test(hh) && /RhHhPsLend\(c, "game end"\)/.test(hh) && /RhHhPsLend\(c, "start game"\)/.test(hh), 'ProSports readers lent only when parked');
must(/try \{ EndOrig\(\); \} finally \{ RhHhUnlend\(l\); \}/.test(hh), 'ProSports lend always undone');
must(/"CreateWorkInteractionInstance", Type\.EmptyTypes, typeof\(RhHhWorkHook\)/.test(hh) && /if \(RhHhParkedOcc\(c\) && c\.OwnerDescription\.CreatedSim != null\) \{ sRhHhGuardHits\+\+; return RhHhStandIn\(c, null\); \}/.test(hh), 'work-trip choke point returns the stand-in for a parked job');
must(/while \(RhHhParkedOcc\(c\)\)/.test(hh) && /Actor\.InteractionQueue\.PushAsContinuation\(w, true\)/.test(hh), 'stand-in waits for the bind, then runs EA\'s interaction');
must(/RhHhBind\(d\)\) \{ RhHhAfterRebind\(d\);/.test(proxy), 'rebind of a parked Sim is EA\'s bind step only');
must(!/\w\.CareerLoc = /.test(hh), 'never the CareerLoc setter (clears the owner id)');
must(/"StartWorking", Type\.EmptyTypes, typeof\(RhHhStartHook\)/.test(hh) && /StartOrig\(\); RhHhCompensate/.test(hh), 'Career.StartWorking compensation hook after EA');
must(/RhHhDetach\(d, loc\); n\+\+; continue; \}/.test(live), 're-cloud parks workers before CareerLocation.Dispose');
must(/RhHhAfterRebind\(d\)/.test(proxy), 'rebind clears the parked set');
must(/"get_CareerLoc", Type\.EmptyTypes, typeof\(RhHhLocHook\)/.test(hh) && /\|\| !RhHhRhCaller\(\)\) return null;/.test(hh) && /return false;   \/\/ unknown caller: null/.test(hh), 'generic RH readers: getter hook serves only the two named frames, unknown callers keep null');
must(/name == "InRabbitHole" && d == typeof\(RabbitHole\.VisitRabbitHoleBase<>\)/.test(hh) && /name == "BeforeExitRabbitHoleAndRouteAway" && d == typeof\(RabbitHole\.RabbitHoleInteraction<,>\)/.test(hh), 'generic RH readers: frames matched on the generic definitions (mod subclasses calling base keep them)');
must(/return c != null && sRhLoc\.GetValue\(c\) == null;/.test(hh), 'parked check reads the field (no stack walk from our own code)');
must(/if \(\(!ps && !pj\) \|\| \(actor\.Occupation != null && jc == null\)\)/.test(hh) && /if \(!target\.CanBeUsedBy\(actor, false\)\) return;/.test(hh), 'car menu: EA body when nothing parked, CanBeUsedBy first otherwise');

// reader table: every census row is in the game table with the same class; a row without its guard (RhHhTodo) or an F row
// must leave the household rule failing closed (ReadersOk false, pinned by the core test)
const tsv = readFileSync(join(import.meta.dirname, 'readers.tsv'), 'utf8').split(/\r?\n/).slice(1).filter(l => l.trim());
let rows = 0, missing = 0, todo = 0, built = 0;
for (const l of tsv) {
  const [site, , , clsRaw] = l.split('\t');
  const cls = (clsRaw || '').trim();
  rows++;
  const key = 'new RhHhReader("' + site.replace(/"/g, '') + '", ' + "'" + cls + "', ";
  const at = hh.indexOf(key);
  const hook = at < 0 ? null : (hh.slice(at + key.length).match(/^(\w+)\)/) || [])[1];
  if (!hook) { missing++; console.log('reader not in the game table: ' + site); continue; }
  if (hook === 'RhHhTodo') todo++; else if (hook !== 'null') built++;
  if ((cls === 'W') !== (hook === 'null')) { missing++; console.log('hook does not fit the class: ' + site); }
}
must(rows >= 40, 'reader table has the census rows (' + rows + ')');
must(missing === 0, 'every census row in the game table with its class');
must(hh.includes('static bool RhHhTodo() { return false; }'), 'an unbuilt guard installs false (fail closed)');
must(hh.includes('sRhHhReadersOk = CloudedRhHouseholdCore.ReadersOk(cls, ok);'), 'readers gate the household rule');
// census check: every row maps to a guard that exists; the code table has exactly the census rows; unbuilt = RhHhTodo (lot stays in)
const codeRows = (hh.match(/new RhHhReader\("/g) || []).length;
must(codeRows === rows, `game table rows ${codeRows} = census rows ${rows}`);
let undef = 0;
for (const l of tsv) {
  const site = l.split('\t')[0].replace(/"/g, '');
  const at = hh.indexOf('new RhHhReader("' + site + '"');
  const g = at < 0 ? null : (hh.slice(at).match(/', (\w+)\)/) || [])[1];
  if (!g || (g !== 'null' && !new RegExp('static bool ' + g + '\\(\\)').test(hh))) { undef++; console.log('FAIL reader row without a defined guard: ' + site); }
}
must(undef === 0, 'every reader row names a defined guard');
console.log(`rhhousehold: readers ${rows}, guards built ${built}, to build ${todo} (household rows stay in until 0)`);

// mutants of the core: each must make the test fail
const core = readFileSync(join(SRC, 'CloudedRhHouseholdCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['parked job not pushed', '(bound || targetsOn && parked)', 'bound'],
  ['left job pushed', 'ownersCareer && hasLevel', 'hasLevel'],
  ['no level pushed', 'ownersCareer && hasLevel', 'ownersCareer'],
  ['double wait queued', 'if (targetsOn && parked && waiting) return kPushWaiting;', ''],
  ['stale switch ignored', 'if (!staleOn) return kPush;', ''],
  ['late leave logged as ours', 'hoursUntilStart >= lead - 5 / 60.0', 'true'],
  ['shift start not needed', 'hoursUntilStart > 0 && hoursUntilStart >= lead', 'hoursUntilStart >= lead'],
  ['missed start of an NPC', 'return household && ownCareer', 'return ownCareer'],
  ['missed start logged twice', 'shiftRuns && !logged', 'shiftRuns'],
  ['missed start with the lot in', 'inTime && parked', 'inTime'],
  ['unknown facts cloud', 'if (!f.Known) return', 'if (false) return'],
  ['unclassified reader clouds', 'if (!f.ReadersOk) return', 'if (false) return'],
  ['Sim at work clouds', 'if (f.AtLotOrInside > 0) return', 'if (f.AtLotOrInside > 9) return'],
  ['commute clouds', 'if (f.Commuting > 0) return', 'if (f.Commuting > 9) return'],
  ['on demand clouds', 'if (f.OnDemand > 0) return', 'if (f.OnDemand > 9) return'],
  ['game day ignored', 'if (!gameDay) return false;', 'if (gameDay) return false;'],
  ['game-day margin dropped', 'nowHour >= firstAlarmHour - kPageInMarginMinutes / 60.0', 'nowHour >= firstAlarmHour'],
  ['unknown schedule clouds', 'if (f.ScheduleUnknown > 0) return', 'if (f.ScheduleUnknown > 9) return'],
  ['window ignored', 'if (f.InWindow > 0) return', 'if (f.InWindow > 9) return'],
  ['no page-in margin', 'public const double kPageInMarginMinutes = 60;', 'public const double kPageInMarginMinutes = 0;'],
  ['page-in after the two-hour alarm', 'public const double kAlarmLeadMinutes = 120;', 'public const double kAlarmLeadMinutes = 30;'],
  ['overnight tail dropped', 'bool overnightTail = startHour + dayLengthHours > 24 && ', 'bool overnightTail = false && '],
  ['day off ignored', 'if (!workDay && leadStart >= 0 && !overnightTail) return false;', 'if (false) return false;'],
  ['compensation over-credits', 'double h = arrivalHour - waitMinutes / 60.0;', 'double h = arrivalHour - waitMinutes / 30.0;'],
  ['negative wait credited', 'if (!(waitMinutes > 0)) return arrivalHour;', 'if (waitMinutes == 0) return arrivalHour;'],
  ['F reader accepted', 'if (c != kGuarded && c != kSkip && c != kPageIn) return false;', 'if (c == \'?\') return false;'],
  ['missing guard accepted', 'if (!hookInstalled[i]) return false;', 'if (false) return false;'],
  ['compensation over-credits start', 'long back = (long)(waitMinutes * ticksPerMinute);', 'long back = (long)(waitMinutes * ticksPerMinute * 2);'],
  ['negative start wait credited', 'if (startedTicks <= 0 || !(waitMinutes > 0) || ticksPerMinute <= 0) return startedTicks;', 'if (startedTicks <= 0 || ticksPerMinute <= 0) return startedTicks;'],
  ['leave hour not clamped', 'Math.Min(avgReachHours, kAlarmLeadMinutes / 60.0)', 'avgReachHours'],
  ['end alarm outside window', 'public const double kEndMarginMinutes = 15;', 'public const double kEndMarginMinutes = 0;'],
  ['lost minutes not capped by the wait', 'return Math.Min(lateMin, waitMinutes);', 'return lateMin;'],
  ['early arrival credited', 'if (lateMin <= 0) return 0;', 'if (false) return 0;'],
  ['midnight wrap dropped', 'if (lateMin < -12 * 60) lateMin += 24 * 60;', 'if (false) lateMin += 24 * 60;'],
  ['credit per minute not per hour', 'ratePerHour * lostMinutes / 60.0', 'ratePerHour * lostMinutes / 30.0'],
  ['beeper: bound job swallowed', 'if (!parked || !markerChanged || !queueOk) return false;', 'if (!markerChanged || !queueOk) return false;'],
  ['beeper: marker ignored', 'if (!parked || !markerChanged || !queueOk) return false;', 'if (!parked || !queueOk) return false;'],
  ['beeper: callee throw swallowed', 'return topFrame == null || topFrame == "BeeperEventHandler" || topFrame == "BeepOrig";', 'return true;'],
  ['bad day length accepted', 'if (dayLengthHours <= 0 || dayLengthHours >= 24) return true;', 'if (false) return true;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedRhHouseholdCore.mutant.cs'), me = join(out, 'rhhousehold-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    build(mf, me, 'pipe');
    return testPasses(me, name, 120_000);
  })) killed++;
}
console.log(`rhhousehold: shape ${fails ? 'FAIL' : 'ok'}, mutations killed ${killed}/${mutants.length}`);
if (fails || killed !== mutants.length) process.exit(1);

// ---- docs/370 sec. 159 occupation gate (park-all careers): core matrix + branch coverage, core mutants, game-code shape + mutants ----
const gTest = join(import.meta.dirname, 'RhGateTest.cs');
const gDeps = [join(SRC, 'CloudedRhLiveCore.cs'), join(SRC, 'CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs')];
const gBuild = (core: string, exe: string, stdio: 'inherit' | 'pipe') =>
  retrying(() => execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, gTest, core, ...gDeps], { stdio }));
const gExe = join(out, 'rhgate-test.exe');
gBuild(join(SRC, 'CloudedRhGateCore.cs'), gExe, 'inherit');
execFileSync(gExe, [], { stdio: 'inherit' });
const gCore = readFileSync(join(SRC, 'CloudedRhGateCore.cs'), 'utf8');
const gCoreMutants: [string, string, string][] = [
  ['held treated as bound', 'if (state != kStParked && state != kStHeld)', 'if (state != kStParked)'],
  ['parked treated as bound', 'if (state != kStParked && state != kStHeld)', 'if (state != kStHeld)'],
  ['worker thread runs the gate', 'if (onWorker || reentry || !live)', 'if (reentry || !live)'],
  ['re-entry runs the gate', 'if (onWorker || reentry || !live)', 'if (onWorker || !live)'],
  ['not live runs the gate', 'if (onWorker || reentry || !live)', 'if (onWorker || reentry)'],
  ['held not put back', 'int a = state == kStHeld ? kUnhold : kNone;', 'int a = kNone;'],
  ['parked unheld', 'int a = state == kStHeld ? kUnhold : kNone;', 'int a = kUnhold;'],
  ['need ignored', 'if (!need) {', 'if (false) {'],
  ['no page-in', 'return a | kPageIn;', 'return a;'],
  ['household add into NPC households pages in', 'if (entry == kEnHouseholdAdd) return targetIsPlayer;', 'if (entry == kEnHouseholdAdd) return true;'],
  ['household creation skipped', 'return scope == CloudedRhLiveCore.kHousehold || windowDue;', 'return windowDue;'],
  ['NPC creation storms', 'return scope == CloudedRhLiveCore.kHousehold || windowDue;', 'return true;'],
  ['unknown entry pages in', 'return entry >= 0 && entry < kEntries;', 'return true;'],
  ['leave: bound career deferred', 'if (!parked) { LastLeave = 0; return kLnRun; }', 'if (false) { LastLeave = 0; return kLnRun; }'],
  ['leave: disposing description deferred', 'if (!ownerValid) { LastLeave = 1; return kLnRun; }', 'if (false) { LastLeave = 1; return kLnRun; }'],
  ['leave: EA invalid reason deferred', 'if (reason != kReasonInvalid || !modCaller)', 'if (reason != kReasonInvalid)'],
  ['leave: any mod reason deferred', 'if (reason != kReasonInvalid || !modCaller)', 'if (!modCaller)'],
  ['leave: mod pre-init leave runs', 'if (reason != kReasonInvalid || !modCaller)', 'if (true)'],
  ['leave: resolve without a building', 'if (bindNow) { LastLeave = 3; return kLnResolve; }', 'if (true) { LastLeave = 3; return kLnResolve; }'],
  ['leave: never resolves', 'if (bindNow) { LastLeave = 3; return kLnResolve; }', 'if (false) { LastLeave = 3; return kLnResolve; }'],
  ['leave: defer drops (runs)', 'LastLeave = 4; return kLnDefer;', 'LastLeave = 4; return kLnRun;'],
  ['reloc: our bind blocked', 'return parked && !valueNull && !sameOwner && !ours;', 'return parked && !valueNull && !sameOwner;'],
  ['reloc: same building blocked', 'return parked && !valueNull && !sameOwner && !ours;', 'return parked && !valueNull && !ours;'],
  ['reloc: never blocked', 'return parked && !valueNull && !sameOwner && !ours;', 'return false;'],
  ['defer: obsolete ignored', 'if (!ownerValid || !current) return kDsObsolete;', 'if (!ownerValid) return kDsObsolete;'],
  ['defer: rerun while parked', 'if (parked) return kDsWait;', 'if (false) return kDsWait;'],
  ['defer: rerun after a good bind', 'return locValid ? kDsResolved : kDsRerun;', 'return kDsRerun;'],
  ['defer: dropped when the reason holds', 'return locValid ? kDsResolved : kDsRerun;', 'return kDsResolved;'],
  ['frames: EA counted as a mod', 'case "Sims3Metadata": case "Sims3StoreObjects": return 1;', 'case "Sims3Metadata": case "Sims3StoreObjects": return 2;'],
  ['pick: our assembly counted', 'if (asm[i] == null || asm[i] == "?" || asm[i] == ours) continue;', 'if (asm[i] == null || asm[i] == "?") continue;'],
  ['pick: unreadable row counted as a mod', 'if (asm[i] == null || asm[i] == "?" || asm[i] == ours) continue;', 'if (asm[i] == null || asm[i] == ours) continue;'],
  ['pick: leave chain counted', 'if (meth[i] == "LeaveJob" || meth[i] == "LeaveJobNow") continue;', 'if (meth[i] == "LeaveJobNow") continue;'],
  ['pick: override chain counted', 'if (meth[i] == "LeaveJob" || meth[i] == "LeaveJobNow") continue;', 'if (meth[i] == "LeaveJob") continue;'],
  ['pick: runtime frame decides', 'if (k == 0) continue;', ''],
  ['pick: stops at a runtime frame', 'if (k == 0) continue;', 'if (k == 0) return 0;'],
  ['parse: broken row kept', 'if (a <= 0 || b < 0) continue;', 'if (a < 0) continue;'],
  ['parse: no capacity stop', 'for (int i = 0; i <= len && n < asm.Length; i++)', 'for (int i = 0; i <= len; i++)'],
  ['parse: last row dropped', 'for (int i = 0; i <= len && n < asm.Length; i++)', 'for (int i = 0; i < len && n < asm.Length; i++)'],
  ['parse: length not clamped', 'if (len > buf.Length) len = buf.Length;', ''],
  ['frames: runtime counted', 'if (assembly == null || assembly == "mscorlib" || assembly == "System" || assembly == "System.Xml") return 0;', 'if (assembly == null) return 0;'],
  ['overrides: root included', 't == null || t == root || ', 't == null || '],
  ['overrides: unrelated class', ' || !root.IsAssignableFrom(t) || ', ' || '],
  ['overrides: open generic', ' || t.ContainsGenericParameters || ', ' || '],
  ['overrides: skip ignored', ' || (skip != null && skip.Contains(t))) continue;', ') continue;'],
  ['overrides: abstract included', 'if (m == null || m.IsAbstract || !m.IsVirtual) continue;', 'if (m == null || !m.IsVirtual) continue;'],
  ['overrides: hiding / new-virtual chain included', 'if (b == null || !b.DeclaringType.IsAssignableFrom(root)) continue;', 'if (b == null) continue;'],
  ['unhookedown: hooked set ignored', 'if (b.GetMethod(name, decl, null, args, null) != null && !hooked.Contains(b)) return b;', 'if (b.GetMethod(name, decl, null, args, null) != null) return b;'],
  ['unhookedown: root walked', 'for (Type b = t; b != null && b != root && root.IsAssignableFrom(b); b = b.BaseType)', 'for (Type b = t; b != null && root.IsAssignableFrom(b); b = b.BaseType)'],
  ['unhookedown: own type only', 'for (Type b = t; b != null && b != root && root.IsAssignableFrom(b); b = b.BaseType)', 'for (Type b = t; b == t && b != root && root.IsAssignableFrom(b); b = b.BaseType)'],
  ['unhookedown: subtree ignored', 'for (Type b = t; b != null && b != root && root.IsAssignableFrom(b); b = b.BaseType)', 'for (Type b = t; b != null && b != root; b = b.BaseType)'],
  ['bind before the building is made', 'return buildingReady ? kBind : kLend;', 'return kBind;'],
  ['never binds', 'return buildingReady ? kBind : kLend;', 'return kLend;'],
  ['orphan: owed without a stand-in', 'return standInNoBuilding && !stillInManager;', 'return !stillInManager;'],
  ['orphan: owed while still employed', 'return standInNoBuilding && !stillInManager;', 'return standInNoBuilding;'],
  ['workplace: leaver counted', 'return !isLeaver && leftOwner != 0 && owner == leftOwner && guid == leftGuid;', 'return leftOwner != 0 && owner == leftOwner && guid == leftGuid;'],
  ['workplace: no owner id matches', 'return !isLeaver && leftOwner != 0 && owner == leftOwner && guid == leftGuid;', 'return !isLeaver && owner == leftOwner && guid == leftGuid;'],
  ['workplace: any building', 'return !isLeaver && leftOwner != 0 && owner == leftOwner && guid == leftGuid;', 'return !isLeaver && leftOwner != 0 && guid == leftGuid;'],
  ['workplace: any career', 'return !isLeaver && leftOwner != 0 && owner == leftOwner && guid == leftGuid;', 'return !isLeaver && leftOwner != 0 && owner == leftOwner;'],
];
let gKilled = 0;
for (const [name, from, to] of gCoreMutants) {
  if (!gCore.includes(from)) { console.log('FAIL gate core mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedRhGateCore.mutant.cs'), me = join(out, 'rhgate-mutant.exe');
  writeFileSync(mf, gCore.replace(from, to));
  gBuild(mf, me, 'pipe');
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL gate core mutant survived: ' + name); } catch { gKilled++; }
}

// game code: text pins (the game DLLs are not loadable here); each game mutant must break at least one pin
type Src = { hh: string; live: string; proxy: string; gate: string; recloud: string; born: string; away: string };
type Src = { hh: string; live: string; proxy: string; gate: string; recloud: string; born: string; slots: string };
const lf = (t: string) => t.replace(/\r\n/g, '\n');
const srcNow: Src = {
  hh: lf(hh), live: lf(live), proxy: lf(proxy),
  gate: lf(readFileSync(join(SRC, 'CloudedRhGate.cs'), 'utf8')),
  recloud: lf(readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8')),
  born: lf(readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8')),
  away: lf(readFileSync(join(SRC, 'CloudedRhAway.cs'), 'utf8')),
  slots: lf(readFileSync(join(SRC, 'CloudedRhGateSlots.cs'), 'utf8')),
};
const before = (code: string, entry: string, orig: string) =>
  new RegExp('long \\w+ = RhGate\\([^;]*CloudedRhGateCore\\.' + entry + '[^;]*\\);[^\\n]*\\n\\s*(\\{[^\\n]*\\n\\s*)?try \\{ (return )?' + orig + '\\(').test(code);
function gatePins(x: Src): string[] {
  const bad: string[] = [];
  const pin = (ok: boolean, what: string) => { if (!ok) bad.push(what); };
  // the gate runs before EA's body at every change entry (a gate after the body would let EA drop / misread the career)
  pin(before(x.gate, 'kEnAcquire', 'AcqOrig'), 'AcquireOccupation gated before EA');
  // docs/370 sec. 159.1: every outermost leave frame decides before EA's body (LeaveJob gate inside RhLjEnter)
  const enter = (code: string, call: string, orig: string) =>
    code.split(`long l = RhLjEnter(${call});`).slice(1).some(t => /^[^\n]*\n\s*if \(l == kLjSkip\) return;\n\s*try \{ /.test(t) && t.split('\n')[2].includes(`try { ${orig}; } finally { RhLjExit(l); }`));
  pin(/sRhLjDeferred\+\+;\s*RhLjLog\(/.test(x.gate), 'defer path leaves the depth alone until its skip');
  pin(enter(x.gate, '(Career)(object)this, (int)reason, "leave job", true', 'LeaveOrig(showTNS, reason)'), 'Career.LeaveJob: outermost decision + gate before EA');
  pin(enter(x.hh, '(Career)(object)this, (int)reason, "leave job", false', 'LeaveOrig(reason)'), 'Career.LeaveJobNow: outermost decision before EA');
  pin(enter(x.hh, '(Career)(object)this, (int)reason, "leave school", false', 'LeaveOrig(reason)'), 'School.LeaveJobNow: outermost decision before EA');
  // sec. 159.2: every override (EA + mods) found at load gets a pool slot; each slot decides / gates before the override's body
  for (const [n, r, args, typ] of [['LeaveJobNow', 'kRhSlotsLjn', 'new Type[] { lr }, new Type[] { typeof(School) }', 'Career'], ['LeaveJob', 'kRhSlotsLj', 'new Type[] { typeof(bool), lr }, null', 'Career'], ['PromoteIfShould', 'kRhSlotsProm', 'Type.EmptyTypes, null', 'Career'], ['DemoteSim', 'kRhSlotsDem', 'Type.EmptyTypes, null', 'Career'], ['LevelUp', 'kRhSlotsLvl', 'Type.EmptyTypes, null', 'XpBasedCareer']])
    pin(x.gate.includes(`ok &= RhLjHookAll(types, typeof(${typ}), "${n}", ${args}, ${r}, seen);`), 'load scan of overrides: ' + n);
  const slotN = (k: string) => (x.slots.match(new RegExp('public class RhS' + k + '[0-9]{2} ', 'g')) || []).length;
  const slotBody = (k: string, body: string) => x.slots.split('public class RhS' + k).slice(1).filter(t => t.includes(body)).length;
  const inArr = (k: string) => (x.slots.match(new RegExp('typeof[(]RhS' + k + '[0-9]{2}[)]', 'g')) || []).length;
  for (const [k, body] of [['Ljn', 'long l = RhLjEnter((Career)(object)this, (int)r, "leave job", false); if (l == kLjSkip) return; try { O(r); } finally { RhLjExit(l); }'], ['Lj', 'long l = RhLjEnter((Career)(object)this, (int)r, "leave job", true); if (l == kLjSkip) return; try { O(showTNS, r); } finally { RhLjExit(l); }'], ['Prom', 'RhGate(((Career)(object)this).OwnerDescription, CloudedRhGateCore.kEnLevel, false); try { return O(); }'], ['Dem', 'RhGate(((Career)(object)this).OwnerDescription, CloudedRhGateCore.kEnLevel, false); try { O(); }'], ['Lvl', 'RhGate(((Occupation)(object)this).OwnerDescription, CloudedRhGateCore.kEnLevel, false); try { O(); }']] as [string, string][])
    pin(slotN(k) > 0 && slotBody(k, body) === slotN(k) && inArr(k) === slotN(k), `every ${k} slot gates before the override body and is in its pool (${slotN(k)})`);
  pin(/foreach \(Assembly a in AppDomain\.CurrentDomain\.GetAssemblies\(\)\)/.test(x.gate) && /catch \(ReflectionTypeLoadException x\) \{ foreach \(Type t in x\.Types\) if \(t != null\) types\.Add\(t\); \}/.test(x.gate), 'every loaded assembly scanned (a partly loadable mod assembly too)');
  pin(/bool done = next < pool\.Length && Patch\(t, name, args, pool\[next\], "H", "O"\);/.test(x.gate) && /next\+\+; sRhLjHookMethods\+\+;/.test(x.gate), 'each override on its own slot');
  pin(/if \(ea\) ok = false;/.test(x.gate), 'an unhooked EA override disables park (fail closed)');
  pin(/sRhLjHooked\[t\] = true;/.test(x.gate) && /RhLjLog\("cloudedborn: rhleave partial type="/.test(x.gate), 'partial ceiling kept for a mod override left without a slot');
  pin(x.gate.includes('ok &= Patch(typeof(Career), "set_CareerLoc"') && x.gate.includes('public void SetHook(CareerLocation value) { if (RhLjBlockReloc((Career)(object)this, value)) return; SetOrig(value); }'), 'relocation setter hooked before EA');
  pin(/sHkGateLjn = RhLjInstall\(\);/.test(x.gate) && /sHkGateCreate && sHkGateLjn; \}/.test(x.gate), 'pre-init leave hooks required for park (fail closed)');
  // inner frames only lend; the depth always comes back
  pin(/if \(sLjDepth > 0 \|\| d == null\) \{ sLjDepth\+\+; return RhHhParkedOcc\(c\) \? RhHhLend\(d, why\) : 0; \}/.test(x.gate), 'inner leave frames lend only');
  pin(/static void RhLjExit\(long l\)\s*\{\s*List<RhHhLent> lent = SaveHold\.Get<List<RhHhLent>>\(l\);\s*if \(l != 0 && lent == null\) return;[^\n]*\n\s*if \(sLjDepth > 0\) sLjDepth--;\s*RhLjOrphanLeave\(lent\);\s*RhHhUnlend\(l\);\s*\}/.test(x.gate), 'exit: nothing for a number without a record, else restores depth, owes the orphan-leave step, then unlends');
  // docs/1016 sec. 20: the hooks keep a SaveHold number, never the list (the game cannot save it in a sleeping frame)
  pin(/static long RhHhLend\(SimDescription only, string why\) \{ return only == null \? 0 : SaveHold\.Put\(RhHhLendCore\(only, why\)\); \}/.test(x.hh) && /return SaveHold\.Put\(lent\);/.test(x.gate), 'a lend is a SaveHold record');
  pin(/static void RhHhUnlend\(long held\)\s*\{\s*List<RhHhLent> lent = SaveHold\.Get<List<RhHhLent>>\(held\);\s*SaveHold\.Drop\(held\);\s*if \(lent == null\) return;/.test(x.hh), 'unlend: Get, Drop, and nothing for a missing record');
  pin(![x.hh, x.gate, x.slots].some(c => /List<RhHhLent> \w+ = Rh/.test(c)), 'no hook holds the list of lent careers');
  // docs/370 §199: a leave on a stand-in without its building (Urnstone world-builder deaths) gets EA's per-worker step
  { const a = x.gate.indexOf('static void RhLjOrphanLeave('), b = x.gate.indexOf('catch (Exception e) { ShortcutLog("cloudedborn: rhleave orphan cleanup threw', a), body = a > 0 && b > a ? x.gate.slice(a, b) : '';
    pin(body.includes('bool inMgr = cm != null && (cm.Occupation == x.C || cm.School == x.C);') && body.includes('CloudedRhGateCore.OrphanLeaveOwed(x.L.Owner == null, inMgr)'), 'orphan step only after a leave on an ownerless stand-in');
    pin(body.includes('new List<SimDescription>(sRhHhParked.Keys)') && body.includes('foreach (SimDescription w in sRhHeld.Keys) if (!sRhHhParked.ContainsKey(w)) ws.Add(w);') && body.includes('h == null ? null : h.Job, h == null ? null : h.School'), 'orphan step walks parked and held careers (vanilla Workers of the out building)');
    pin(body.includes('CloudedRhGateCore.SameWorkplace(w == dead, (ulong)c.Guid, (ulong)x.C.Guid, ((ObjectGuid)sRhOwner.GetValue(c)).Value, x.G.Value)'), 'orphan step matches career guid + owner id');
    pin(body.includes('c.RemoveCoworker(dead);') && body.includes('if (c.Boss == dead) { c.SetBoss(null); boss++; }'), "orphan step = EA's RemoveCoworker + boss reset"); }
  pin((x.gate.match(/sLjDepth--;\s*return kLjSkip;/g) || []).length === 2, 'both skip paths restore the depth');
  // the pre-init caller: a mod's invalid-location leave of a parked career; deferred, never dropped
  pin(/bool mod = reason == CloudedRhGateCore\.kReasonInvalid && RhLjModCaller\(out who, out by\);/.test(x.gate), 'mod caller read for kJobBecameInvalid');
  // sec. 159.3: native frames first, the managed StackTrace only when native has no answer; both through PickCaller; by= logged
  const mc = x.gate.slice(x.gate.indexOf('static bool RhLjModCaller('), x.gate.indexOf('static bool RhLocValid('));
  const iNat = mc.indexOf('CloudedIc.CallerFrames(buf)'), iSt = mc.indexOf('new System.Diagnostics.StackTrace(');
  pin(iNat > 0 && iSt > iNat, 'native CallerFrames asked before the managed StackTrace');
  pin(/if \(k != 0\) \{ by = "native"; return k == 2; \}/.test(mc), 'native decides only with a row outside the chain');
  pin(/if \(k != 0\) \{ by = "managed"; return k == 2; \}/.test(mc), 'managed fallback decides with a row');
  pin((mc.match(/CloudedRhGateCore\.PickCaller\(/g) || []).length === 2, 'both paths use the one PickCaller rule');
  pin(/return false;\s*\/\/ unknown caller: EA's rule/.test(mc), 'no answer from either = EA rule');
  pin((x.gate.match(/" by=" \+ by/g) || []).length === 4, 'by=native|managed on the three rhleave lines and the unparked-leave diag');
  pin(/public static int CallerFrames\(char\[\] buf\) \{ return Fixes\.CbLive\(\) && buf != null && CloudedNative\.Version\(\) >= 10 \? CloudedNative\.CallerFrames\(buf\) : -1; \}/.test(x.born), 'CallerFrames guarded by CbLive and ic version 10');
  pin(/bool bindNow = mod && GameStates\.IsLiveState && !OnWorker\(\) && RhBindable\(d\);/.test(x.gate), 'resolve binds only on the live sim thread with the building ready');
  pin(/a = CloudedRhGateCore\.LeaveNow\(true, d\.IsValidDescription, reason, mod, bindNow\);/.test(x.gate), 'LeaveNow decides');
  pin(/if \(RhLocValid\(c\)\) \{ sRhLjResolved\+\+;[^\n]*sLjDepth--; return kLjSkip; \}\s*a = CloudedRhGateCore\.kLnDefer;/.test(x.gate), 'resolve skips only with a valid location, else defers');
  pin(/sRhLjLeave\[c\] = reason;/.test(x.gate), 'defer keeps the call with its reason');
  pin(/if \(a == CloudedRhGateCore\.kLnGate \|\| leaveJob\) l = RhGate\(d, CloudedRhGateCore\.kEnLeave, false\);/.test(x.gate), 'other leaves: the gate as before');
  pin(/RhLjStep\(\);[^\n]*\n\s*if \(sRhHeld\.Count == 0\) return;/.test(x.proxy), 'deferred step runs every RhTick, before the held check');
  pin(/int s = CloudedRhGateCore\.DeferStep\(d != null && d\.IsValidDescription, current, parked, RhLocValid\(c\)\);\s*if \(s == CloudedRhGateCore\.kDsWait\) return;/.test(x.gate), 'deferred step waits while parked');
  pin(/bool current = held \|\| \(cm != null && \(cm\.Occupation == c \|\| cm\.School == c\)\);/.test(x.gate) && /bool parked = held \|\| RhHhParkedOcc\(c\);/.test(x.gate), 'held careers count as current and parked');
  pin(/MethodInfo m = c\.GetType\(\)\.GetMethod\("LeaveJobNow"[^\n]*\n[^\n]*Bind\(typeof\(Action<Career\.LeaveJobReason>\), c, m\)\)\(\(Career\.LeaveJobReason\)reason\);/.test(x.gate), 'rerun calls the most-derived LeaveJobNow with the kept reason');
  pin(/else c\.CareerLoc = to;/.test(x.gate) && /to\.Workers\.Remove\(d\);/.test(x.gate), 'relocation rerun / stray Workers entry removed');
  pin(/if \(g == ObjectGuid\.InvalidObjectGuid\) return false;\s*bool same = /.test(x.gate), 'a new career EA assigns (no owner id) is never held back');
  pin(/if \(!CloudedRhGateCore\.BlockReloc\(true, value == null, same, sRhGating \|\| sRhRebind\)\) return false;/.test(x.gate), 'relocation: our own bind / gate pass');
  pin(/RhLjReset\(\); \}/.test(x.gate) && /sRhLjLeave\.Clear\(\); sRhLjReloc\.Clear\(\); sLjDepth = 0;/.test(x.gate), 'reset clears the deferred calls (statics only, nothing saved)');
  pin(/string ours = typeof\(Fixes\)\.Assembly\.GetName\(\)\.Name;/.test(x.gate) && (x.gate.match(/, ours, out who\)/g) || []).length === 2, 'caller frame skips our hooks (our assembly name to PickCaller on both paths; the chain rule is PickCaller\'s)');
  pin(before(x.gate, 'kEnLevel', 'PromOrig') && before(x.gate, 'kEnLevel', 'DemOrig') && before(x.gate, 'kEnLevel', 'XpOrig'), 'promote / demote / level-up gated before EA');
  pin(before(x.gate, 'kEnHouseholdAdd', 'AddOrig'), 'Household.Add gated before EA');
  pin(/long all = RhGateActive\(newHousehold\);\s*try \{ ActiveOrig\(newHousehold, bForce\); \} finally \{ RhHhUnlend\(all\); \}/.test(x.gate) && /all = RhHhJoin\(all, RhGate\(d, CloudedRhGateCore\.kEnActiveChange, true\)\);/.test(x.gate), 'active household change gated before EA');
  pin(/RhGate\(RhCmOwner\(cm\), CloudedRhGateCore\.kEnAssignJob, false\), p = RhHhLendPeers\(cm\);\s*try \{ return JobOrig\(c\); \}/.test(x.hh), 'AssignJob gated before EA');
  pin(/RhGate\(RhCmOwner\(cm\), CloudedRhGateCore\.kEnAssignSchool, false\), p = RhHhLendPeers\(cm\);\s*try \{ return SchoolOrig\(school\); \}/.test(x.hh), 'AssignSchool gated before EA');
  pin(/RhGate\(d, CloudedRhGateCore\.kEnDescSchool, false\);[^\n]*\n\s*try\s*\{[\s\S]{0,400}return AssignOrig\(debugCreateCareer\);/.test(x.hh), 'SimDescription.AssignSchool gated before EA');
  pin(/CreateOrig\(\);\s*Sim s = \(Sim\)\(object\)this;\s*RhHhUnlend\(RhGate\(s\.SimDescription, CloudedRhGateCore\.kEnCreation, false\)\);/.test(x.gate), 'creation gate after EA (wake -> FixHook -> gate)');
  for (const m of ['AcquireOccupation', 'LeaveJob', 'PromoteIfShould', 'DemoteSim', 'LevelUp', 'Add', 'CheckForChangeInActiveHousehold', 'OnCreation'])
    pin(new RegExp('Patch\\([^;]*"' + m + '"').test(x.gate), 'gate hook installed: ' + m);
  pin(/static bool RhParkOn\(\) \{ return Instantiator\.kCloudedRabbitHoleHold && sRhHhReadersOk && RhGateOk\(\); \}/.test(x.gate), 'park needs every gate hook (fail closed)');
  pin(/RhGateInstall\(\);/.test(x.hh), 'gate installed with the reader guards');
  // never a drop: worker / re-entry yields, unhold only fills an empty slot
  pin(/CloudedRhGateCore\.Gate\(st, GameStates\.IsLiveState, OnWorker\(\), sRhGating, need\)/.test(x.gate), 'gate yields off thread / re-entry / outside live');
  pin(/if \(cur == null\) \{ fi\.SetValue\(cm, o\); any = true; \}/.test(x.gate), 'unhold never overwrites a slot');
  pin(/sRhGating = true;[\s\S]{0,1200}finally \{ sRhGating = false; \}/.test(x.gate), 're-entry flag always cleared');
  // scope: household / selected / unknown = household; the household rule needs its switch; Household.Add target
  pin(/if \(!RhHhOn\(\) && RhScope\(d\) == CloudedRhLiveCore\.kHousehold\) return "rabbit hole bound job";/.test(x.hh), 'household parked lot stays in without the household switch');
  pin(/if \(!RhHhOn\(\) && RhScope\(d\) == CloudedRhLiveCore\.kHousehold\) return false;/.test(x.hh), 'household re-cloud refused without the household switch');
  pin(/act == null \|\| act == me\);   \/\/ no active household = unknown = player/.test(x.gate), 'Household.Add: player household or unknown = household');
  pin(/RhScope\(kv\.Key\) != CloudedRhLiveCore\.kUnseen \|\| sRhHhParked\.ContainsKey\(kv\.Key\)\) \{ string hw = RhHhMust\(kv\.Key, o\);/.test(x.live), 'parked NPCs follow the facts rule (no creation storm)');
  // every scope parks; mask add / remove; owner record
  pin(/if \(c == null \|\| c\.OwnerDescription == null\) continue;\s*ObjectGuid g = \(ObjectGuid\)sRhOwner\.GetValue\(c\);/.test(x.hh) && !/OwnerDescription\) == CloudedRhLiveCore\.kUnseen/.test(x.hh), 'mask: every scope');
  pin(/sRhHhMasking\[c\] = g;/.test(x.hh), 'mask add recorded');
  pin(/sRhOwner\.SetValue\(m\.C, m\.G\); sRhHhMasking\.Remove\(m\.C\);/.test(x.hh), 'mask removed with the id restore');
  pin(/if \(sRhParkLot\.TryGetValue\(c, out rec\)\) return rec;/.test(x.hh) && /rec = RhRecLot\(og\);\s*if \(rec != 0\) \{ sRhParkLot\[c\] = rec; return rec; \}/.test(x.hh), 'owner record read first (no one-building limit)');
  pin(/sRhParkLot\[c\] = owner\.LotCurrent\.LotId;/.test(x.hh), 'detach writes the owner record');
  pin(!/c\.Locations\.Count == 1/.test(x.hh), 'no one-building limit at re-cloud park');
  // G5: refusal + detach in one function, called before every rabbit-hole page-out
  pin(/string r = RhRecloudRefusal\(lot\);\s*if \(r != null\) return r;\s*RhRecloudDetach\(lot\);\s*return null;/.test(x.live), 'RhRecloudGate: refusal before detach');
  pin(/if \(why == null\) why = RhRecloudGate\(lot\);/.test(x.recloud), 'RcOut calls RhRecloudGate before the page-out');
  pin(/\n        static int RhRecloudDetach\(Lot lot\)/.test(x.live) && (Object.values(x).join('\n').match(/RhRecloudDetach\(lot\);/g) || []).length === 1, 'RhRecloudDetach is private and has exactly one caller (RhRecloudGate)');
  // G4 active careers pinned
  pin(/AcScanBegin\(\);/.test(x.born) && /if \(r == CloudedCore\.kCloudable\) r = AcMust\(id\);/.test(x.born), 'active-career lots pinned in the scan');
  pin(/if \(o == null \|\| !o\.IsActive\) continue;\s*ulong id = o\.ActiveCareerLotID;/.test(x.gate), 'active-career lot read from EA (household + instantiated)');
  // follow-up 1: household active-career lots stay in under every switch config (no switch gate before the scan)
  pin(/static void AcScanBegin\(\)\s*\{\s*sAcLots\.Clear\(\);\s*try\s*\{/.test(x.gate), 'active-career pin runs whenever clouding is on (no switch gate)');
  // careers census (1208o sv-l1-prosports: EA's boss pick of a job the household left differs between games): picks seen at any
  // census or before a harness job change stay out of the compare; only bosses / coworkers of the active household's jobs count
  const has = (code: string, ...parts: string[]) => { let at = 0; for (const p of parts) { at = code.indexOf(p, at); if (at < 0) return false; at += p.length; } return true; };
  pin(x.proxy.includes(' || sCbPickSeen.ContainsKey(kv.Key)) picks++;'), 'careers compare skips picks seen earlier');
  pin(x.proxy.includes('CkNotePicks(pick);\n            CkNotePicks(sCbPickSeen);'), 'every census notes the household picks');
  pin(has(x.proxy, 'static void CkNotePicks(', 'Household hh = Household.ActiveHousehold;', 'if (o.Boss != null) into[CkKey(o.Boss)] = true;', 'static string CkKey('), 'picks = active household job bosses / coworkers only');
  { const a = x.proxy.indexOf('static void CkNotePicks('), b = x.proxy.indexOf('static string CkKey(');
    pin(a > 0 && b > a && x.proxy.slice(a, b).split('into[').length === 3, 'picks add the boss and coworkers, nothing else (household Sims stay strict)'); }
  pin(has(x.away, 'CkNotePicks(sCbPickSeen);', 'bool ok = s.AcquireOccupation(p);'), 'prosports-join notes the left job picks first');
  pin(has(x.gate, 'CkNotePicks(sCbPickSeen);', 'bool ok = who.CareerManager.AcquireOccupation(ap);'), 'rhjoin notes the left job picks first');
  pin(has(x.gate, 'string before = RhOcc(old), r;\n            CkNotePicks(sCbPickSeen);', 'bool ok = cm.AcquireOccupation(ap);'), 'rhgate notes the changed job picks first');
  // careers drop diag: logs EA's silent drop and an unparked leave, never reads Career.Locations (its hook pages lots in)
  pin(has(x.proxy, 'Occupation pre = CbCount() > 0 ? cm.Occupation : null;', 'try { FixOrig(); }', 'if (pre != null && cm.Occupation == null) { CkDropNote(pre.OwnerDescription, "load-drop", "CareerManager.OnLoadFixup"); CkDropLog("load-drop"'), 'load-drop logged around the fixup');
  { const a = x.proxy.indexOf('static void CkDropLog('), b = x.proxy.indexOf('static string CkWhere(');
    pin(a > 0 && b > a && !x.proxy.slice(a, b).includes('.Locations'), 'drop diag reads no Career.Locations'); }
  pin(x.gate.includes('if (CkDropRoom("leave-run")) { RhLjModCaller(out who, out by); CkDropLog("leave-run"'), 'unparked leave logged while clouded');
  // 1209 log gaps: own cap per kind (60 each), leave of an unbound job of a school-parked Sim, why a career was not masked at load
  pin(has(x.proxy, 'static bool CkDropTake(string kind)', 'if (n >= 60) return false;', 'static void CkDropLog('), 'one 60-line cap per kind');
  pin(x.proxy.includes('if (!CkDropTake(kind)) return;') && x.proxy.includes('if (!CkDropTake("load-nomask")) return;'), 'load-nomask and the drop kinds keep their own caps');
  pin(has(x.gate, 'hk.Job != c && hk.School != c', 'CkDropLog("leave-unbound"'), 'leave-unbound logged for a job that is not the held one');
  pin(has(x.hh, 'string why = g == ObjectGuid.InvalidObjectGuid ? "no-owner-id"', '"owner-exists"', 'CkNoMaskLog(c, why, g); continue;', 'CkNoMaskLog(c, "location-unregistered", g)'), 'load-nomask names why a career is not masked');
  { const a = x.proxy.indexOf('static void CkNoMaskLog('), b = x.proxy.indexOf('static string CkWhere(');
    pin(a > 0 && b > a && !x.proxy.slice(a, b).includes('.Locations') && x.proxy.slice(a, b).includes('careers load-nomask sim=') && x.proxy.slice(a, b).includes(' reason=') && x.proxy.slice(a, b).includes(' owner=') && x.proxy.slice(a, b).includes(' lot=0x') && x.proxy.slice(a, b).includes(' born='), 'load-nomask line shape, no Career.Locations read'); }
  { const a = x.hh.indexOf('static List<RhHhMask> RhHhMaskAll('), b = x.hh.indexOf('sealed class', a), body = x.hh.slice(a, x.hh.indexOf('return r;', a));
    pin(a > 0 && body.includes('sRhOwner.SetValue(c, ObjectGuid.InvalidObjectGuid);') && body.indexOf('CkNoMaskLog(c, why, g)') < body.indexOf('sRhOwner.SetValue'), 'nomask log is before the mask, behaviour unchanged'); }
  return bad;
}
// The two save holes of a lent career, run on fake game types with the real bodies; each fix undone must fail.
{
  const at = (sig: string): string => {
    const a = srcNow.hh.indexOf('        static ' + sig), b = srcNow.hh.indexOf('\n        }\n', a);
    if (a < 0 || b < 0) { console.log('FAIL rhlent: body not found: ' + sig); process.exit(1); }
    return srcNow.hh.slice(a, b + 11);
  };
  const cls = /^ *sealed class RhHhLent .*$/m.exec(srcNow.hh)![0];
  const bodies = [cls, at('bool RhHhBind('), at('void RhHhUnlend('), at('void RhHhIdBack('), at('void RhHhSaveIds(')].join('\n');
  const run = (name: string, code: string): string => {
    const cs = join(out, name + '.cs'), ex = join(out, name + '.exe');
    writeFileSync(cs, lf(readFileSync(join(import.meta.dirname, 'RhLentTest.cs'), 'utf8')).replace('//BODIES//', () => code));
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/out:' + ex, cs, join(SRC, 'SaveHold.cs')], { stdio: 'inherit' });
    try { return String(execFileSync(ex, [], { encoding: 'utf8' })); } catch (e) { return String((e as { stdout?: unknown }).stdout ?? ''); }
  };
  const now = run('rhlent-test', bodies);
  must(now.trim() === 'rhlent ok', 'rhlent: ' + now);
  const undone = (name: string, from: string, want: string): void => {
    must(bodies.includes(from), 'rhlent: undo text not found: ' + from);
    must(run('rhlent-' + name, bodies.replace(from, () => '')).includes(want), 'rhlent: the test passes without the fix ' + name);
  };
  undone('a', 'if (sRhLoc.GetValue(x.C) == x.L) RhHhIdBack(x, "save");', 'FAIL rhlent: (a) the right id');
  undone('b', 'ok = RhHhBind(d);', 'FAIL rhlent: (b) the Sim has its work location');
  must(/static void SbSnapshot\([^)]*\)\s*\{\s*try \{ RhHhSaveIds\(\); \}/.test(lf(readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8'))), 'the ids are written back right before the write (SbSnapshot)');
  if (!fails) console.log('rhlent: both save holes closed, each fix undone fails');
}
const gNow = gatePins(srcNow);
for (const b of gNow) { fails++; console.log('FAIL gate pin: ' + b); }
const gGameMutants: [keyof Src, string, string, string][] = [
  ['gate', 'delete the acquire gate', 'long l = RhGate(od, CloudedRhGateCore.kEnAcquire, false);', 'long l = 0;'],
  ['hh', 'Career.LeaveJobNow lends only again', 'long l = RhLjEnter((Career)(object)this, (int)reason, "leave job", false);\n                if (l == kLjSkip) return;', 'long l = RhHhParkedOcc((Career)(object)this) ? RhHhLend(((Career)(object)this).OwnerDescription, "leave job") : 0;'],
  ['hh', 'School.LeaveJobNow skip ignored', 'long l = RhLjEnter((Career)(object)this, (int)reason, "leave school", false);   // sec. 159.1\n                if (l == kLjSkip) return;', 'long l = RhLjEnter((Career)(object)this, (int)reason, "leave school", false);   // sec. 159.1'],
  ['gate', 'LeaveJobNow overrides not scanned', 'ok &= RhLjHookAll(types, typeof(Career), "LeaveJobNow"', 'ok &= true || RhLjHookAll(types, typeof(Career), "LeaveJobNow"'],
  ['gate', 'DemoteSim overrides not scanned', 'ok &= RhLjHookAll(types, typeof(Career), "DemoteSim"', 'ok &= true || RhLjHookAll(types, typeof(Career), "DemoteSim"'],
  ['slots', 'one LeaveJobNow slot runs on skip', 'if (l == kLjSkip) return; try { O(r); }', 'try { O(r); }'],
  ['slots', 'one LeaveJob slot gate-free', 'RhLjEnter((Career)(object)this, (int)r, "leave job", true); if (l == kLjSkip) return;', 'null;'],
  ['slots', 'one DemoteSim slot gate after the body', 'RhGate(((Career)(object)this).OwnerDescription, CloudedRhGateCore.kEnLevel, false); try { O(); }', 'null; try { O(); }'],
  ['slots', 'a slot missing from its pool', ' typeof(RhSLjn05),', ''],
  ['gate', 'unloadable mod assembly skipped whole', 'catch (ReflectionTypeLoadException x) { foreach (Type t in x.Types) if (t != null) types.Add(t); }', ''],
  ['gate', 'unhooked EA override does not fail closed', 'if (ea) ok = false;', ''],
  ['gate', 'two overrides share a slot', 'next++; sRhLjHookMethods++;', 'sRhLjHookMethods++;'],
  ['gate', 'relocation setter not hooked', 'ok &= Patch(typeof(Career), "set_CareerLoc"', 'ok &= true || Patch(typeof(Career), "set_CareerLoc"'],
  ['gate', 'park without the pre-init leave hooks', 'sHkGateCreate && sHkGateLjn; }', 'sHkGateCreate; }'],
  ['gate', 'inner frame decides again', 'if (sLjDepth > 0 || d == null) { sLjDepth++;', 'if (d == null) { sLjDepth++;'],
  ['gate', 'depth leak on defer', 'sRhLjDeferred++;', 'sRhLjDeferred++; sLjDepth++;'],
  ['gate', 'mod caller ignored', 'bool mod = reason == CloudedRhGateCore.kReasonInvalid && RhLjModCaller(out who, out by);', 'bool mod = false; who = "-";'],
  ['gate', 'native frames never asked', 'int len = CloudedIc.CallerFrames(buf);', 'int len = -1;'],
  ['gate', 'native decides on no row', 'if (k != 0) { by = "native"; return k == 2; }', 'by = "native"; return k == 2;'],
  ['gate', 'managed fallback dropped', 'if (k != 0) { by = "managed"; return k == 2; }', ''],
  ['gate', 'managed path own rule', 'int k = CloudedRhGateCore.PickCaller(a, c, m, n, ours, out who);', 'int k = 2;'],
  ['gate', 'by= not logged (deferred)', '" by=" + by + " scope "', '" scope "'],
  ['gate', 'by= not logged (relocation)', 'RhOcc(c) + " by " + who + " by=" + by);', 'RhOcc(c) + " by " + who);'],
  ['born', 'CallerFrames on an older ts3native', 'CloudedNative.Version() >= 10 ? CloudedNative.CallerFrames(buf)', 'CloudedNative.Version() >= 0 ? CloudedNative.CallerFrames(buf)'],
  ['gate', 'resolve off the sim thread', 'bool bindNow = mod && GameStates.IsLiveState && !OnWorker() && RhBindable(d);', 'bool bindNow = mod && RhBindable(d);'],
  ['gate', 'resolve skips without a location', 'if (RhLocValid(c)) { sRhLjResolved++;', 'if (true) { sRhLjResolved++;'],
  ['gate', 'deferred call forgotten', 'sRhLjLeave[c] = reason;', ''],
  ['gate', 'LeaveJob no longer gated', 'if (a == CloudedRhGateCore.kLnGate || leaveJob) l = RhGate(d, CloudedRhGateCore.kEnLeave, false);', 'if (leaveJob) l = RhGate(d, CloudedRhGateCore.kEnLeave, false);'],
  ['proxy', 'deferred step never runs', 'RhLjStep();   // docs/370 sec. 159.1', '//'],
  ['gate', 'deferred step reruns while parked', 'if (s == CloudedRhGateCore.kDsWait) return;', ''],
  ['gate', 'held career counted as gone', 'bool current = held || (cm != null', 'bool current = (cm != null'],
  ['gate', 'rerun drops the reason', '((Career.LeaveJobReason)reason);', '(Career.LeaveJobReason.kNone);'],
  ['gate', 'stray Workers entry kept', 'to.Workers.Remove(d);', 'to.Workers.Contains(d);'],
  ['gate', 'AssignJob of a parked Sim blocked', 'if (g == ObjectGuid.InvalidObjectGuid) return false;\n            bool same', 'bool same'],
  ['gate', 'own bind blocked','same, sRhGating || sRhRebind)) return false;', 'same, false)) return false;'],
  ['gate', 'reset keeps deferred calls', 'sRhLjLeave.Clear(); sRhLjReloc.Clear(); sLjDepth = 0;', 'sLjDepth = 0;'],
  ['gate', 'caller is our own hook frame', 'string ours = typeof(Fixes).Assembly.GetName().Name;', 'string ours = "";'],
  ['gate', 'delete the leave gate', 'long l = RhLjEnter((Career)(object)this, (int)reason, "leave job", true);', 'long l = 0;'],
  ['gate', 'delete the household-add gate', 'long l = RhGate(simDescription, CloudedRhGateCore.kEnHouseholdAdd,', 'long l = RhNo(simDescription, CloudedRhGateCore.kEnHouseholdAdd,'],
  ['gate', 'delete the active-household gate', 'all = RhHhJoin(all, RhGate(d, CloudedRhGateCore.kEnActiveChange, true));', ''],
  ['gate', 'exit lowers the depth of a frame from before the load', 'if (l != 0 && lent == null) return;', ''],
  ['hh', 'unlend keeps its record', '            SaveHold.Drop(held);\n', ''],
  ['hh', 'a hook holds the list again', 'long l = RhGate(d, CloudedRhGateCore.kEnDescSchool, false);', 'List<RhHhLent> l = RhGate(d, CloudedRhGateCore.kEnDescSchool, false);'],
  ['gate', 'delete the creation gate', 'RhHhUnlend(RhGate(s.SimDescription, CloudedRhGateCore.kEnCreation, false));', ''],
  ['hh', 'delete the assign-job gate', 'RhGate(RhCmOwner(cm), CloudedRhGateCore.kEnAssignJob, false)', 'null'],
  ['hh', 'delete the desc-school gate', 'long l = RhGate(d, CloudedRhGateCore.kEnDescSchool, false);', 'long l = 0;'],
  ['gate', 'rebind after the EA body (leave)', 'long l = RhLjEnter((Career)(object)this, (int)reason, "leave job", true);   // sec. 159.1: the gate inside\n                if (l == kLjSkip) return;\n                try { LeaveOrig(showTNS, reason); } finally { RhLjExit(l); }', 'LeaveOrig(showTNS, reason);\n                RhLjExit(RhLjEnter((Career)(object)this, (int)reason, "leave job", true));'],
  ['gate', 'rebind after the EA body (acquire)', 'long l = RhGate(od, CloudedRhGateCore.kEnAcquire, false);\n                try { return AcqOrig(p); } finally { RhHhUnlend(l); }', 'bool r = AcqOrig(p); RhHhUnlend(RhGate(od, CloudedRhGateCore.kEnAcquire, false)); return r;'],
  ['gate', 'creation gate before FixHook', 'CreateOrig();\n                Sim s = (Sim)(object)this;\n                RhHhUnlend(RhGate(s.SimDescription, CloudedRhGateCore.kEnCreation, false));', 'Sim s = (Sim)(object)this;\n                RhHhUnlend(RhGate(s.SimDescription, CloudedRhGateCore.kEnCreation, false));\n                CreateOrig();'],
  ['hh', 'invert the scope test (household rule)', 'if (!RhHhOn() && RhScope(d) == CloudedRhLiveCore.kHousehold) return "rabbit hole bound job";', 'if (!RhHhOn() && RhScope(d) != CloudedRhLiveCore.kHousehold) return "rabbit hole bound job";'],
  ['hh', 'invert the scope test (re-cloud park)', 'if (!RhHhOn() && RhScope(d) == CloudedRhLiveCore.kHousehold) return false;', 'if (!RhHhOn() && RhScope(d) != CloudedRhLiveCore.kHousehold) return false;'],
  ['gate', 'invert the scope test (household add)', 'act == null || act == me);', 'act != null && act != me);'],
  ['hh', 'park household scope only again', 'if (c == null || c.OwnerDescription == null) continue;', 'if (c == null || c.OwnerDescription == null || RhScope(c.OwnerDescription) == CloudedRhLiveCore.kUnseen) continue;'],
  ['hh', 'drop the mask add', 'sRhHhMasking[c] = g;', ''],
  ['hh', 'drop the mask remove', 'sRhOwner.SetValue(m.C, m.G); sRhHhMasking.Remove(m.C);', 'sRhOwner.SetValue(m.C, m.G);'],
  ['hh', 'skip the owner record (read)', 'if (sRhParkLot.TryGetValue(c, out rec)) return rec;', ''],
  ['hh', 'skip the owner record (mark lookup)', 'if (rec != 0) { sRhParkLot[c] = rec; return rec; }', ''],
  ['hh', 'skip the owner record (detach)', 'sRhParkLot[c] = owner.LotCurrent.LotId;', ''],
  ['live', 'remove the refusal', 'string r = RhRecloudRefusal(lot);\n            if (r != null) return r;\n            RhRecloudDetach(lot);', 'RhRecloudDetach(lot);'],
  ['recloud', 'remove the re-cloud gate call', 'if (why == null) why = RhRecloudGate(lot);', ''],
  ['gate', 'unhold overwrites a taken slot', 'if (cur == null) { fi.SetValue(cm, o); any = true; }', 'if (true) { fi.SetValue(cm, o); any = true; }'],
  ['gate', 'gate runs off the sim thread', 'OnWorker(), sRhGating, need)', 'false, sRhGating, need)'],
  ['gate', 'gate re-enters', 'OnWorker(), sRhGating, need)', 'OnWorker(), false, need)'],
  ['gate', 'park without the gate hooks', 'sRhHhReadersOk && RhGateOk(); }', 'sRhHhReadersOk; }'],
  ['gate', 'active-career pin behind the hold switch', 'sAcLots.Clear();', 'sAcLots.Clear();\n            if (!Instantiator.kCloudedRabbitHoleHold) return;'],
  ['gate', 'active-career pin behind the household switch', 'sAcLots.Clear();', 'sAcLots.Clear();\n            if (!RhHhOn()) return;'],
  ['born', 'active-career pin dropped', 'if (r == CloudedCore.kCloudable) r = AcMust(id);', ''],
  ['proxy', 'compare forgets earlier picks', ' || sCbPickSeen.ContainsKey(kv.Key)) picks++;', ') picks++;'],
  ['proxy', 'census stops noting picks', 'CkNotePicks(pick);\n            CkNotePicks(sCbPickSeen);', 'CkNotePicks(pick);'],
  ['proxy', 'picks include household Sims', 'Household hh = Household.ActiveHousehold;', 'Household hh = Household.ActiveHousehold; into[CkKey(hh.AllSimDescriptions[0])] = true;'],
  ['away', 'join notes no picks', 'CkNotePicks(sCbPickSeen);   // the job it leaves', '//'],
  ['gate', 'rhjoin notes no picks', 'CkNotePicks(sCbPickSeen);   // the job it leaves', '//'],
  ['gate', 'rhgate notes no picks', 'CkNotePicks(sCbPickSeen);   // the job it changes', '//'],
  ['proxy', 'drop diag reads Career.Locations', ' + " by " + by;   // no Career Locations', ' + " by " + by + c.Locations.Count;   //'],
  ['gate', 'orphan step never called', '            RhLjOrphanLeave(lent);\n', ''],
  ['gate', 'orphan step skips held Sims', 'foreach (SimDescription w in sRhHeld.Keys) if (!sRhHhParked.ContainsKey(w)) ws.Add(w);', ''],
  ['gate', 'orphan step keeps the dead boss', 'if (c.Boss == dead) { c.SetBoss(null); boss++; }', ''],
  ['gate', 'orphan step keeps the coworker', 'c.RemoveCoworker(dead);', ''],
  ['gate', 'orphan step ignores the manager', 'bool inMgr = cm != null && (cm.Occupation == x.C || cm.School == x.C);', 'bool inMgr = false;'],
  ['proxy', 'load-drop not logged', 'CkDropLog("load-drop", pre,', 'if (false) CkDropLog("load-drop", pre,'],
  ['gate', 'unparked leave not logged', 'if (CkDropRoom("leave-run")) { RhLjModCaller', 'if (false) { RhLjModCaller'],
  ['gate', 'leave-unbound not logged', 'hk.Job != c && hk.School != c', 'false'],
  ['proxy', 'load-nomask shares the load-drop cap', 'CkDropTake("load-nomask")', 'CkDropTake("load-drop")'],
  ['live', 'parked NPC storms at creation', ' || sRhHhParked.ContainsKey(kv.Key)) { string hw', ') { string hw'],
];
let gGameKilled = 0;
for (const [f, name, from, to] of gGameMutants) {
  const src = srcNow[f].replace(/\r\n/g, '\n');
  if (!src.includes(from)) { console.log('FAIL gate game mutant anchor missing: ' + name); fails++; continue; }
  const m: Src = { ...srcNow, [f]: src.replace(from, to) };
  if (gatePins(m).length > gNow.length) gGameKilled++; else console.log('FAIL gate game mutant survived: ' + name);
}
console.log(`rhgate: pins ${gNow.length ? 'FAIL' : 'ok'}, core mutations killed ${gKilled}/${gCoreMutants.length}, game mutations killed ${gGameKilled}/${gGameMutants.length}`);
if (fails || gKilled !== gCoreMutants.length || gGameKilled !== gGameMutants.length) process.exit(1);
