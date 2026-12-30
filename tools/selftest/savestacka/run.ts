// Offline self-check of save-stack group A (BuRouteHook rules, VisitCommunityLotHook.RunHook; docs/1016 section 20).
// 1. SaveHold token model (real SaveHold.cs, model rules) compiled with .NET Framework csc.
// 2. Source shape of the REAL BlockedUse.cs / Fixes.cs: the sleeping rule bodies name no class of ours, hold only a token,
//    release it on a non-normal exit (finally), and every SaveHold.Put sits in a Start helper.
//   node tools/selftest/savestacka/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'savestacka-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SaveStackATest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SaveHold.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// ---- source shape ----
let fail = 0;
const check = (ok: boolean, what: string) => { if (!ok) { fail++; console.log('FAIL ' + what); } };
const own = /\b(SjcCase|WhsCase|BuCase|RuCase|VlCase|SrCase|UnCase|ReachResult|ReachPolicy|VwfTrip)\b/;

// the body of `<ret> Name(` at the given indentation, up to the closing brace at the same indentation
function body(src: string, name: string, sig: RegExp): string | null {
  const m = sig.exec(src);
  if (!m) return null;
  const lineStart = src.lastIndexOf('\n', m.index) + 1;
  const indent = /^\s*/.exec(src.slice(lineStart))![0];
  const open = src.indexOf('{', m.index);
  const close = src.indexOf('\n' + indent + '}', open);
  return src.slice(open, close + 1);
}
const bu = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'BlockedUse.cs'), 'utf8');
const fx = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'Fixes.cs'), 'utf8');

