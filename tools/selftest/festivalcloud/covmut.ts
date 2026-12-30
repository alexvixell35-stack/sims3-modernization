// node tools/selftest/festivalcloud/covmut.ts [<root>]: condition coverage (each condition seen true and false by the selftest) and a
// hand-written mutation set for the festival-lot clouding rules (mods/ts3fixes/src/CloudedFestivalCore.cs, docs/370 §164).
// Windows (.NET Framework csc). Exit 1 when the instrumented test fails, a condition outcome is missed or a mutant survives
// unless it is listed in EQUIVALENT with its reason.
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { join } from 'node:path';
import { execFileSync, CSC } from '../csc-shim.ts';   // node's own on Windows; Roslyn + dotnet on Linux with TS3_CSC
import { testPasses, once, killed as isKilled } from '../mutant.ts';
const ROOT = process.argv[2] ?? join(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedFestivalCore.cs'), TEST = join(import.meta.dirname, 'FestivalCloudTest.cs');
const OUT = join(ROOT, 'build', 'selftest', 'covmut-festival'); mkdirSync(OUT, { recursive: true });
const core0 = readFileSync(SRC, 'utf8').replace(/\r\n/g, '\n');
const COV = `namespace Ts3Fixes { public static class Cov {
  static readonly System.Collections.Generic.Dictionary<string, int> s = new System.Collections.Generic.Dictionary<string, int>();
  static Cov() { System.AppDomain.CurrentDomain.ProcessExit += delegate { var l = new System.Collections.Generic.List<string>(); foreach (var e in s) l.Add(e.Key + "=" + e.Value); System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("COV_OUT"), string.Join("\\n", l.ToArray())); }; }
  public static bool B(string id, bool v) { int n; string k = id + (v ? ":T" : ":F"); s.TryGetValue(k, out n); s[k] = n + 1; return v; } } }`;

function sub(src: string, a: string, b: string, what: string) { if (!src.includes(a)) throw new Error('anchor missing: ' + what + ' :: ' + a); return src.replace(a, b); }
// every condition of the rules wrapped in Cov.B (atomic conditions, so each && / || operand counts on its own)
const INST: [string, string, string][] = [
  ['ts.ep8', 'if (!ep8 || enabledGate && !enabled) return kLsNone;', 'if (Cov.B("ts.noep8", !ep8) || Cov.B("ts.gate", enabledGate) && Cov.B("ts.disabled", !enabled)) return kLsNone;'],
  ['ts.day0', 'if (daysElapsed < 1f && constructionItems > 0) return kLsConstruction;', 'if (Cov.B("ts.day0", daysElapsed < 1f) && Cov.B("ts.constr", constructionItems > 0)) return kLsConstruction;'],
  ['ts.range', 'return currentLs >= 1 && currentLs <= 4 ? currentLs : kLsNone;', 'return Cov.B("ts.lo", currentLs >= 1) && Cov.B("ts.hi", currentLs <= 4) ? currentLs : kLsNone;'],
  ['kp.guard', 'if (target == kLsNone || target == markerSeason || items == null) return false;', 'if (Cov.B("kp.none", target == kLsNone) || Cov.B("kp.same", target == markerSeason) || Cov.B("kp.null", items == null)) return false;'],
  ['kp.items', 'return Count(items, target) > 0 || Count(items, markerSeason) > 0;', 'return Cov.B("kp.new", Count(items, target) > 0) || Cov.B("kp.old", Count(items, markerSeason) > 0);'],
  ['kp.count', 'return ls >= 0 && ls < items.Length ? items[ls] : 0;', 'return Cov.B("cnt.lo", ls >= 0) && Cov.B("cnt.hi", ls < items.Length) ? items[ls] : 0;'],
  ['l.lo', 'return baseHours * (speed < 1 ? 1 : speed > 4 ? 4 : speed);', 'return baseHours * (Cov.B("l.lo", speed < 1) ? 1 : Cov.B("l.hi", speed > 4) ? 4 : speed);'],
  ['kr.route', 'return !knownScope ? kKickSkip : yielding ? kKickNow : kKickDefer;', 'return Cov.B("kr.unknown", !knownScope) ? kKickSkip : Cov.B("kr.yield", yielding) ? kKickNow : kKickDefer;'],
  ['w.len', 'float len = close > open ?', 'float len = Cov.B("w.order", close > open) ?'],
  ['w.lead', 'if (lead < 0f) lead = 0f;', 'if (Cov.B("w.negLead", lead < 0f)) lead = 0f;'],
  ['w.day', 'if (len + lead >= 24f) return true;', 'if (Cov.B("w.day", len + lead >= 24f)) return true;'],
  ['w.start', 'if (start < 0f) start += 24f;', 'if (Cov.B("w.wrapStart", start < 0f)) start += 24f;'],
  ['w.cmp', 'return start < end ? hour >= start && hour < end : hour >= start || hour < end;',
    'return Cov.B("w.plain", start < end) ? Cov.B("w.pAfter", hour >= start) && Cov.B("w.pBefore", hour < end) : Cov.B("w.wAfter", hour >= start) || Cov.B("w.wBefore", hour < end);'],
  ['h.none', 'if (markers <= 0 && !festivalSub) return null;', 'if (Cov.B("h.nomarker", markers <= 0) && Cov.B("h.nosub", !festivalSub)) return null;'],
  ['h.off', 'if (!on) return "festival";', 'if (Cov.B("h.off", !on)) return "festival";'],
  ['h.fail', 'if (readFail) return', 'if (Cov.B("h.fail", readFail)) return'],
  ['h.twin', 'if (markers > 1) return', 'if (Cov.B("h.twin", markers > 1)) return'],
  ['h.job', 'if (job) return', 'if (Cov.B("h.job", job)) return'],
  ['h.win', 'if (inWindow) return "festival window";', 'if (Cov.B("h.win", inWindow)) return "festival window";'],
  ['h.kick', 'if (kickPending) return "festival kick pending";', 'if (Cov.B("h.kick", kickPending)) return "festival kick pending";'],
  ['h.notice', 'if (noticePending) return', 'if (Cov.B("h.notice", noticePending)) return'],
  ['h.zero', 'if (markers == 0) return', 'if (Cov.B("h.zero", markers == 0)) return'],
  ['h.season', 'return markerSeason == kLsNone ? "festival season unknown" : null;', 'return Cov.B("h.season", markerSeason == kLsNone) ? "festival season unknown" : null;'],
  ['b.rule', 'return festivalSub || markerAtMark;', 'return Cov.B("b.sub", festivalSub) || Cov.B("b.marker", markerAtMark);'],
  ['d.guard', 'if (!on || !cached) return true;', 'if (Cov.B("d.off", !on) || Cov.B("d.uncached", !cached)) return true;'],
  ['d.rule', 'return job || inWindow || kickPending;', 'return Cov.B("d.job", job) || Cov.B("d.win", inWindow) || Cov.B("d.kick", kickPending);'],
  ['r.guard', 'if (!on || !logged) return kReplayUpdate;', 'if (Cov.B("r.off", !on) || Cov.B("r.unlogged", !logged)) return kReplayUpdate;'],
  ['r.kick', 'if (!kickPending) return kReplayAlarms;', 'if (Cov.B("r.nokick", !kickPending)) return kReplayAlarms;'],
  ['r.missed', 'return kickMissed ? kReplayKick : kReplayAlarms;', 'return Cov.B("r.missed", kickMissed) ? kReplayKick : kReplayAlarms;'],
];
// [name, from, to]: each must make the selftest fail
const MUT: [string, string, string][] = [
  ['target: Enabled gate ignored', 'enabledGate && !enabled', 'false'],
  ['target: no ep8 test', 'if (!ep8 || enabledGate', 'if (enabledGate'],
  ['target: day0 boundary <=', 'daysElapsed < 1f', 'daysElapsed <= 1f'],
  ['target: construction without items', 'daysElapsed < 1f && constructionItems > 0', 'daysElapsed < 1f'],
  ['target: Common accepted', 'currentLs >= 1 &&', 'currentLs >= 0 &&'],
  ['target: Construction accepted', 'currentLs <= 4 ?', 'currentLs <= 5 ?'],
  ['lead: no widening', 'speed < 1 ? 1 : speed > 4 ? 4 : speed', '1'],
  ['lead: no clamp high', 'speed > 4 ? 4 : speed', 'speed'],
  ['lead: clamp 3', 'speed > 4 ? 4 : speed', 'speed > 3 ? 3 : speed'],
  ['lead: zero speed passes', 'speed < 1 ? 1 :', 'speed < 0 ? 1 :'],
  ['route: unknown kicks', '!knownScope ? kKickSkip :', 'false ? kKickSkip :'],
  ['route: always now', 'yielding ? kKickNow : kKickDefer', 'kKickNow'],
  ['route: always defer', 'yielding ? kKickNow : kKickDefer', 'kKickDefer'],
  ['kick: same season kicks', ' || target == markerSeason', ''],
  ['kick: none target kicks', 'target == kLsNone || ', ''],
  ['kick: only new set', ' || Count(items, markerSeason) > 0', ''],
  ['kick: only old set', 'Count(items, target) > 0 || ', ''],
  ['kick: count off range', 'ls < items.Length ?', 'ls <= items.Length - 2 ?'],
  ['window: no lead', 'float start = open - lead;', 'float start = open;'],
  ['window: close inclusive', 'hour >= start && hour < end', 'hour >= start && hour <= end'],
  ['window: wrap and', 'hour >= start || hour < end', 'hour >= start && hour < end'],
  ['window: no day cover', 'if (len + lead >= 24f) return true;', ''],
  ['window: negative lead kept', 'if (lead < 0f) lead = 0f;', ''],
  ['window: start not wrapped', 'if (start < 0f) start += 24f;', ''],
  ['window: wrong span on wrap', 'close + 24f - open', 'close - open'],
  ['born: marker ignored', 'return festivalSub || markerAtMark;', 'return festivalSub;'],
  ['born: sub ignored', 'return festivalSub || markerAtMark;', 'return markerAtMark;'],
  ['born: and', 'return festivalSub || markerAtMark;', 'return festivalSub && markerAtMark;'],
  ['hold: off lets clouding', 'if (!on) return "festival";', 'if (!on) return null;'],
  ['hold: read fail ignored', 'if (readFail) return', 'if (false) return'],
  ['hold: twin markers allowed', 'if (markers > 1) return', 'if (markers > 2) return'],
  ['hold: job ignored', 'if (job) return', 'if (false) return'],
  ['hold: window ignored', 'if (inWindow) return "festival window";', ''],
  ['hold: kick ignored', 'if (kickPending) return "festival kick pending";', ''],
  ['hold: notice ignored', 'if (noticePending) return', 'if (false) return'],
  ['hold: sub without marker allowed', 'if (markers == 0) return', 'if (false) return'],
  ['hold: unknown season allowed', 'return markerSeason == kLsNone ? "festival season unknown" : null;', 'return null;'],
  ['hold: non-festival held', 'if (markers <= 0 && !festivalSub) return null;', 'if (markers <= 0) return null;'],
  ['due: off stays out', 'if (!on || !cached) return true;', 'if (!cached) return true;'],
  ['due: uncached stays out', 'if (!on || !cached) return true;', 'if (!on) return true;'],
  ['due: job ignored', 'return job || inWindow || kickPending;', 'return inWindow || kickPending;'],
  ['due: window ignored', 'return job || inWindow || kickPending;', 'return job || kickPending;'],
  ['due: kick ignored', 'return job || inWindow || kickPending;', 'return job || inWindow;'],
  ['replay: off uses new rule', 'if (!on || !logged) return kReplayUpdate;', 'if (!logged) return kReplayUpdate;'],
  ['replay: unlogged uses new rule', 'if (!on || !logged) return kReplayUpdate;', 'if (!on) return kReplayUpdate;'],
  ['replay: kick before 3:00', 'return kickMissed ? kReplayKick : kReplayAlarms;', 'return kReplayKick;'],
  ['replay: never kick', 'return kickMissed ? kReplayKick : kReplayAlarms;', 'return kReplayAlarms;'],
  ['replay: same season kicks', 'if (!kickPending) return kReplayAlarms;', ''],
];
const EQUIVALENT: Record<string, string> = {};

function build(tag: string, core: string, withCov: boolean) {
  const c = join(OUT, `core${tag}.cs`), cv = join(OUT, 'cov.cs'), exe = join(OUT, `t${tag}.exe`);
  writeFileSync(c, core); writeFileSync(cv, withCov ? COV : 'namespace Ts3Fixes { }');
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', '/nowarn:162,168,219,414', `/out:${exe}`, cv, TEST, c], { windowsHide: true, stdio: 'ignore' });
  return exe;
}
function runs(exe: string, env: Record<string, string> = {}) { try { execFileSync(exe, [], { windowsHide: true, stdio: 'ignore', env: { ...process.env, ...env } }); return true; } catch { return false; } }

let inst = core0;
for (const [w, a, b] of INST) inst = sub(inst, a, b, w);
const covFile = join(OUT, 'cov.txt');
if (!runs(build('-cov', inst, true), { COV_OUT: covFile })) { console.log('instrumented festivalcloud test FAILED'); process.exit(1); }
const seen = new Set(readFileSync(covFile, 'utf8').split('\n').filter(Boolean).map(l => l.split('=')[0]));
const ids = [...new Set([...inst.matchAll(/Cov\.B\("([^"]+)"/g)].map(m => m[1]))];
const miss: string[] = []; let hit = 0;
for (const i of ids) for (const o of ['T', 'F']) { if (seen.has(`${i}:${o}`)) hit++; else miss.push(`${i}:${o}`); }
console.log(`coverage festivalcloud: ${hit}/${ids.length * 2} condition outcomes (${ids.length} conditions)${miss.length ? ' missed ' + miss.join(',') : ''}`);

let killed = 0; const survivors: string[] = [], errors: string[] = [];
MUT.forEach(([n, a, b], i) => {
  // only the test's own FAIL kills; an anchor not found once, a compile error, start failure, crash or hang is an error (tools/selftest/mutant.ts)
  let err = false;
  if (isKilled(n, () => { try { return testPasses(build(`-m${i}`, once(core0, a, b), false), `-m${i}`, 60000); } catch (e) { err = true; throw e; } })) killed++;
  else if (err) errors.push(n); else survivors.push(n);
});
const unexplained = survivors.filter(n => !EQUIVALENT[n]);
console.log(`mutation festivalcloud: ${killed}/${MUT.length} killed${survivors.length ? ' survivors: ' + survivors.map(n => n + (EQUIVALENT[n] ? ' (equivalent: ' + EQUIVALENT[n] + ')' : '')).join('; ') : ''}${errors.length ? ' errors: ' + errors.join('; ') : ''}`);
process.exit(miss.length || unexplained.length || errors.length ? 1 : 0);
