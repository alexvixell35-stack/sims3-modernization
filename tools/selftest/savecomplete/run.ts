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
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'utf8');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!run(sa, '')) process.exit(1);

const shape: [string, boolean][] = [
  ['switch default off', /\[Tunable\] public static bool kCloudedSaveComplete = false;/.test(inst) && bf.includes('<kCloudedSaveComplete value="False" />')],
  ['gate: cloudedborn + kCloudedSaveComplete', /static bool ScOn\(\) \{ return ShortcutOn\("cloudedborn"\) && Instantiator\.kCloudedSaveComplete; \}/.test(sa)],
  ['game save: page in before the flush and EA, re-cloud queue after', /List<ulong> sc = ScPageInAll\(\);[^]{0,120}CbSaveFlush\(bIsTravelling\);[^]{0,120}uint r = SaveGameOrig\(info, bIsTravelling\);\s+SaveNamesLog\("save"\);\s+ScAfterSave\(sc, bIsTravelling, r, ms\);/.test(born)],
  ['travel save: page in at once, no re-cloud', /SaveTravelHook\(\) \{[^}]*ScPageInAll\(\); CbSaveFlush\(true\);[^}]*ScAfterSave\(sc, true, r, ms\);/.test(born) && /travel \|\| !RecloudOn\(\)/.test(sa)],
  ['no page-out in the save window', /sRcSaving = true;[^]{0,800}finally \{ sRcSaving = rcSaving; \}/.test(sa)],
  ['re-cloud waits for saves, checks and the hold', /if \(sScQueue\.Count == 0 \|\| sScHold \|\| sRcJob != null \|\| sRcSaving \|\| sCbSaving \|\| SaveInProgress\(\)\) return;/.test(sa) && /if \(pending\) return;/.test(sa)],
  // household / selected / unknown scope: the re-cloud runs through RcOut (RecloudDecide + ClearArea), never its own page-out
  ['re-cloud only through the re-cloud job (RcOut rules)', /sRcJob = "recloud:0x" \+ next\.ToString\("X16"\);/.test(sa) && !/OutBegin|OutWrite|PageOut/.test(sa)],
  ['ScStep runs before RcStep in CbStep', /ScStep\(\);(?:[^\n]*\n){1,3}?\s+RcStep\(\);/.test(born)],
  ['reset at world load and quit', (born.match(/ScReset\(\);/g) || []).length === 2],
  ['harness ops wired', born.includes('if (op.StartsWith("savecomplete-")) return ScHarness(op);')],
  ['log line keys', /"clouded-savecomplete: lots=" \+ lots \+ " pagein-ms=" \+ [^;]+" recloud-ms=" \+ recloudMs \+ " save=" \+ save/.test(sa)],
];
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
