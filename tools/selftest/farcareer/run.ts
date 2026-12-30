// Offline self-check of the far-Sim career step (mods/ts3fixes/src/FarCareerCore.cs + FarCareer.cs, docs/406 §8.8).
// Windows (.NET Framework csc).
//   node tools/selftest/farcareer/run.ts            rules (FarCareerTest.cs) + game-side source shape
//   node tools/selftest/farcareer/run.ts --mutate   each mutation of the core must make the rules FAIL (prints survivors)
//   node tools/selftest/farcareer/run.ts --cov      decision coverage of the core: every `if` seen both true and false
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync, existsSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const OUT = join(ROOT, 'build', 'selftest');
mkdirSync(OUT, { recursive: true });
const nl = (t: string) => t.replace(/\r\n/g, '\n');
const core = nl(readFileSync(join(SRC, 'FarCareerCore.cs'), 'utf8'));

function run(src: string, tag: string, extra: string[] = [], env?: Record<string, string>): boolean {
  const c = join(OUT, `farcareer-core${tag}.cs`), exe = join(OUT, `farcareer-test${tag}.exe`);
  writeFileSync(c, src);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'FarCareerTest.cs'), c, ...extra], { stdio: tag ? 'ignore' : 'inherit' });
  if (env) { try { execFileSync(exe, [], { stdio: 'ignore', env: { ...process.env, ...env } }); return true; } catch { return false; } }   // coverage run, no mutant
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
}

