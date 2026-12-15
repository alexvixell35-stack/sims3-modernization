// Offline self-check of clouded save-complete (mods/ts3fixes/src/CloudedSaveAll.cs, docs/370 §67): the pure rules, the game-side
// wiring by text, and mutations that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/savecomplete/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(src: string, tag: string): boolean {
  const f = join(out, `savecomplete${tag}.cs`), exe = join(out, `savecomplete-test${tag}.exe`);
  writeFileSync(f, src);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/define:SAVEALL_TEST', `/out:${exe}`,
    join(import.meta.dirname, 'SaveCompleteTest.cs'), f], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const sa = readFileSync(join(SRC, 'CloudedSaveAll.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'latin1');
const sb = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'utf8');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!run(sa, '')) process.exit(1);

const shape: [string, boolean][] = [
  ['switch default on', /\[Tunable\] public static bool kCloudedSaveComplete = true;/.test(inst) && bf.includes('<kCloudedSaveComplete value="True" />')],
  ['gate: cloudedborn + kCloudedSaveComplete', /static bool ScOn\(\) \{ return ShortcutOn\("cloudedborn"\) && Instantiator\.kCloudedSaveComplete; \}/.test(sa)],
  ['game save: barrier settle pages in (ScPageInAll) then flushes, re-cloud queue after EA', /work \+= ScPageInAll\(paged\);[^]{0,300}work \+= CbSaveFlush\(travel, sSbPassN == 1\);/.test(sb) && /SaveGameOrig\(info, bIsTravelling\);[^]{0,400}return r;\s*\}\);/.test(born) && /try \{ ScAfterSave\(paged, travel, r, ms\); \}/.test(sb)],
  ['travel save: same barrier, no re-cloud', /SaveTravelHook\(\)\s*\{\s*return SbRun\(true, "travel save"/.test(born) && /travel \|\| !RecloudOn\(\)/.test(sa)],
  ['no page-out in the save window (one barrier flag)', /static void SaveFreeze\(string why\)[^\n]*sSaveBarrier = true;/.test(sb) && /static void SbReset\(\) \{ sSaveBarrier = false;/.test(sb) && /static void ScReset\(\) \{ SbReset\(\);/.test(sa)],
  ['re-cloud waits for saves, checks and the hold', /if \(sScQueue\.Count == 0 \|\| sScHold \|\| sRcJob != null \|\| sSaveBarrier \|\| SaveInProgress\(\)\) return;/.test(sa) && /if \(pending\) return;/.test(sa)],
  // household / selected / unknown scope: the re-cloud runs through RcOut (RecloudDecide + ClearArea), never its own page-out
  ['re-cloud only through the re-cloud job (RcOut rules)', /sRcJob = "recloud:0x" \+ next\.ToString\("X16"\);/.test(sa) && !/OutBegin|OutWrite|PageOut/.test(sa)],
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
    ['barrier: page-ins and flush in the settle pass, snapshot after the settle, EA write last', /CslPageInDeferred\([^;]*\);[^]{0,200}ScPageInAll\(paged\);[^]{0,160}CbSaveFlush\(travel, sSbPassN == 1\);/.test(b) && /delegate \{ ms = [^]{0,200}SbSnapshot\(travel, kind, paged\);[^]{0,300}(?:write,|delegate \{ return DvRecheck\(\) \? write\(\) :)/.test(b)],
    ['snapshot stages after the settle, before the write', /SbSnapshot\(bool travel, string kind, List<ulong> paged\)[^]{0,700}CslStageStep\(kind\);/.test(b)],
    ['page-in-deferred step pages in only (no staging)', /static int CslPageInDeferred\(string why\)\s*\{(?:(?!CslStage\(\))[^])*?\n        \}/.test(c)],
    ['stage step gated on cloudedsaveload + cloudedborn', /static void CslStageStep\(string why\)\s*\{\s*try \{ if \(CslNative\(\) && ShortcutOn\("cloudedsaveload"\) && ShortcutOn\("cloudedborn"\)\) CslStage\(\); \}/.test(c)],
  ];
}
shape.push(...stageOrder(sb, csl));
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
  ['snapshot (staging) moved before the settle: SbSnapshot call dropped from the snapshot step', b => b.replace(' SbSnapshot(travel, kind, paged); net0', ' net0'), c => c],
  ['staging dropped from the snapshot', b => b.replace('CslStageStep(kind);   //', '//'), c => c],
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
  ['re-cloud on FAIL', ' && !answer.Contains("FAIL")', ''],
  ['retry forever', 'nowUs - firstUs < kRetryUs', 'true'],
  ['no retry', 'return 2;', 'return 1;'],
  ['null answer counted as done', 'if (answer == null) return 1;', 'if (answer == null) return 0;'],
  ['log key renamed', '" recloud-ms="', '" recloudms="'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!sa.includes(from)) { console.log('FAIL mutation anchor missing: ' + name); process.exit(1); }
  if (run(sa.replace(from, to), '-mut')) console.log('FAIL mutant survived: ' + name); else killed++;
}
if (killed !== mutants.length) process.exit(1);
console.log(`savecomplete mutations killed ${killed}/${mutants.length}`);
