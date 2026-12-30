// Offline self-check of clouded save-complete (mods/ts3fixes/src/CloudedSaveAll.cs, docs/370 §67): the pure rules, the game-side
// wiring by text, and mutations that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/savecomplete/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(src: string, tag: string): boolean {
  const f = join(out, `savecomplete${tag}.cs`), exe = join(out, `savecomplete-test${tag}.exe`);
  writeFileSync(f, src);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/define:SAVEALL_TEST', `/out:${exe}`,
    join(import.meta.dirname, 'SaveCompleteTest.cs'), f], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);
}

const sa = readFileSync(join(SRC, 'CloudedSaveAll.cs'), 'utf8').replace(/^ *\/\/ mutant:.*\r?\n/gm, ''); // else a mutant hits the marker line
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'latin1');
const sb = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'utf8');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!run(sa, '')) process.exit(1);

const shape: [string, boolean][] = [
  ['switch default on', /\[Tunable\] public static bool kCloudedSaveComplete = true;/.test(inst) && bf.includes('<kCloudedSaveComplete value="True" />')],
  ['no-empty-lot switch default on', /\[Tunable\] public static bool kCloudedNoEmptyLot = true;/.test(inst) && bf.includes('<kCloudedNoEmptyLot value="True" />')],
  ['gate: cloudedborn + (kCloudedSaveComplete or kCloudedNoEmptyLot)', sa.includes('static bool ScOn() { return SaveAllCore.On(ShortcutOn("cloudedborn"), Instantiator.kCloudedSaveComplete, Instantiator.kCloudedNoEmptyLot); }')],
  ['page-in asks the gate', sa.includes('if (!ScOn() || CbCount() <= 0) return 0;')],
  ['game save: barrier settle pages in (ScPageInAll) then flushes, re-cloud queue after EA', /work \+= ScPageInAll\(paged\);[^]{0,300}work \+= CbSaveFlush\(travel, sSbPassN == 1\);/.test(sb) && /SaveGameOrig\(info, bIsTravelling\);[^]{0,800}return r;\s*\}\);/.test(born) && /try \{ ScAfterSave\(paged, travel, r, ms\); \}/.test(sb)],
  ['travel save: same barrier, no re-cloud', /SaveTravelHook\(\)\s*\{\s*return SbRun\(true, "travel save"/.test(born) && /travel \|\| !RecloudOn\(\)/.test(sa)],
  ['no page-out in the save window (one barrier flag)', /static void SaveFreeze\(string why\)[^\n]*sSaveBarrier = true;/.test(sb) && /static void SbReset\(\) \{ SbRestore\(\); sSbGone\.Clear\(\); sFsDeferred = false; SbOweDrop\(\); sSbNoteSeen = false; sSaveBarrier = false;/.test(sb) && /static void ScReset\(\) \{ SbReset\(\);/.test(sa)],
  ['re-cloud waits for saves, checks and the hold', /if \(sScQueue\.Count == 0 \|\| sScHold \|\| sRcJob != null \|\| sSaveBarrier \|\| SaveInProgress\(\)\) return;/.test(sa) && /if \(pending\) return;/.test(sa)],
  // household / selected / unknown scope: the re-cloud runs through RcOut (RecloudDecide + ClearArea), never its own page-out
  ['re-cloud only through the re-cloud job (RcOut rules)', /RcHand\("recloud:0x" \+ next\.ToString\("X16"\), sScFirst\[next\]\);/.test(sa) && !/OutBegin|OutWrite|PageOut/.test(sa)],
  // AW33: the take-out wait of a handed lot counts from its first try (RcHand, CloudedLimits.HandT0), never from an older job's start
  ['the hand-off sets the re-cloud begin state', /static void RcHand\(string op, long firstUs\)\s*\{\s*sRcNpcT0 = CloudedLimits\.HandT0\(firstUs, CbNowUs\(\)\);/.test(readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8'))],
  ['ScStep runs before RcStep in CbStep', /ScStep\(\);(?:[^\n]*\n){1,3}?\s+RcStep\(\);/.test(born)],
  ['reset at world load and quit', (born.match(/ScReset\(\);/g) || []).length === 2 && /SbReset\(\)/.test(sa)],
  ['harness ops wired', born.includes('if (op.StartsWith("savecomplete-")) return ScHarness(op);')],
  ['log line keys', /"clouded-savecomplete: lots=" \+ lots \+ " pagein-ms=" \+ [^;]+" recloud-ms=" \+ recloudMs \+ " save=" \+ save/.test(sa)],
];
// docs/370 §212: the defer list is staged after the save-complete page-in and the check drain, right before EA's write (EA 1208w
// China: staged first, the list said 7 objects for a lot saved with 45). Text checks + source mutants that must fail them.
const csl = readFileSync(join(SRC, 'CloudedSaveLoad.cs'), 'utf8');
function stageOrder(b: string, c: string): [string, boolean][] {
  return [
    ['barrier: page-ins and flush in the settle pass, snapshot after the settle, EA write last', /CslPageInDeferred\([^;]*\);[^]{0,200}ScPageInAll\(paged\);[^]{0,160}CbSaveFlush\(travel, sSbPassN == 1\);/.test(b) && /delegate\s*\{\s*DsWatchTick\(false\); ms = [^]{0,300}SbSnapshot\(travel, kind, paged\);[^]{0,300}delegate\s*\{(?:(?!write\(\))[^}]){0,240}string unmade = DvRecheck\([^;]*\);\s*if \(unmade != null\) \{ if \(moveOnly\) return [^;]*kOtherError;[^}]{0,120}\}(?:(?!write\(\))[^}]){0,440}if \(SbLate\(\)\) \{ if \([^{}]*\) \{ SbTellLate\(kSbNotMade\); \} return 11; \}[^\n}]*\n\s*return write\(\);/.test(b.replace(/^[ \t]*\/\/.*\r?\n/gm, '').replace(/[ \t]+\/\/[^\n"]*/g, '').replace(/[ \t]{2,}/g, ' '))],
    ['snapshot stages after the settle, before the write', /SbSnapshot\(bool travel, string kind, List<ulong> paged\)[^]{0,700}CslStageStep\(kind\);/.test(b)],
    ['page-in-deferred step pages in only (no staging)', /static int CslPageInDeferred\(string why\)\s*\{(?:(?!CslStage\(\))[^])*?\n        \}/.test(c)],
    ['stage step gated on cloudedsaveload + cloudedborn', /static void CslStageStep\(string why\)\s*\{\s*try \{ if \(CslNative\(\) && ShortcutOn\("cloudedsaveload"\) && ShortcutOn\("cloudedborn"\)\) CslStage\(\); \}/.test(c)],
  ];
}
shape.push(...stageOrder(sb, csl));
// docs/1056 H1: the sliced re-cloud after a save
shape.push(
  ['slice switch default on', /\[Tunable\] public static bool kCloudedSliceSaveComplete = true;/.test(inst) && bf.includes('<kCloudedSliceSaveComplete value="True" />')],
  ['only the running save-complete lot slices', /static bool ScSlices\(ulong id\) \{ return Instantiator\.kCloudedSliceSaveComplete && id != 0 && id == sScRunning; \}/.test(sa)],
  ['second save carries the queue, switch on only', /List<ulong> next = keep \? SaveAllCore\.Carry\(sScQueue, done\) : done;/.test(sa)],
  ['step cost around RcStep, both arms', /long sc0 = ScCostT0\(\);[^\n]*\n\s+RcStep\(\);[^\n]*\n[^\n]*ScCost\(sc0\);/.test(born) && !/ScCostT0\(\) \{[^\n]*kCloudedSliceSaveComplete/.test(sa)],
  ['step cost reset per save, logged', /sc\[kScStepMax\] = sc\[kScStepTotal\] = sc\[kScSteps\] = sc\[kScWalkRetry\] = 0;/.test(sa) && (sa.match(/ScCostLine\(\)/g) || []).length === 3],
  ['walk retry is counted', /sScTries\[id\] = tries \+ 1; PatchCounters\(\)\[kScWalkRetry\]\+\+; sScFirst\.Remove\(id\);/.test(sa)],
  ['lots= recounted when a second save carries lots', /if \(!ScOn\(\) \|\| \(sScLots == 0 && !carry\)\) return;/.test(sa) && /if \(carry\) sScLots = SaveAllCore\.BatchLots\(next, sScRunning != 0\);/.test(sa)],
  ['pause time off the freeze cap, switch on only', /sFpoIt != null && Instantiator\.kCloudedSliceSaveComplete\) sFpoUs = RecloudCore\.UnheldT0\(sFpoUs,/.test(readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8'))],
);
// docs/1001 + docs/1005 §1: a lot carry-save took for this save is not paged in by save-complete; every other out lot is. A carried
// lot that pages in anyway loses its mark and logs the line the carry queues forbid; native writes such a lot live.
const carryInl = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded-carry.inl'), 'utf8');
function carrySkip(a: string, b: string, n: string): [string, boolean][] {
  return [
    ['save-complete lists every out lot except the carried ones', a.includes('for (int i = 0; i < CloudedIc.Count(); i++) { ulong id = CloudedIc.Id(i); if (!sCarry.ContainsKey(id)) ids.Add(id); }')],
    ['carry picks before save-complete in the settle pass', /CslPageInDeferred\([^;]*\);[^]*ScPageInAll\(paged\);/.test(b)],
    ['a carried lot that pages in loses its mark and logs', /static void SbPagedNote\([^]{0,160}if \(sCarry\.Remove\(id\)\)[^]{0,200}"clouded carry: carried lot paged in lot=0x"/.test(b)],
    ['native writes a marked lot that is in again as a live lot', /if \(g_clCarryMark\[i\] == id\) marked = ClFind\(g_clSet, g_clSetN, id\) >= 0;/.test(n)],
  ];
}
shape.push(...carrySkip(sa, sb, carryInl));
const skipMutants: [string, (a: string) => string, (b: string) => string, (n: string) => string][] = [
  ['carry skip removed from save-complete', a => a.replace('if (!sCarry.ContainsKey(id)) ids.Add(id);', 'ids.Add(id);'), b => b, n => n],
  ['carry skip inverted', a => a.replace('if (!sCarry.ContainsKey(id)) ids', 'if (sCarry.ContainsKey(id)) ids'), b => b, n => n],
  ['carry mark kept on a page-in', a => a, b => b.replace('if (sCarry.Remove(id))', 'if (sCarry.ContainsKey(id))'), n => n],
  ['native writes the old record of a live lot', a => a, b => b, n => n.replace('marked = ClFind(g_clSet, g_clSetN, id) >= 0;', 'marked = true;')],
];
for (const [name, ma, mb, mn] of skipMutants) {
  const a2 = ma(sa), b2 = mb(sb), n2 = mn(carryInl);
  if (a2 === sa && b2 === sb && n2 === carryInl) { console.log('FAIL carry-skip mutation anchor missing: ' + name); process.exit(1); }
  if (carrySkip(a2, b2, n2).every(([, ok]) => ok)) { console.log('FAIL carry-skip mutant survived: ' + name); process.exit(1); }
}
console.log(`savecomplete carry-skip mutations killed ${skipMutants.length}/${skipMutants.length}`);
const orderMutants: [string, (b: string) => string, (c: string) => string][] = [
  ['snapshot (staging) moved before the settle: SbSnapshot call dropped from the snapshot step', b => b.replace('if (!over) SbSnapshot(travel, kind, paged);', ''), c => c],
  ['staging dropped from the snapshot', b => b.replace('CslStageStep(kind);   //', '//'), c => c],
  ['EA write ahead of the late check', b => b.replace('if (SbLate()) {', 'return write(); if (SbLate()) {'), c => c],
  ['EA write ahead of the recheck', b => b.replace('string unmade = DvRecheck(', 'return write(); string unmade = DvRecheck('), c => c],
  ['staging back in the page-in-deferred step', b => b, c => c.replace(/(static int CslPageInDeferred\(string why\)\s*\{)/, '$1 CslStage();')],
];
for (const [name, mb, mc] of orderMutants) {
  const b2 = mb(sb), c2 = mc(csl);
  if (b2 === sb && c2 === csl) { console.log('FAIL order mutation anchor missing: ' + name); process.exit(1); }
  if (stageOrder(b2, c2).every(([, ok]) => ok)) { console.log('FAIL order mutant survived: ' + name); process.exit(1); }
}
console.log(`savecomplete stage-order mutations killed ${orderMutants.length}/${orderMutants.length}`);

let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log('FAIL shape: ' + n); bad++; }
if (bad) process.exit(1);
console.log(`savecomplete source shape ok (${shape.length} checks)`);

const mutants: [string, string, string][] = [
  ['no-empty-lot switch ignored', 'born && (complete || noEmptyLot)', 'born && complete'],
  ['pages in with clouding off', 'born && (complete', '(complete'],
  ['re-cloud on FAIL', ' && !answer.Contains("FAIL")', ''],
  ['retry forever', 'nowUs - firstUs < kRetryUs', 'true'],
  ['no retry', 'return 2;', 'return 1;'],
  ['null answer counted as done', 'if (answer == null) return 1;', 'if (answer == null) return 0;'],
  ['log key renamed', '" recloud-ms="', '" recloudms="'],
  ['walk retries forever', 'triesUsed < kWalkRetries ? 2 : 1', '2'],
  ['stale walk not retried', 'a.Contains("walk stale") || ', ''],
  ['timed-out walk not retried', 'a.Contains("cancelled (frozen-timeout)") || ', ''],
  ['save cancel not retried', ' || a.Contains("cancelled (save)")', ''],
  ['retry reason past 60 s not counted', ' || (a != null && a.Contains("(retry)") && nowUs - firstUs >= kRetryUs)', ''],
  ['every retry reason counted', ' && nowUs - firstUs >= kRetryUs)', ')'],
  ['running lot not in lots=', '(running ? 1 : 0)', '0'],
  ['second save drops the queue', 'new List<ulong>(queued)', 'new List<ulong>()'],
  ['second save doubles lots', 'if (!q.Contains(id)) q.Add(id);', 'q.Add(id);'],
];
let killed = 0;
for (const [name, from, to] of mutants) if (isKilled(name, () => run(once(sa, from, to), '-mut'))) killed++;
if (killed !== mutants.length) process.exit(1);
console.log(`savecomplete mutations killed ${killed}/${mutants.length}`);
