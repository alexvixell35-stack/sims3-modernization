// Offline self-check of kCloudedRabbitHoleHousehold (docs/370 sec. 74): CloudedRhHouseholdCore rules, mutants, the reader table
// (readers.tsv: every reader classified, every G/S/P reader has its guard in CloudedRabbitHoleHousehold.cs) and the hook shape
// (household scope, fail closed). The game DLLs are not loadable here, so hooks are pinned by text.
//   node tools/selftest/rhhousehold/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RhHouseholdTest.cs');
const deps = [join(SRC, 'CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs')];
const build = (core: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core, ...deps], { stdio });
const exe = join(out, 'rhhousehold-test.exe');
build(join(SRC, 'CloudedRhHouseholdCore.cs'), exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const hh = readFileSync(join(SRC, 'CloudedRabbitHoleHousehold.cs'), 'utf8');
const live = readFileSync(join(SRC, 'CloudedRabbitHoleLive.cs'), 'utf8');
const proxy = readFileSync(join(SRC, 'CloudedProxy.cs'), 'utf8');
const fixes = readFileSync(join(SRC, 'Fixes.cs'), 'latin1');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
must(/kCloudedRabbitHoleHousehold = false;/.test(inst), 'switch defaults off');
must(/<kCloudedRabbitHoleHousehold value="False" \/>/.test(bf), 'tuning xml lists the switch off');
must(/static bool RhHhOn\(\) \{ return RhLiveOn\(\) && Instantiator\.kCloudedRabbitHoleHousehold; \}/.test(hh), 'needs rh-live');
must(/ApplyCloudedRabbitHoleHousehold\(\);/.test(fixes), 'ApplyCloudedRabbitHoleHousehold called');
// scope: only household / selected / unknown-scope occupations park; NPCs keep the rh-live rule
must(/catch \(Exception\) \{ f\.Known = false; \}/.test(hh), 'fact throw = in (fail closed)');
must(/return RhScope\(kv\.Key\) == CloudedRhLiveCore\.kUnseen \? 'rabbit hole commute' : RhHhMust\(kv\.Key, o\)|RhHhMust\(kv\.Key, o\)/.test(live), 'household rows use the household rule');
must(/masked = RhHhMaskAll\(cm\);/.test(proxy) && /finally \{ if \(masked != null\) RhHhUnmask\(cm, masked\); \}/.test(proxy), 'FixHook masks household owner ids and always restores them');
must(/sRhOwner\.SetValue\(c, ObjectGuid\.InvalidObjectGuid\)/.test(hh) && /RhScope\(c\.OwnerDescription\) == CloudedRhLiveCore\.kUnseen\) continue;/.test(hh), 'only household-scope careers are masked (unseen NPCs never park)');
must(/if \(!RhHhOn\(\) \|\| !sRhHhReadersOk \|\| CbCount\(\) <= 0\) return null;/.test(hh), 'readers not ok = no park (fail closed)');
must(/RhHhLotOf\(c\) == 0\) \{ CbDiag\([^;]*\); continue; \}/.test(hh), 'a career with no unique out row is not masked (fail closed, logged)');
must(/RhHhNoPark\(c\)\) continue;/.test(hh) && hh.includes('static bool RhHhNoPark(Career c) { return c is ProSports; }'), 'ProSports never parks');
must(/"CreateWorkInteractionInstance", Type\.EmptyTypes, typeof\(RhHhWorkHook\)/.test(hh) && /if \(RhHhParkedOcc\(c\) && c\.OwnerDescription\.CreatedSim != null\) \{ sRhHhGuardHits\+\+; return RhHhStandIn\(c, null\); \}/.test(hh), 'work-trip choke point returns the stand-in for a parked job');
must(/while \(RhHhParkedOcc\(c\)\)/.test(hh) && /Actor\.InteractionQueue\.PushAsContinuation\(w, true\)/.test(hh), 'stand-in waits for the bind, then runs EA\'s interaction');
must(/RhHhBind\(d\)\) \{ RhHhAfterRebind\(d\);/.test(proxy), 'rebind of a parked Sim is EA\'s bind step only');
must(!/\w\.CareerLoc = /.test(hh), 'never the CareerLoc setter (clears the owner id)');
must(/"StartWorking", Type\.EmptyTypes, typeof\(RhHhStartHook\)/.test(hh) && /StartOrig\(\); RhHhCompensate/.test(hh), 'Career.StartWorking compensation hook after EA');
must(/RhHhDetach\(d, loc\); continue; \}/.test(live), 're-cloud parks household workers before CareerLocation.Dispose');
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
  ['unknown facts cloud', 'if (!f.Known) return', 'if (false) return'],
  ['unclassified reader clouds', 'if (!f.ReadersOk) return', 'if (false) return'],
  ['Sim at work clouds', 'if (f.AtLotOrInside > 0) return', 'if (f.AtLotOrInside > 9) return'],
  ['commute clouds', 'if (f.Commuting > 0) return', 'if (f.Commuting > 9) return'],
  ['on demand clouds', 'if (f.OnDemand > 0) return', 'if (f.OnDemand > 9) return'],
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
  build(mf, me, 'ignore');
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
console.log(`rhhousehold: shape ${fails ? 'FAIL' : 'ok'}, mutations killed ${killed}/${mutants.length}`);
if (fails || killed !== mutants.length) process.exit(1);