// mutants: each one alone must make FarCareerTest fail
const MUT: [string, string, string][] = [
  ['player not first in detach', '            if (playerOrUnknown) return RPlayer;\n            if (!on) return ROff;', '            if (!on) return ROff;\n            if (playerOrUnknown) return RPlayer;'],
  ['at-work refusal dropped', '            if (atWork) return RAtWork;\n', ''],
  ['job change not gone', 'if (!descValid || !sameJob) return AGone;', 'if (!descValid) return AGone;'],
  ['player reattach dropped', '            if (playerOrUnknown) return APlayer;\n', ''],
  ['live after released', '            if (hasSim) return ALive;\n            if (!held) return AReleased;', '            if (!held) return AReleased;\n            if (hasSim) return ALive;'],
  ['promote threshold >', 'if (p >= t.Max)', 'if (p > t.Max)'],
  ['demote threshold <', 'else if (p <= t.Min)', 'else if (p < t.Min)'],
  ['promote past headroom', 'if (r.Pending < j.MaxUp)', 'if (r.Pending <= j.MaxUp)'],
  ['demote past level 1', 'if (r.Pending > -j.MaxDown)', 'if (r.Pending >= -j.MaxDown)'],
  ['no perf reset at promotion', 'r.Pending++; s.Promotes++; p = 0f;', 'r.Pending++; s.Promotes++;'],
  ['pre-detach shift paid', '                if (st < r.FromH) continue;', '                if (st < r.FromH - 24) continue;'],
  ['open shift skipped for good', 'if (!close) { next = st; break; }', 'if (!close) { break; }'],
  ['closed shift paid in full', 's.Pay += (long)(j.Pay * (toH - st));', 's.Pay += (long)(j.Pay * j.Length);'],
  ['holiday pay x SalaryMultiplier', '(long)(int)(j.PtoPay * j.Length)', '(long)(int)(j.Pay * j.Length)'],
  ['weekday off by one', '(1 << (int)(day % 7))', '(1 << (int)((day + 1) % 7))'],
  ['record paid not summed', '            r.Paid += s.Pay;\n', ''],
  ['draw ignores day', 'ulong z = id ^ (ulong)day * 0x9E3779B97F4A7C15UL;', 'ulong z = id;'],
  ['bound ignored', 'if (d1 - d0 > t.MaxDays) { d1 = d0 + t.MaxDays; s.Cut = true; }', ''],
  ['perf floor lost at level 1', 'else p = t.Min;', 'else { }'],
  // Seasons holiday (docs/409 rows 15 / 16)
  ['holiday still a shift', '                    s.Holidays++;\n', '                    s.Holidays++; s.Shifts++;\n'],
  ['holiday unpaid', 's.Pay += (long)(int)(j.PtoPay * j.Length);', ''],
  ['holiday gives performance', 's.Pay += (long)(int)(j.PtoPay * j.Length);', 's.Pay += (long)(int)(j.PtoPay * j.Length); r.Perf += 5f;'],
  ['holiday paid per hour only', 's.Pay += (long)(int)(j.PtoPay * j.Length);', 's.Pay += (long)(int)j.PtoPay;'],
  ['holiday probe ignored', 'if (t.Holiday != null && t.Holiday(d))', 'if (false)'],
  ['holiday probe wrong day', 'if (t.Holiday != null && t.Holiday(d))', 'if (t.Holiday != null && t.Holiday(d + 1))'],
  ['holiday waits for shift end', '                if (st >= toH) break;\n                if (t.Holiday', '                if (st >= toH) break;\n                if (en > toH && !close) { next = st; break; }\n                if (t.Holiday'],
  // creation hand-back (docs/406 §9.7 design, §9.8 as built)
  ['handed not winning', '            if (handed) return AHanded;\n', ''],
  ['second creation hands back again', 'if (!recorded || handed) return HNone;', 'if (!recorded) return HNone;'],
  ['player record handed back', '            if (playerOrUnknown) return HMust0;\n', ''],
  ['setup always', 'public static bool SetupNeeded(bool endArmed) { return !endArmed; }', 'public static bool SetupNeeded(bool endArmed) { return true; }'],
  ['runners ignore handed', '(recorded && !handed ? 1 : 0)', '(recorded ? 1 : 0)'],
  ['gone not first', '            if (!hasSim) return HGone;\n            if (ready) return HApply;', '            if (ready) return HApply;\n            if (!hasSim) return HGone;'],
  ['wait off by one', 'if (waited < maxWait) return HWait;', 'if (waited <= maxWait) return HWait;'],
  ['wait unbounded', '            if (waited < maxWait) return HWait;\n            return HLate;', '            return HWait;'],
  ['no wait (apply half created)', '            if (waited < maxWait) return HWait;\n', ''],
  ['due not kept at creation', '            r.DuePay += s.Pay;\n', ''],
  ['creation not closed', 'Settle s = Accrue(r, j, t, now, true);', 'Settle s = Accrue(r, j, t, now, false);'],
  // a throw in EA code (fold review 12-22)
  ['pay before take', 'long p = TakeDue(r);\n            if (p > 0) pay(p);\n            return p;', 'long p = r.DuePay;\n            if (p > 0) pay(p);\n            return TakeDue(r);'],
  ['one id stops the later ids', 'Guard("id=0x" + x.ToString("X16"), delegate { one(x); }, err);', 'one(x);'],
  ['settle throw skips the drop', '            Guard("settle", settle, err);\n            drop();', '            if (Guard("settle", settle, err)) drop();'],
  ['strip before the record', '            store();\n            if (Guard("strip", strip, err)) return true;', '            if (Guard("strip", strip, err)) { store(); return true; }\n            store();'],
  ['half strip not cleared', '            Guard("clear", clear, err);\n', ''],
  ['half strip not reattached', '            Guard("reattach", reattach, err);\n', ''],
  ['levels throw skips the re-arm', '            Guard("levels", levels, err);\n            Guard("rearm", arm, err);', '            if (Guard("levels", levels, err)) Guard("rearm", arm, err);'],
  ['creation does not stop the model', '            r.Handed = true;\n', ''],
  ['due paid twice', '            r.DuePay = 0;\n', ''],
];

