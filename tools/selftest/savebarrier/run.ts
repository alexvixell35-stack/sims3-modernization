// Offline self-check of the clouding save barrier (mods/ts3fixes/src/CloudedSaveBarrier.cs, docs/412 §3, docs/370 §218): the pure
// order (SaveBarrierCore.Run) on a model world per docs/412 §2 symptom class (yield, sidecar moment, half state), each also run in
// the old hook order where it must break; the game-side wiring by text; source mutants that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/savebarrier/run.ts [--self-check]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(src: string, tag: string): boolean {
  const f = join(out, `savebarrier${tag}.cs`), exe = join(out, `savebarrier-test${tag}.exe`);
  writeFileSync(f, src);
  try {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/define:SAVEBARRIER_TEST', `/out:${exe}`,
      join(import.meta.dirname, 'SaveBarrierTest.cs'), f], { stdio: tag ? 'ignore' : 'inherit' });
    execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit', timeout: 20000 });
    return true;
  } catch { return false; }
}

const sb = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8').replace(/\r\n/g, '\n');   // CRLF checkouts (core.autocrlf): the mutation anchors are LF
if (!run(sb, '')) process.exit(1);

const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');
const born = rd('CloudedBorn.cs'), rc = rd('CloudedRecloud.cs'), sa = rd('CloudedSaveAll.cs'), csl = rd('CloudedSaveLoad.cs'),
  spi = rd('CloudedSliced.cs'), cx = rd('CloudedCatchUp.cs'), fp = rd('FarSimPark.cs'), ds = rd('DisposeSpread.cs');
const all = [born, rc, sa, csl, spi, cx, fp, ds, rd('CloudedPreload.cs'), rd('CloudedSecondMark.cs'), rd('CloudedFrozenPageOut.cs')].join('\n');
const nat = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded.cpp'), 'utf8');
const shape: [string, boolean][] = [
  ['both forwarders run the barrier', /SaveGameHook\([^]{0,700}return SbRun\(travel, [^;]*SaveGameOrig\(info, bIsTravelling\)/.test(born) && /SaveTravelHook\(\)\s*\{\s*return SbRun\(true, "travel save", delegate \{ return SaveTravelOrig\(\); \}\);/.test(born)],
  ['game side uses the pure order', /r = SaveBarrierCore\.Run\(travel,/.test(sb)],
  ['settle pass: in-flight, page-ins, checks, catch-up', /RcSliceFlushAny\([^]{0,400}SpiFlushAll\([^]{0,400}CslPageInDeferred\([^]{0,80}RecloudSavePageIn\(\);[^]{0,60}ScPageInAll\(paged\);[^]{0,200}CbSaveFlush\(travel, sSbPassN == 1\);[^]{0,300}CxDrainAll\(/.test(sb)],
  ['snapshot: clock, save snap, defer list', /static void SbSnapshot[^]{0,300}CbClock\(\);[^]{0,200}CbSaveSnapTake\(\);[^]{0,200}CslStageStep\(kind\);/.test(sb)],
  ['freeze read: CbStep', /if \(n <= 0 \|\| sSaveBarrier\) return;/.test(born)],
  ['freeze read: RcStep', /StepRuns\(sRcJob != null, RcPaused\(\), sSaveBarrier \|\| SaveInProgress\(\)\)/.test(rc)],
  ['freeze read: ScStep', /sRcJob != null \|\| sSaveBarrier \|\| SaveInProgress\(\)\) return;/.test(sa)],
  ['freeze read: SpiStep', /if \(!SpiAny\(\) \|\| sSaveBarrier\) return false;/.test(spi)],
  ['freeze read: catch-up scheduling', /static bool CxSyncNow\(\) \{ return !sCbSaveHooked \|\| sSaveBarrier \|\|/.test(cx)],
  ['freeze read: far parking', /excl != FM\.XNone \|\| sSaveBarrier \? kGf1 : 0;/.test(fp)],
  ['options prefix: freeze only, no clouding calls', ds.includes('SaveFreeze("options");') && !/RecloudSavePageIn|ScPageInAll|CbSaveFlush|CslPageInDeferred/.test(ds) && /finally \{ if \(!SbBusy\(\)\) SaveThaw\(\); \}/.test(ds)],
  ['gate: inner normal save 11, inner travel waits, left in finally', /if \(SbBusy\(\) && !CloudedSaveGuardCore\.Ignored\(travel, kind\)\)\s*\{[^}]*return 11;\s*\}\s*if \(SbBusy\(\)\)\s*\{\s*while \(SaveGate\.Wait\([^]{0,700}int token = SaveGate\.Enter\([^\n]*\n\s*sThMoveCancel = move;[^\n]*\n\s*try \{ uint r = SbRunRedo\(travel, kind, write\); sThMoveCancel = move && r != 0; return r; \}\s*finally \{ SaveGate\.Leave\(token\); \}/.test(sb)],
  ['gate: refreshed by every pass and page-in, freed at world quit', /static bool SbPass\([^]{0,90}sSbPassN\+\+; SbAlive\(\);/.test(sb) && /static void SbPagedNote\([^\n]*\n\s*\{\s*SbAlive\(\);/.test(sb) && /static void SbReset\(\) \{[^\n]*SaveGate\.Reset\(\);/.test(sb)],
  ['travel stays frozen until world quit (ScReset -> SbReset)', /static void ScReset\(\) \{ SbReset\(\);/.test(sa)],
  ['retired code gone', !/\bsCbSaving\b|\bsRcSaving\b|CbSaveClock|CslSaveStep|CslBeforeSave|CbSaveSnapAfterFlush/.test(all)],
  ['native nets are assert-and-log', (nat.match(/Log\("save-barrier: native net fired/g) || []).length === 2 && /what == 100 \? \(DWORD\)g_clSbNet/.test(nat)],
  ['per-save log line', /DiagLine\(SaveBarrierCore\.Line\(kind, passes, settled, ms, paged\.Count, net, r\)\)/.test(sb)],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log('FAIL shape: ' + n); bad++; }
if (bad) process.exit(1);
console.log(`savebarrier source shape ok (${shape.length} checks)`);

const mutants: [string, string, string][] = [
  ['skip settle', 'passes = Settle(pass, out settled);', 'passes = 0; settled = true;'],
  ['snapshot before settle', `            passes = Settle(pass, out settled);
            if (!settled) notSettled();
            snapshot();`, `            snapshot();
            passes = Settle(pass, out settled);
            if (!settled) notSettled();`],
  ['commit on failure', 'public static bool Commit(uint result) { return result == 0; }', 'public static bool Commit(uint result) { return true; }'],
  ['no freeze', '            freeze();\n', ''],
  ['travel thaws', 'return !travel; }', 'return true; }'],
  ['no cap log', 'if (!settled) notSettled();', ''],
  ['policy: born pages in in manifest mode', '(complete && (born || reclouded))', '(born || (complete && reclouded))'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!sb.includes(from)) { console.log('FAIL mutation anchor missing: ' + name); process.exit(1); }
  if (run(sb.replace(from, to), '-mut')) console.log('FAIL mutant survived: ' + name); else killed++;
}
console.log(`savebarrier mutations killed ${killed}/${mutants.length}`);
process.exit(killed === mutants.length ? 0 : 1);