// rule -> its start helper(s) and end helper(s)
const rules: Record<string, string[]> = {
  RouteJig: ['JigStart', 'JigEnd'], RouteUse: ['UseStart', 'BuNear', 'BuEnd'], RouteReach: ['RuStart', 'RuEnd'],
  RouteReach2: ['RaStart', 'RaEnd'], RouteView: ['VlStart', 'VlEnd'], RouteSocial: ['SrStart', 'SrEnd'], RouteStuck: ['UnStart', 'UnEnd'],
};
for (const [rule, helpers] of Object.entries(rules)) {
  const b = body(bu, rule, new RegExp(`\\n\\s+int ${rule}\\((Sim sim, )?Route r(, bool afterWalk)?\\)\\r?\\n`));
  if (!b) { check(false, `${rule}: body found`); continue; }
  check(!own.test(b), `${rule}: no class of ours in the sleeping frame`);
  check(/\bfinally\b/.test(b), `${rule}: finally round the walk`);
  check(!/\bSaveHold\.Put\b/.test(b), `${rule}: Put only in the start helper`);
  for (const h of helpers) check(new RegExp(`\\b${h}\\(`).test(b), `${rule}: calls ${h}`);
  check(/RouteOrig\(/.test(b), `${rule}: still walks`);
}
// every Put of a route rule sits in a Start helper (or JigStart)
const puts = [...bu.matchAll(/SaveHold\.Put\(/g)].length;
let putsInStart = 0;
for (const h of ['JigStart', 'UseStart', 'RuStart', 'RaStart', 'VlStart', 'SrStart', 'UnStart', 'RaPointHold', 'BuBeginCase']) {
  const b = body(bu, h, new RegExp(`\\n\\s+(static )?(int|long) ${h}\\(`));
  if (!b) { check(false, `${h}: body found`); continue; }
  putsInStart += [...b.matchAll(/SaveHold\.Put\(/g)].length;
}
// the frozen-copy overload BuApproach(Sim, Route, BuCase) wraps the case in a token for the live helper (group F2); only frozen v035/v034 copies call it
putsInStart += [...(body(bu, 'BuApproach', /\n\s+static int BuApproach\(Sim sim, Route r, BuCase k\)/) ?? '').matchAll(/SaveHold\.Put\(/g)].length;
// route frames D: BuBeginCase never sleeps and hands its token to BuBeginKey, which drops it unless it keeps the case
check(/if \(!keep\) SaveHold\.Drop\(t\);/.test(body(bu, 'BuBeginKey', /\n\s+static long BuBeginKey\(/) ?? ''), 'BuBeginKey: drops an unkept token');
check(puts === putsInStart && puts >= 7, `BlockedUse.cs: ${puts} Put calls, ${putsInStart} in Start helpers`);
// group F2: the sleeping frames of reachuse2 hold tokens, not our classes (the old TryResolve overload is frozen-copy only)
for (const h of ['RaStart', 'JigBegin'])
  check(!own.test(body(bu, h, new RegExp(`\\n\\s+(int|long) ${h}\\(`)) ?? 'ReachResult'), `${h}: no class of ours in the frame`);
const ra = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'ReachAssist.cs'), 'utf8');
for (const h of ['RaResolveHeld'])
  check(!own.test(body(ra, h, new RegExp(`\\n\\s+(internal |public )?static (void|long) ${h}\\(`)) ?? 'ReachResult'), `${h}: no class of ours in the frame`);
// review 2026-12-20: the faded snaps run in frames without a class of ours (BuApproach(long), BuAfterPlan, RaEnd, FireReachResolve); Pre/Tail helpers do the case work
const own2 = /\b(BuCase|BuExit|BuSlots|ReachResult|ReachPolicy|FireReachPolicy|SpotVerdicts)\b/;
const fr = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'FireReach.cs'), 'utf8');
const snapFrames: [string, string, RegExp][] = [
  [bu, 'BuApproach(long)', /\n\s+static int BuApproach\(Sim sim, Route r, long kt\)/], [bu, 'BuAfterPlan', /\n\s+internal static RoutePlanResult BuAfterPlan\(/],
  [bu, 'RaEnd', /\n\s+int RaEnd\(Sim sim, Route r, long h, bool walked\)/], [fr, 'FireReachResolve', /\n\s+static Route FireReachResolve\(/],
  [ra, 'FinishHeld', /\n\s+public static int FinishHeld\(/],
];
for (const [src, nm, sig] of snapFrames) {
  const b = body(src, nm, sig);
  check(b !== null && !own2.test(b) && /\bHhSnap\(|FinishHeld\(/.test(b), `${nm}: snap frame holds no class of ours`);
}
check(/HhSnap\(/.test(body(bu, 'BuApproachRest', /\n\s+static int BuApproachRest\(/) ?? 'HhSnap(') === false, 'BuApproachRest: no snap inside the frame that holds the case');
check(/HhSnap\(/.test(body(fr, 'FrSteps', /\n\s+static Route FrSteps\(/) ?? 'HhSnap(') === false && /HhSnap\(/.test(body(fr, 'FrSnapPrep', /\n\s+static bool FrSnapPrep\(/) ?? 'HhSnap(') === false, 'FrSteps / FrSnapPrep: no snap with the policy');
check(/HhSnap\(/.test(body(ra, 'RaFinishPre', /\n\s+static int RaFinishPre\(/) ?? 'HhSnap(') === false, 'RaFinishPre: no snap with the record');
check(/if \(j == null\) return kStEa;/.test(body(bu, 'JigAnswer', /\n\s+int JigAnswer\(/) ?? ''), 'JigAnswer: a lost record answers the game');
// review 2026-12-20 G3 #2: UrRepairSim's check sleeps on its job: token only (SpotVerdictH + SpvHoldFor), no SpotVerdicts / RouteProfile local, Drop in finally
const uf = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'UnseenFallback.cs'), 'utf8');
const urb = body(uf, 'UrRepairSim', /\n\s+static bool UrRepairSim\(/) ?? '';
check(urb !== '' && !/\b(SpotVerdicts|RouteProfile|var)\b|Verdicts\(lot\)|\bSpotVerdict\(|ProfileOf\(/.test(urb) && /SpvHoldFor\(/.test(urb) && /SpotVerdictH\(/.test(urb) && /try\s*\{[^{}]*SpotVerdictH\([^{}]*\}[^\n]*\s*finally\s*\{\s*SaveHold\.Drop\(/.test(urb), 'UrRepairSim: sleeping check holds only the SaveHold number');
// each End helper drops
for (const h of ['JigEnd', 'RuEnd', 'RaEnd', 'VlEnd', 'SrEnd', 'WhsFinish', 'BuEnd'])
  check(/SaveHold\.Drop\(/.test(body(bu, h, new RegExp(`\\n\\s+(int|void) ${h}\\(`)) ?? ''), `${h}: drops the token`);
// UnEnd drops through UnAfterKey > UnRead > UnTake (Unstuck.cs, route frames D)
const un = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'Unstuck.cs'), 'utf8');
check(/UnAfterKey\(/.test(body(bu, 'UnEnd', /\n\s+int UnEnd\(/) ?? '') && /if \(!UnRead\(h, /.test(un) && /UnCase k = UnTake\(t\);/.test(un) && /SaveHold\.Drop\(t\);/.test(un), 'UnEnd: drops the token');
// RunHook
const vi = fx.indexOf("SaveHold.Put(VisitTripBegin(actor, Target");  // the live hook; the frozen _v035 copy calls VisitTripBegin earlier in the file
const run = fx.slice(fx.lastIndexOf("public bool RunHook()", vi), fx.indexOf("return VisitTail(", vi));
const vt = body(fx, 'VisitTail', /\n\s+bool VisitTail\(/) ?? '';
check(run.length > 0 && !/\bVwfTrip\b/.test(run) && /SaveHold\.Put\(/.test(run) && /finally/.test(run), 'RunHook: token only, finally');
check(/SaveHold\.Drop\(hold\)/.test(vt) && /finally/.test(vt), 'VisitTail: drops the token in finally');
console.log(fail === 0 ? 'savestacka source shape: PASS' : `savestacka source shape: ${fail} FAIL`);
process.exit(fail === 0 ? 0 : 1);