// game-side mutants: each one alone must make a shape pin fail (§9.8 pre-mortem 8: no pay at creation, once next frame, gone = no pay)
const FC_MUT: [string, string, string][] = [
  ['pay during creation', 'FC.Settle s = FC.HandCompute(r, FcJob(c), sFcTune, FcNowH());', 'FC.Settle s = FcSettle(d.SimDescriptionId, d, c, FcNowH(), true);'],
  ['perf written during creation', 'FC.Settle s = FC.HandCompute(r, FcJob(c), sFcTune, FcNowH());', 'FC.Settle s = FC.HandCompute(r, FcJob(c), sFcTune, FcNowH()); sFcPerfF.SetValue(c, r.Perf);'],
  ['apply pays the due without taking it', 'FC.PayDue(r, delegate(long p) { c.PayOwnerSim((int)Math.Min(p, ', '((FC.PayStep)delegate(long p) { c.PayOwnerSim((int)Math.Min(r.DuePay, '],
  ['apply pays nothing', 'try { FcPayOut(d, c, r); }', 'try { FC.TakeDue(r); }'],
  ['no wait gate', 'if (h == FC.HWait) { hr.Wait++; sFcDue = true; return; }', ''],
  ['wait not in the next frame', 'if (h == FC.HWait) { hr.Wait++; sFcDue = true; return; }', 'if (h == FC.HWait) { hr.Wait++; return; }'],
  ['gone pays', 'long due = FC.TakeDue(r);', 'FcPayOut(d, c, r); long due = FC.TakeDue(r);'],
  ['gone takes the apply path', 'if (h == FC.HGone) { FcHandGone(id, d); return; }', ''],
  ['ready gate without InWorld', 's.InWorld && ', ''],
  ['holiday not wired', 't.Holiday = FcHoliday;', ''],
  ['holiday cached', 'HolidayManager hm = HolidayManager.Instance;', 'HolidayManager hm = sFcHm ?? (sFcHm = HolidayManager.Instance); static HolidayManager sFcHm;'],
  ['late not logged', 'if (r.Late) FcLog(', 'if (false) FcLog('],
];

// game side: pinned by text (the game DLLs are not loadable here)
const body = (src: string, sig: string) => { const i = src.indexOf(sig); if (i < 0) return ''; const j = src.indexOf('\n        static ', i + sig.length); return src.slice(i, j < 0 ? undefined : j); };
function shape(fc = readFileSync(join(SRC, 'FarCareer.cs'), 'utf8')): [string, boolean][] {
  const gate = readFileSync(join(SRC, 'CloudedRhGate.cs'), 'utf8'), ud = readFileSync(join(SRC, 'UnloadDesim.cs'), 'utf8');
  const fx = readFileSync(join(SRC, 'Fixes.cs'), 'utf8'), inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
  const reg = existsSync(join(ROOT, 'docs', 'registry.md')) ? readFileSync(join(ROOT, 'docs', 'registry.md'), 'utf8') : '';
  return [
    ['switch gate farcareer + FS-16', /static bool FcOn\(\) \{ return ShortcutOn\("farcareer"\) && Ft4On\(\) && ShortcutOn\("cloudedborn"\); \}/.test(fc)],
    ['switch default ON (clouding fold) and read', /\[Tunable\] public static bool kFarCareer = true;/.test(inst) && /case "farcareer": return Instantiator\.kFarCareer;/.test(fx)],
    ['player = not Other or IsPlayerDesc (unknown = household)', /static bool FcPlayer\(SimDescription d\) \{ return d == null \|\| FxDescScope\(d\) != FarScope\.Other \|\| IsPlayerDesc\(d\); \}/.test(fc)],
    ['detach rule gets the player answer first', /FC\.DetachRule\(player, true,/.test(fc)],
    ['active household never detached (must-be-0)', /d\.Household == Household\.ActiveHousehold\) \{ FcCount\(FcMust0, 1\); return; \}/.test(fc)],
    ['L1 removes alarms like Career.Cleanup, never the virtual Cleanup', /sFcCleanM\.Invoke\(c, null\)/.test(fc) && /"CleanUpAlarmHandles"/.test(fc) && !/\bc\.Cleanup\(\)/.test(fc)
      && ['mRegularWorkDayHourAfterStartHandle', 'mRegularWorkDayFastWalkHandle', 'mRegularWorkDayRunHandle'].every(f => fc.includes(`"${f}"`))],
    ['pay through EA PayOwnerSim, never to a player', /if \(FcPlayer\(d\)\) \{ FC\.TakeDue\(r\); FcCount\(FcMust0, 1\); return; \}[^]{0,120}FC\.PayDue\(r, delegate\(long p\) \{ c\.PayOwnerSim\(\(int\)Math\.Min\(p, /.test(body(fc, 'static void FcPayOut(')) && (fc.match(/\.PayOwnerSim\(/g) ?? []).length === 1],
    ['performance written into Career.mPerformance', /"mPerformance"/.test(fc) && /sFcPerfF\.SetValue\(c, r\.Perf\)/.test(fc)],
    ['level changes only with a Sim (docs/349 C-b)', /if \(d\.CreatedSim != null && why != FC\.APlayer\)\s*\{\s*bool done = false;\s*try\s*\{\s*for \(int i = 0; i < r\.Pending; i\+\+\) \{ if \(c\.CurLevel\.NextLevels\.Count == 0\) break; c\.PromoteSim\(\);/.test(fc)
      && /if \(c\.CurLevel\.Level <= 1\) break; c\.DemoteSim\(\);/.test(fc)],
    ['re-arm as Career.OnLoadFixup (false), only with a CareerLoc, only when EA has none armed', /if \(c\.CareerLoc != null && d\.Occupation == c\)\s*\{[^}]*if \(FC\.SetupNeeded\(\(AlarmHandle\)sFcEndF\.GetValue\(c\) != AlarmHandle\.kInvalidHandle\)\) sFcSetupM\.Invoke\(c, new object\[\] \{ false \}\);\s*else FcHCount\(FcKept\);/.test(fc)],
    // creation hand-back (docs/406 §9.8), pre-mortem 8 decision 12-10
    ['creation hook: after EA body, shared install, before the household guards', /CreateOrig\(\);\s*Sim s = \(Sim\)\(object\)this;[^}]*FcOnCreation\(s\.SimDescription\);/.test(gate)
      && /static void ApplyFarCareerCreation\(\)\s*\{\s*if \(!Instantiator\.kFarCareer\) return;\s*bool ok = RhGateCreateInstall\(\);/.test(fc)
      && /ApplyFarCareerCreation\(\);[^\n]*\n(\s*ApplyLiveness\(\);[^\n]*\n)?\s*ApplyCloudedRabbitHoleHousehold\(\);/.test(fx)],
    ['creation: amounts only, no pay or performance write (§9.8 pre-mortem 8)', /FC\.Settle s = FC\.HandCompute\(r, FcJob\(c\), sFcTune, FcNowH\(\)\);/.test(body(fc, 'static void FcOnCreation('))
      && !/PayOwnerSim|FcPayOut|FcSettle\(|sFcPerfF\.SetValue|PromoteSim|DemoteSim/.test(body(fc, 'static void FcOnCreation('))],
    ['creation: player / unknown scope never handed back (counted no-op, must-be-0)', /if \(h == FC\.HNone\) \{ if \(player\) FcHCount\(FcHandNoop\); return; \}/.test(fc) && /if \(h == FC\.HMust0\) \{ FcCount\(FcMust0, 1\); return; \}/.test(fc)],
    ['tick: hand rule per frame, wait = next frame (bounded), gone = log only', /int h = FC\.HandRule\(d\.CreatedSim != null, FcSimReady\(d\), hr\.Wait, sFcTune\.HandWaitMax\);\s*if \(h == FC\.HWait\) \{ hr\.Wait\+\+; sFcDue = true; return; \}[^\n]*\s*if \(h == FC\.HGone\) \{ FcHandGone\(id, d\); return; \}\s*hr\.Late = h == FC\.HLate;/.test(fc)],
    ['ready: in world, not destroyed, linked, queue and autonomy', /return s != null && !s\.HasBeenDestroyed && s\.InWorld && s\.SimDescription == d && s\.InteractionQueue != null && s\.Autonomy != null;/.test(fc)],
    ['apply: due paid once with performance, then levels and re-arm (late logged)', /if \(why == FC\.AHanded\)\s*\{\s*try \{ FcPayOut\(d, c, r\); \}[^\n]*\n\s*finally \{ sFcPerfF\.SetValue\(c, r\.Perf\); \}\s*if \(r\.Late\) FcLog\(/.test(fc)
      && (fc.match(/FC\.TakeDue\(r\)/g) ?? []).length === 2],
    ['tick: each id guarded in both loops', /FC\.Each\(new List<ulong>\(sFc\.Keys\), delegate\(ulong id\) \{ FcTickOne\(id, on, now\); \}, FcThrew\);/.test(fc)
      && /FC\.Each\(new List<ulong>\(far\.Keys\), delegate\(ulong id\)[^]{0,200}FcTryDetach\(id, d, now\);\s*\}, FcThrew\);/.test(fc)],
    ['reattach: guarded steps, the three tables dropped together after the settle', /FC\.Reattach\([^]*FcSettle\(id, d, c, now, true\);\s*\},\s*delegate \{ sFc\.Remove\(id\); sFcDesc\.Remove\(id\); sFcJob\.Remove\(id\); \},/.test(body(fc, 'static void FcReattach('))],
    ['detach: record stored first, then the strip, a throw clears the rest and reattaches', /FC\.Detach\(\s*delegate\s*\{[^}]*sFc\[id\] = rec; sFcDesc\[id\] = d; sFcJob\[id\] = c;[^}]*\},\s*delegate \{ FcStrip\(id, d, c\); \},\s*delegate \{ FcClearRest\(c, err\); \},\s*delegate \{ FcReattach\(id, FC\.AReleased, now\); \}, err\);/.test(body(fc, 'static void FcTryDetach('))],
    ['the strip: work-day alarms, then L1; a dropped strict body gets it again', /sFcCleanM\.Invoke\(c, null\);[^]*FcL1Strip\(id, d, c\);/.test(body(fc, 'static void FcStrip(')) && /try \{ FcStrip\(id, d, sFcJob\[id\]\); \}\s*catch [^\n]*FcClearRest\(sFcJob\[id\], err\);/.test(body(fc, 'static void FcBodyDropped('))],
    ['clear rest: the end handle too, each handle guarded and left invalid', /all\.Add\(sFcEndF\);[^]*FC\.Guard\("clear " \+ f\.Name, [^\n]*\n\s*f\.SetValue\(c, AlarmHandle\.kInvalidHandle\);/.test(body(fc, 'static void FcClearRest('))],
    ['settle: performance written even when the pay throws', /FcPayOut\(d, c, r\);\s*\}\s*finally \{ sFcPerfF\.SetValue\(c, r\.Perf\); \}/.test(body(fc, 'static FC.Settle FcSettleRun('))
      && /try \{ return FcSettleRun\(id, d, c, now, close\); \}/.test(body(fc, 'static FC.Settle FcSettle('))],
    ['gone: no pay, no levels, log only', /long due = FC\.TakeDue\(r\);/.test(body(fc, 'static void FcHandGone(')) && /FcLog\("handback gone/.test(body(fc, 'static void FcHandGone('))
      && !/PayOwnerSim|FcPayOut|PromoteSim|DemoteSim|sFcSetupM/.test(body(fc, 'static void FcHandGone('))],
    ['counters 6242-6244 in registry', /kFcH = 6242/.test(fc) && /kFcHN = 3/.test(fc) && /\| 6242-6244 \| far-Sim career creation hand-back/.test(reg)],
    ['ticked from UdTick, reset with UdReset', /FcTick\(\);/.test(ud) && /UdReset\(\) \{ UhReset\(\);[^}\n]*FcReset\(\);/.test(ud)],
    ['go-live post-hook after EA Instantiate', /s = PosOrig\([^]{0,1200}if \(s != null && sFc\.Count > 0\) FcGoLive\(/.test(ud)],
    ['no save path of ours (runtime records only)', !/SaveGame|Persistable|ISaveable/.test(fc)],
    ['adapter is the only read of FS-16', (fc.match(/sFt4Desc/g) ?? []).length === 2],
    ['counters 6207-6218 in registry', /kFc = 6207/.test(fc) && /kFcN = 12/.test(fc) && /\| 6207-6218 \|/.test(reg)],
    ['no work while paused or saving', /if \(SaveInProgress\(\) \|\| FarHubPaused\(\)\) return;/.test(fc)],
    ['holiday: tune wired to the EA HolidayManager, read live, no cache, no field', /t\.Holiday = FcHoliday;/.test(fc) && /HolidayManager\.Instance/.test(body(fc, 'static bool FcHoliday('))
      && /IsThisDayAHoliday\(t\)/.test(body(fc, 'static bool FcHoliday(')) && !/\?\?|\bs[A-Z]\w*\s*=/.test(body(fc, 'static bool FcHoliday('))],
    ['light logging capped', /const int kFcLogCap = 60;/.test(fc)],
  ];
}

const args = process.argv.slice(2);
if (args.includes('--mutate')) {
  const survivors: string[] = [];
  for (const [i, [name, a, b]] of MUT.entries()) {
    if (!isKilled(name, () => run(once(core, a, b), `-m${i}`))) survivors.push(name);
  }
  const fcSrc = readFileSync(join(SRC, 'FarCareer.cs'), 'utf8');
  for (const [name, a, b] of FC_MUT) {
    if (!fcSrc.includes(a)) { console.log(`MUTANT ANCHOR MISSING: ${name}`); survivors.push(name); continue; }
    if (shape(fcSrc.replace(a, b)).every(([, ok]) => ok)) survivors.push(name);
  }
  const all = MUT.length + FC_MUT.length;
  console.log(`farcareer mutation: ${all - survivors.length}/${all} killed` + (survivors.length ? '; SURVIVED: ' + survivors.join(', ') : ''));
  process.exit(survivors.length ? 1 : 0);
}
if (args.includes('--cov')) {
  // wrap each `if (COND)` of the core in Cov.B("Lnn", COND); a decision is covered when it was seen both true and false
  let s = '', i = 0, line = 1, n = 0;
  const ids: string[] = [];
  while (i < core.length) {
    const j = core.indexOf('if (', i);
    if (j < 0) { s += core.slice(i); break; }
    for (let k = i; k < j; k++) if (core[k] === '\n') line++;
    let depth = 1, k = j + 4;
    while (depth > 0) { if (core[k] === '(') depth++; else if (core[k] === ')') depth--; k++; }
    const id = `L${line}#${n++}`; ids.push(id);
    s += core.slice(i, j) + `if (Cov.B("${id}", ${core.slice(j + 4, k - 1)}))`;
    i = k;
  }
  const cov = join(OUT, 'farcareer-cov.cs'), outf = join(OUT, 'farcareer-cov.txt');
  writeFileSync(cov, `namespace Ts3Fixes { public static class Cov {
  static readonly System.Collections.Generic.Dictionary<string, int> s = new System.Collections.Generic.Dictionary<string, int>();
  static Cov() { System.AppDomain.CurrentDomain.ProcessExit += delegate { var l = new System.Collections.Generic.List<string>(); foreach (var e in s) l.Add(e.Key); System.IO.File.WriteAllText(System.Environment.GetEnvironmentVariable("COV_OUT"), string.Join("\\n", l.ToArray())); }; }
  public static bool B(string id, bool v) { s[id + (v ? ":T" : ":F")] = 1; return v; } } }`);
  if (!run(s, '-cov', [cov], { COV_OUT: outf })) { console.log('coverage build FAILED the rules'); process.exit(1); }
  const seen = new Set(readFileSync(outf, 'utf8').split('\n'));
  const half = ids.filter(d => !(seen.has(d + ':T') && seen.has(d + ':F')));
  console.log(`farcareer decision coverage: ${ids.length - half.length}/${ids.length} decisions both ways` + (half.length ? '; one-way: ' + half.map(d => d + (seen.has(d + ':T') ? '(T only)' : seen.has(d + ':F') ? '(F only)' : '(never)')).join(', ') : ''));
  process.exit(half.length ? 1 : 0);
}
let bad = 0;
for (const [name, ok] of shape()) if (!ok) { bad++; console.log('FAIL shape: ' + name); }
console.log(`farcareer shape: ${shape().length - bad}/${shape().length}`);
if (!run(core, '')) bad++;
process.exit(bad ? 1 : 0);
