// Offline self-check of the clouding save barrier (mods/ts3fixes/src/CloudedSaveBarrier.cs, docs/412 §3, docs/370 §218): the pure
// order (SaveBarrierCore.Run) on a model world per docs/412 §2 symptom class (yield, sidecar moment, half state), each also run in
// the old hook order where it must break; the game-side wiring by text; source mutants that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/savebarrier/run.ts [--self-check]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';
{   // on-proof line (docs/handoff/proof-lines-1231.md): it must stay in the gated branch
  const { readFileSync: rd } = await import('node:fs');
  const src = rd(new URL('../../../mods/ts3fixes/src/CloudedSaveGuard.cs', import.meta.url), 'utf8');
  if (!/!travel && !sSgMove && Instantiator\.kCloudedSavePageInFirst && left < n0 \? " pagein-first paged="/.test(src)) { console.log('FAIL proof line missing or ungated in CloudedSaveGuard.cs'); process.exit(1); }
}

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function verdict(r: boolean | null, name: string, kill: () => void) {
  if (r === false) kill(); else console.log(`FAIL mutant ${r ? 'survived' : 'does not compile'}: ${name}`);
}
function run(src: string, tag: string): boolean | null {   // null: does not compile, never a kill
  const f = join(out, `savebarrier${tag}.cs`), exe = join(out, `savebarrier-test${tag}.exe`);
  writeFileSync(f, src);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/define:SAVEBARRIER_TEST', `/out:${exe}`,
    join(import.meta.dirname, 'SaveBarrierTest.cs'), f], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 20000);
}

// LF for the anchors (core.autocrlf checkouts); no `// mutant:` lines, else a mutant hits the marker
const sb = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8').replace(/\r\n/g, '\n').replace(/^ *\/\/ mutant:.*\n/gm, '');
if (!run(sb, '')) process.exit(1);

// saves at once: SbRun .. SbRunOnce cut out of the source, with the pure rules of the same file, the real per-save accessors and CarryOn
const lf = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = lf('CloudedSaveGuardCore.cs');
const perSave = ['ClearNpc.cs', 'DesimSave.cs', 'PetStock.cs', 'CloudedSaveBarrier.cs', 'CloudedSaveGuard.cs', 'CloudedCarry.cs'].map(lf).join('\n');
const lines = ['sCnName', 'sCnCopy', 'sCnGo', 'sCnGoRes', 'sCnWarn', 'sCnLostNow', 'sSbPagedIn', 'sSgSaved', 'sSgMove', 'sSgTrip', 'sSgT0', 'sSgName', 'sCarryRedo', 'sDsInSave'].map(n => {
  const m = perSave.match(new RegExp(`^ *static [^=\\n]*\\b${n} \\{ get \\{ return SaveRun\\.Cur\\.${n}; \\}.*$`, 'm'));
  if (!m) { console.log('FAIL overlap test: no SaveRun accessor for ' + n); process.exit(1); }
  return m[0];
});
const carryOn = perSave.match(/^ *static bool CarryOn\(\).*$/m);
if (!carryOn) { console.log('FAIL overlap test: CarryOn not found'); process.exit(1); }
const cnThere = perSave.match(/^ *static bool CnThere\(string name\)\n[^]*?^ {8}\}$/m);
if (!cnThere) { console.log('FAIL overlap test: CnThere not found'); process.exit(1); }
const kept = perSave.match(/^ *const string kSgNotSaved = .*$/m), keepOld = perSave.match(/^ *static int SbKeepOld\(string file, uint aside\)\r?\n[^]*?^ {8}\}$/m);
if (!kept || !keepOld) { console.log('FAIL overlap test: kSgNotSaved / SbKeepOld not found'); process.exit(1); }
const saveSleep = perSave.match(/^ *static void SaveSleep\(.*$/m);
if (!saveSleep) { console.log('FAIL overlap test: SaveSleep not found'); process.exit(1); }
const real = [...lines, carryOn[0], cnThere[0], saveSleep[0], kept[0], keepOld[0], 'static void SgSay(string t) { }', '        static ulong sSgMoveRedo;', 'static string SgRenamed(string f) { return f; }', 'static void SgSplit(string f) { }'].join('\n');
function overlap(src: string, tag: string, acc = real, rules = core): boolean | null {   // null: does not compile, never a kill
  const from = src.indexOf('        static int sSbWrote;'), to = src.indexOf('        // one settle pass (docs/412');
  if (from < 0 || to < from) { console.log('FAIL overlap test: SbRun block not found'); process.exit(1); }
  const f = join(out, `saveoverlap${tag}.cs`), g = join(out, `saveoverlap-pure${tag}.cs`), c = join(out, `saveoverlap-core${tag}.cs`), exe = join(out, `saveoverlap-test${tag}.exe`);
  writeFileSync(f, `using System;\nusing System.Collections.Generic;\nnamespace Ts3Fixes {\npublic static partial class Fixes {\n${acc}\n${src.slice(from, to).replace(/^ {8}static bool SbListLost[^]*?^ {8}\}$/m, '')   // only SgNotWritten calls it, stubbed here (saveguard tests it)
}}\n}\n`);
  writeFileSync(g, src);
  writeFileSync(c, rules);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', '/define:SAVEBARRIER_TEST', '/nowarn:0649,0414,0169', `/out:${exe}`,
      join(import.meta.dirname, 'SaveOverlapTest.cs'), f, g, c, join(SRC, 'CloudedCarryCore.cs'), join(SRC, 'CloudedCore.cs'), join(SRC, 'UnloadDesimCore.cs'), join(SRC, 'CloudedSpawnGateCore.cs'), join(SRC, 'RecloudCore.cs'), join(SRC, 'CloudedIdentityCore.cs')], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);
}
if (!overlap(sb, '')) process.exit(1);
// past the ceiling a save whose newer save stopped is still written once more, and only once
const ceil = once(sb, 'kSbOverMs = 600000', 'kSbOverMs = 0');
if (!overlap(ceil, '-ceil')) { console.log('FAIL no write after the ceiling'); process.exit(1); }
if (!isKilled('no write after the ceiling', () => overlap(once(ceil, 'int extra = 1;', 'int extra = 0;'), '-ceil0'))) process.exit(1);

const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');
const born = rd('CloudedBorn.cs'), rc = rd('CloudedRecloud.cs'), sa = rd('CloudedSaveAll.cs'), csl = rd('CloudedSaveLoad.cs'),
  spi = rd('CloudedSliced.cs'), cx = rd('CloudedCatchUp.cs'), fp = rd('FarSimPark.cs'), ds = rd('DisposeSpread.cs').split('public bool SaveHook_v035')[0] /* the kept v0.3.5 body is not the live hook */;
const all = [born, rc, sa, csl, spi, cx, fp, ds, rd('CloudedPreload.cs'), rd('CloudedSecondMark.cs'), rd('CloudedFrozenPageOut.cs')].join('\n');
const nat = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded.cpp'), 'utf8');
const shape: [string, boolean][] = [
  ['both forwarders run the barrier', /SaveGameHook\([^]{0,700}return SgReplaced\(SbRun\(travel, [^;]*SaveGameOrig\(info, bIsTravelling\)/.test(born) && /SaveTravelHook\(\)\s*\{\s*return SbRun\(true, "travel save", delegate \{ uint r = SaveTravelOrig\(\); SaveNamesLog\("save"\); return r; \}\);/.test(born)],
  ['game side uses the pure order', /r = SaveBarrierCore\.Run\(travel,/.test(sb)],
  ['settle pass: in-flight, page-ins, checks, catch-up', /RcSliceFlushAny\([^]{0,400}SpiFlushAll\([^]{0,400}CslPageInDeferred\([^]{0,80}RecloudSavePageInCount\(\);[^]{0,60}ScPageInAll\(paged\);[^]{0,200}CbSaveFlush\(travel, sSbPassN == 1\);[^]{0,300}CxDrainAll\(/.test(sb)],
  ['snapshot: career ids, clock, save snap, defer list', /static void SbSnapshot[^]{0,100}RhHhSaveIds\(\);[^]{0,300}CbClock\(\);[^]{0,200}CbSaveSnapTake\(\);[^]{0,200}CslStageStep\(kind\);/.test(sb)],
  ['freeze read: CbStep', /if \(n <= 0 \|\| sSaveBarrier\) return;/.test(born)],
  ['freeze read: RcStep', /StepRuns\(sRcJob != null, RcPaused\(\), sSaveBarrier \|\| SaveInProgress\(\)\)/.test(rc)],
  ['freeze read: ScStep', /sRcJob != null \|\| sSaveBarrier \|\| SaveInProgress\(\)\) return;/.test(sa)],
  ['freeze read: SpiStep', /if \(!SpiAny\(\) \|\| sSaveBarrier\) return false;/.test(spi)],
  ['freeze read: catch-up scheduling', /static bool CxSyncNow\(\) \{ return !sCbSaveHooked \|\| sSaveBarrier \|\|/.test(cx)],
  ['freeze read: far parking', /excl != FM\.XNone \|\| sSaveBarrier \|\| SaveInProgress\(\) \? kGf1 : 0;/.test(fp)],
  ['options prefix: freeze only, no clouding calls', ds.includes('SaveFreeze("options");') && !/RecloudSavePageIn|ScPageInAll|CbSaveFlush|CslPageInDeferred/.test(ds) && /finally \{ if \(!SbBusy\(\)\) SaveThaw\(\); \}/.test(ds)],
  ['gate: inner normal save 11, inner travel waits, left in finally', /bool mustWrite = CloudedSaveGuardCore\.Ignored\(travel, kind\) \|\| gone;\s*if \(SbBusy\(\) \|\| SbLent\(\)\)\s*\{\s*if \(mustWrite\) SbWait\(kind, t0, false, asked\); else SbQueue\(kind, asked\);\s*\}\s*if \(SbBusy\(\) && !mustWrite\)[^]{0,600}return 11;[^]{0,1400}int token = SaveGate\.Enter\([^\n]*\n[^]{0,1200}?\n\s*bool done = false;\s*try\s*\{\s*uint r = SbRunRedo\(travel, kind, write, own\); if \(move\) run\.MoveCancel = r != 0;\s*done = true;[^}]*return r;\s*\}\s*finally\s*\{\s*SaveGate\.Leave\(token\);[^}]*if \(travel && !done\) \{ if \(!keepTravel\) sSbTravel = false; if \(!SbBusy\(\)\) SaveThaw\(\); \}\s*\}/.test(sb)],
  ['options save: waits, then refused and told, before any pre-work', /static bool SbOptionsRefused\(bool useSaveName, bool forceSaveAs\)[^]{0,200}if \(!SbBusy\(\) && !SbLent\(\)\) return false;\s*string asked = forceSaveAs \? null : SbTarget\(useSaveName\);[^]{0,200}if \(CloudedSaveGuardCore\.Ignored\(false, kind\)\) \{ SbWait\(kind, System\.Environment\.TickCount, false, asked\); return false; \}\s*SbQueue\(kind, asked\);/.test(sb) && /if \(SbOptionsRefused\(forceUseSaveName, forceSaveAs\)\) return false;\s*try \{ PatchCounters/.test(ds)],
  ['gate: refreshed by every pass and page-in, freed at world quit', /static bool SbPass\([^]{0,90}sSbPassN\+\+; SbAlive\(\);/.test(sb) && /static void SbPagedNote\([^\n]*\n\s*\{\s*SbAlive\(\);/.test(sb) && /static void SbReset\(\) \{[^\n]*SaveGate\.Reset\(\);/.test(sb)],
  // the save guard's refusals are cleared only in CbWorldQuit (load-now fills them before CbWorldLoaded; saveguard counts the calls)
  ['gate reset keeps the save guard refusals', /static void SbReset\(\) \{[^\n]*\}/.test(sb) && !/static void SbReset\(\) \{[^\n]*SgShortReset\(/.test(sb)],
  ['sweep: a dead save left under a dead one does not keep the freeze', /sSbDead = false; SaveGate\.Reset\(\); SaveThaw\(\); sSbSwept\+\+;/.test(sb)],
  ['travel stays frozen until world quit (ScReset -> SbReset)', /static void ScReset\(\) \{ SbReset\(\);/.test(sa)],
  ['retired code gone', !/\bsCbSaving\b|\bsRcSaving\b|CbSaveClock|CslSaveStep|CslBeforeSave|CbSaveSnapAfterFlush/.test(all)],
  ['native nets are assert-and-log', (nat.match(/Log\("save-barrier: native net fired/g) || []).length === 2 && /what == 100 \? \(DWORD\)g_clSbNet/.test(nat)],
  ['per-save log line', /DiagLine\(SaveBarrierCore\.Line\(kind, passes, settled, ms, paged\.Count, net, r\)\)/.test(sb)],
];
// every place a save can wait hands its SaveRun back, and no new per-save state is a plain static
const saveFiles = readdirSync(SRC).filter(f => /^(CloudedSave|ClearNpc|DesimSave|CloudedTravelHold|CloudedCarry).*\.cs$/.test(f) && !f.includes('Core'));
const saveText = saveFiles.map(rd).join('\n');
const waits = saveText.split('\n').filter(l => /Simulator\.Sleep\(|MessageDialog\.Show\(|ButtonDialog\.Show\(/.test(l.split('//')[0]));
// a wait is SaveSleep, or sits in Yield/finally Back (the dialog); no sleeping frame holds a struct of ours (docs/51 I-873-2)
shape.push(['every wait of a save file hands its SaveRun back', waits.length > 0 && waits.every(l => l.includes('try { Simulator.Sleep(ticks); } finally { SaveRun.Back(y); }') || l.includes('try { SimpleMessageDialog.Show(') || l.includes('no save run to yield'))]);
shape.push(['SaveRun hands frames a number, no struct', !/\bstruct\b/.test(rd('CloudedSaveGuardCore.cs').split('class SaveRun')[1].split('public string sCnName;')[0]) && !/using \(SaveRun\./.test(all)]);
// sThEdit: EA's EditWorld runs, set and cleared by its own hook.
// sThOut/Back/Why: the one hold's state, like sThLast and sThOk. Not SaveRun: the trip's hook sets them and the hold reads them in
// another task, where SaveRun.Cur can be another save's: a lost sThOut would skip the parked-urn check.
// sThNow: HomeHook sets it before it reads it, nothing yields in between, ThReset clears it. sThFareNo: only counts up, never reset,
// so a sleeping or loaded Sim frame's number never meets a later trip's fare.
// sSbNoteSeen: per world, not per save; SbReset clears it (the note file is read once in each world).
// sSgMoveRedo: the task whose write is MoveRedo's; sSgRedone: the task whose save had its redo; both read only against the current task.
// sSbRelisted: the task whose unwritten save is listed again, same current-task read; overwritten by a second failing save = told or
// written once more, never less.
const PROCESS_WIDE = 'sThEdit sCnAttempt sCnKill sCnKillAsked sCnAsked sSbTravel sSbWhy sSbPassN sSbIdle sSbIdleAt sSbSwept sSbUpload sSbNoteSeen sSbDead sSbWrote sSgMoveRedo sSgRedone sSbRelisted sSgOff sSgFailIn sSgThrow sSgHalf sSgAskShort sSgAskNoScript sSgAskUrn sSgAskThrew sSgRefused sSgTripTold sSgNoRun sThLast sSgLastTry sThIn sThBusy sThOk sThTask sThHome sThOut sThBack sThWhy sThNow sThFareNo sThHomeHolding sThTrGap sThTrDone sThAsked sThBoarded sThBoardAt sThFall sRpTest sRpTestId sRpTestSkips sRpNoRepair sRpNoCopy sRpOldTold sLsTravel sLsMoving sLsEpoch sLsTest sSgFailed sSgFailedAt'.split(' ');
const statics = [...(saveText + '\n' + rd('LostSim.cs')).matchAll(/^\s*(?:(?:internal|public|private) )?static (?!readonly|const)[^=(\n{]*?\bs(?:Sg|Cn|Sb|Hhb|Rp|Th|Ls)[A-Z][^(\n{]*;/gm)]
  .flatMap(m => [...m[0].replace(/=[^,;]*/g, '').matchAll(/\b(s(?:Sg|Cn|Sb|Hhb|Rp|Th|Ls)[A-Z]\w*)\s*[,;]/g)].map(x => x[1]));
const fresh = statics.filter(n => !PROCESS_WIDE.includes(n));
shape.push(['no new plain static per-save field: ' + fresh.join(' '), statics.length > 0 && fresh.length === 0]);
// the direct-save list (DirectSave.cs, not in the overlap compile): never cleared or skipped over under a running save
const dvOk = (d: string, m: string) => /if \(!SaveGate\.Shared\(\)\) DvClear\(\);   \/\/ a save that overlaps/.test(d) && /if \(direct\) far\.RemoveAll\([^\n]*sDv\.Ids[^\n]*\n\s*if \(direct\) gone\.RemoveAll/.test(m);
const dv = rd('DirectSave.cs'), dm = rd('DesimSave.cs').replace(/\r\n/g, '\n');
shape.push(['a save beside another keeps its direct-save list', dvOk(dv, dm)]);
shape.push(['mutant: unguarded clear at arm time is seen', !dvOk(dv.replace('if (!SaveGate.Shared()) DvClear();   // a save', 'DvClear();   // a save'), dm)]);
shape.push(['mutant: a save that arms nothing skipping armed Sims is seen', !dvOk(dv, dm.replace('if (direct) far.', 'far.'))]);
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log('FAIL shape: ' + n); bad++; }
if (bad) process.exit(1);
console.log(`savebarrier source shape ok (${shape.length} checks)`);

const mutants: [string, string, string][] = [
  ['the save under keeps the other target', 'return sIn.Count == 0 ? null : sIn[sIn.Count - 1].Name;', 'return sIn.Count == 0 ? null : sIn[0].Name;'],
  ['skip settle', 'passes = Settle(pass, out settled);', 'passes = 0; settled = true;'],
  ['snapshot before settle', `                passes = Settle(pass, out settled);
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
for (const [name, from, to] of mutants) if (isKilled(name, () => run(once(sb, from, to), '-mut'))) killed++;
console.log(`savebarrier mutations killed ${killed}/${mutants.length}`);
// each overlap fix taken out, one at a time: [name, which text, from, to]
const plain = (n: string): [string, string, string, string] => {
  const line = lines.find(l => l.includes(` ${n} {`))!;
  return [`${n} is one static for all saves`, 'acc', line, line.slice(0, line.indexOf(' {')) + (n === 'sSbPagedIn' ? ' = new Dictionary<ulong, string>();' : ';')];
};
const over: [string, string, string, string][] = [
  plain('sCnName'), plain('sCnCopy'), plain('sCnGo'), plain('sCnLostNow'), plain('sSbPagedIn'), plain('sSgMove'), plain('sSgT0'),
  plain('sCnGoRes'), plain('sCnWarn'), plain('sSgSaved'), plain('sCarryRedo'),
  ['a move answer is read from the current save', 'core', 'return r.MoveCancel; }', 'return Cur.MoveCancel; }'],
  ['a move is not marked before the hold', 'sb', 'if (move) run.MoveBegin(Simulator.CurrentTask.Value);', ''],
  ['every save is marked as a move', 'sb', 'if (move) run.MoveBegin(', 'run.MoveBegin('],
  ['no native blocks the save', 'sb', ' && CbLive() && sSgName', ' && sSgName'],
  ['an empty name blocks the save', 'sb', ' && sSgName.Length > 0', ''],
  ['a new name blocks the save', 'sb', ' && !CloudedSaveGuardCore.TargetGone', ''],
  ['a written move stays refused', 'sb', 'if (move) run.MoveCancel = r != 0;', ''],
  ['the move answer is read twice', 'core', 'sMoves.Remove(task); ', ''],
  ['TargetGone is one static for all saves', 'core', 'public static bool TargetGone { get { return SaveRun.Cur.TargetGone; } set { SaveRun.Cur.TargetGone = value; } }', 'public static bool TargetGone;'],
  ['MoveCancels is one static for all saves', 'core', 'public static bool MoveCancels { get { return SaveRun.Cur.MoveCancels; } set { SaveRun.Cur.MoveCancels = value; } }', 'public static bool MoveCancels;'],
  ['a yield hands nothing back', 'core', 'sParked.Remove(slot); Cur = r;', 'sParked.Remove(slot);'],
  ['a save makes no SaveRun of its own', 'sb', 'SaveRun run = SaveRun.Cur = new SaveRun();', 'SaveRun run = SaveRun.Cur;'],
  ['a finished save drops the others\' carry marks', 'sb', 'if (!SaveGate.Shared()) CarryReset();', 'CarryReset();'],
  ['a save beside another carries', 'acc', ' && !SaveGate.Shared()', ''],
  ['an unreadable save list reads as no file', 'acc', 'catch (Exception) { return true; }', 'catch (Exception) { return false; }'],
  ['a stale native arm stays', 'sb', 'SgDisarm();   // a save beside this one', '//'],
  ['nobody notices a save on top', 'sb', 'if (SaveGate.Last == token) return true;', 'return true;'],
  ['a gone-over save is written', 'sb', 'return mustWrite;\n', 'return true;\n'],
  ['rollback over the newer save', 'sb', 'if (sSbWrote != wrote) return;', ''],
  ['the options save does not wait', 'sb', 'SbQueue(kind, asked);\n            if (!SbBusy()) return false;', 'if (!SbBusy()) return false;'],
  ['the options refusal is not told', 'sb', 'SbBusyTell(kind, asked, forceSaveAs, false);\n            return true;', 'return true;'],
  ['a save on top clears the running save\'s alarms', 'sb', 'try { if (!SaveGate.Shared()) DvClear(); }', 'try { DvClear(); }'],
  // SbNewName's refusal (the anchor names it: the moveLost line above it has the same tail)
  ['a refused save underneath clears the other save\'s alarms', 'sb', 'SbNewName(kind, noSim); if (saves == SaveRun.Saves && !SaveGate.Shared()) DvClear(); SaveThaw();', 'SbNewName(kind, noSim); if (saves == SaveRun.Saves) DvClear(); SaveThaw();'],
  ['a refused town move underneath clears the other save\'s alarms', 'sb', 'if (moveLost) { if (saves == SaveRun.Saves && !SaveGate.Shared()) DvClear(); SaveThaw();', 'if (moveLost) { if (saves == SaveRun.Saves) DvClear(); SaveThaw();'],
  ['the gate forgets the third save down', 'sb', 'sAt = now; In i = new In();', 'if (sIn.Count > 1) sIn.RemoveAt(0); sAt = now; In i = new In();'],
  ['a request is named late, by SaveName', 'sb', 'name != null ? CloudedSaveGuardCore.File(name) : SbAsked();', 'SbAsked();'],
  ['the owed file name keeps no one form', 'core', 'Bare(save) + ".sims3"', 'save'],
  ['a wait after a newer save owes its name', 'sb', 'SbDestroyed(kind, asked);', 'SbDestroyed(kind, SbAsked());'],
  ['rows of its own over the newer save', 'sb', 'if (!over) SbSnapshot(travel, kind, paged);', 'SbSnapshot(travel, kind, paged);'],
];
over.push(
  ['a free new name is not used', 'sb', 'return !SaveRun.Cur.sSgNewName && SgNewNameFollows(kind);', 'return false;'],
  ['the first save with a lost Sim is refused', 'sb', 'else if (!SbNameFree(kind)) { warn = noSim; copy = go = false; }', ''],
  ['SaveHook is not told who stayed out', 'sb', 'SaveRun.Cur.sSgSimOut = SbWho(names);', ''],
  ['the warning is not marked', 'sb', 'SaveRun.Cur.sSgWarned = true;', ''],
  // SbNewName's (the bare line is first met in SbMoveLost, the next row)
  ['the first save with a lost Sim is refused, no new name asked', 'sb', 'SaveRun.Cur.sSgKeepOld = true;   // SaveHook writes under a new name', ''],
  ['a town move with a lost Sim asks for no new name', 'sb', 'SaveRun.Cur.sSgKeepOld = true;\n            return true;', 'return true;'],
  ['a failed copy is told as made', 'sb', 'return c == 1 ? " A safety', 'return c != 2 ? " A safety'],
  ['no older save is told as a failed copy', 'sb', 'c == 2 ? "" :', 'c == 3 ? "" :'],
  ['a hold with a lost Sim gives a notice', 'sb', 'if (kind != CloudedSaveGuardCore.kHold) DsRefuse(noSim);', 'DsRefuse(noSim);'],
);
let okOver = 0;
for (const [name, where, from, to] of over) {
  if (isKilled(name, () => { const u = { sb, acc: real, core }; u[where as 'sb' | 'acc' | 'core'] = once(u[where as 'sb' | 'acc' | 'core'], from, to); return overlap(u.sb, '-mut', u.acc, u.core); })) okOver++;
}
console.log(`save overlap mutations killed ${okOver}/${over.length}`);
const compaction = readFileSync(join(SRC, 'Compaction.cs'), 'utf8');
// the reload goes through the main menu (CompactMenuStartup), so only the quit is ours to mark; no waiting save may be left before it
if (!/CpSaveWaiting\(\)\) throw [^\n]*\s+sSbOwnLoad = true;\s+try\s+\{[\s\S]{0,300}TransitionToLeaveInWorld\(\);\s+\}\s+finally \{ sSbOwnLoad = false; \}/.test(compaction) || compaction.includes('TransitionToGameStateReloadWorld(')) { console.log('FAIL compaction reloads outside sSbOwnLoad'); process.exit(1); }
// the queued save and EA's quits (DisposeSpread.cs, the real text): a save that throws is told and the next one runs; a quit waits for it
const later = readFileSync(join(SRC, 'DisposeSpread.cs'), 'utf8').replace(/\r\n/g, '\n').replace(/^ *\/\/ mutant:.*\n/gm, '').split('// rule 12-27: a save asked outside a task')[1].split('        public class DisposeSaveHook')[0].replace(/^[^\n]*\n/, '');
// the owed save (CloudedSaveBarrier.cs, the real text): the recheck at the write, and the write once saving is allowed
const sbText = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8').replace(/\r\n/g, '\n').replace(/^ *\/\/ mutant:.*\n/gm, '');
for (const [name, has] of [
  ['a second try is refused again', '|| SaveRun.Cur.sSgNewName || (sSgMoveRedo != 0 && sSgMoveRedo == Simulator.CurrentTask.Value)'],
  ['a move with a lost Sim writes over the old save', 'noSim != null && !go && SbMoveLost(noSim, there)'],
]) if (!sbText.includes(has)) { console.log('FAIL ' + name); process.exit(1); }
const oweWrap = sbText.match(/write = delegate \{ if \(!SbSaveOff\(\)\)[^\n]*\};/)![0];
// the shipped wait loop, on a clock the rows turn
const waitShipped = sbText.match(/(?: {8}const int kSbLentMs[^]*?)? {8}static void SbWait\([^]*?\n {8}\}\n/)![0]
  .replace('void SbWait(', 'void SbWaitShipped(').replace(/SaveSleep\(/g, 'Simulator.Sleep(').replace('Sims3.SimIFace.ResetException', 'ResetException').replace(/System\.Environment\.TickCount/g, 'Clock');
const owed = sbText.slice(sbText.indexOf('        const string kSbOwedNotice'), sbText.indexOf('        // audit F2:'))
  + sbText.match(/ {8}static ulong sSbRelisted;[^\n]*\n/)![0] + sbText.match(/ {8}static void SbBusyTell\([^]*?\n {8}\}\n/)![0]
  + sbText.match(/ {8}static bool SbListLost\([^]*?\n {8}\}\n/)![0]
  + sbText.match(/ {8}static void SbQueue\([^\n]*\n/)![0] + sbText.match(/ {8}static bool SbOptionsRefused\([^]*?\n {8}\}\n/)![0]
  + `static bool live; static int Clock; static bool sSbDead; ${waitShipped} static void SbWait(string kind, int t0, bool queued, string asked) { if (live) { SbWaitShipped(kind, Clock, queued, asked); return; } if (during != null) { Action d = during; during = null; d(); } SbDestroyed(kind, asked); throw new ResetException(); } static Action during; static string sKind = "save"; static string SgSaveKind() { return sKind; }
  static W Wrap(W ea, string kind) { string asked = SbAsked(); W write; ${oweWrap} return write; }`;
// the Save As wait before EA's delete: SaveName is still the current file there, so it owes no name
if (!/SbWait\("save as", System\.Environment\.TickCount, false, null\);/.test(readFileSync(join(SRC, 'CloudedSeparateSave.cs'), 'utf8'))) { console.log('FAIL the Save As wait before the delete owes the current name'); process.exit(1); }
// every claim site and every reader of the owner (docs/1061 section 7)
const strip = (n: string) => readFileSync(join(SRC, n), 'utf8').replace(/\r\n/g, '\n').replace(/^ *\/\/.*\n/gm, '');
const dsAll = strip('DisposeSpread.cs'), sepAll = strip('CloudedSeparateSave.cs'), sbAll = strip('CloudedSaveBarrier.cs');
const sites: [string, string, RegExp][] = [
  ['options save claims before EA, sidecars before the name goes back', dsAll, /back = SbLend\([^\n]*out mine\);\s*saved = SaveOrig\([^]{0,200}SaveThaw\(\)[^]*?FarSaveDone\(saved\)[^]*?StoneSidecarSave\(\)[^]*?finally[^]{0,400}SbGiveBack\([^\n]*back, mine\)/],
  ['worker write claims', dsAll, /bool mine = SbClaim\(\);[^]{0,600}m\.SaveGame\(true,[^]{0,400}SbRelease\(mine\)/],
  ['separate save claims before EA and releases after the retry', sepAll, /back = SbLend\([^\n]*out mine\);[^]*?saved = SaveOrig\(forceUseSaveName, forceSaveAs\)[^]*?saved = SaveOrig\(true, false\)[^]*?finally \{ (?:SgReplacedDone\([^\n]*\); )?SbGiveBack\(/],
  ['separate save temporary names are recorded', sepAll, /SbSet\([^\n]*fresh \+ "\.sims3"\)[^]*?SbSet\([^\n]*name \+ "\.sims3"\)/],
  ['travel and move wait for the owner', sbAll, /if \(SbBusy\(\) \|\| SbLent\(\)\)\s*\{\s*if \(mustWrite\) SbWait/],
  ['reset gives the name back', sbAll, /static void SbReset\(\) \{ SbRestore\(\); sSbGone\.Clear\(\);/],
  ['a late Save As keeps the file it would delete', sepAll, /SbWait\("save as"[^\n]*\n\s*if \(SbLate\(\)\) \{ SbTellLate\(\); return true; \}/],
  ['a late owner is refused at the write', sbAll, /if \(SbLate\(\)\) \{ if \(CloudedSaveGuardCore\.Ignored\(travel, kind\) \|\| kind == CloudedSaveGuardCore\.kHold\) \{ SbTellLate\(kSbNotMade\); \} return 11; \}[^\n]*\n\s*return write\(\);/],
  ['options save puts no name back once late', dsAll, /finally\s*\{\s*SbBack\(Sims3\.UI\.Responder\.Instance\.OptionsModel, back\);/],
];
const badSites = sites.filter(([, text, re]) => !re.test(text));
if (badSites.length) { for (const [what] of badSites) console.log('FAIL claim site: ' + what); process.exit(1); }
// the real name rule, in the stub class below
const fileRule = core.match(/ {8}public static string File\([^\n]*\n/)![0] + core.match(/ {8}public static string Bare\([^]*?\n {8}\}\n/)![0];
function laterRun(code: string, tag: string, owe = owed): boolean | null {   // null: does not compile, never a kill
  const f = join(out, `sblater${tag}.cs`), exe = join(out, `sblater${tag}.exe`);
  writeFileSync(f, `using System; using System.Collections.Generic;
class ResetException : Exception { }
delegate uint W();
namespace Sims3 { namespace UI {
  public interface IOptionsModel { string SaveName { get; set; } bool SaveGame(bool a, bool b, bool c); }
  public static class UIManager { public static object Modal; public static object GetModalWindow() { return Modal; } }
  public static class ScreenGrabController { public static bool InProgress; }
  public class Responder { public static Responder Instance = new Responder(); public IOptionsModel OptionsModel; } } }
struct ObjectGuid { public int N; public ulong Value; public static ObjectGuid InvalidObjectGuid; }
namespace Sims3 { namespace Gameplay { public delegate void Function(); } }
class LoopTask { public Sims3.Gameplay.Function F; public LoopTask(Sims3.Gameplay.Function f) { F = f; } }
static class Simulator {
  public static ObjectGuid CurrentTask = new ObjectGuid { Value = 7 };
  public static List<LoopTask> Q = new List<LoopTask>();
  public static ObjectGuid AddObject(LoopTask t) { Q.Add(t); ObjectGuid g = new ObjectGuid(); g.N = Q.Count; return g; }
  public static LoopTask GetTask(ObjectGuid g) { return g.N > 0 ? (g.N <= Q.Count ? Q[g.N - 1] : null) : g.Value != 0 && g.Value != Dead ? new LoopTask(null) : null; }
  public static ulong Dead;
  public static bool CheckYieldingContext(bool b) { return false; }
  public static Action OnSleep;   // a sleep lets the running save end; after the run the row's own state is back
  static int sSleeps;   // a wait that never ends is a failed row, not a hung exe
  public static void Sleep(uint n) { if (++sSleeps > 100000) throw new InvalidOperationException("waits forever"); Fixes.busy = false; if (OnSleep != null) { Action a = OnSleep; OnSleep = null; a(); } }
  public static void Run() { bool b = Fixes.busy; ObjectGuid was = CurrentTask; if (was.Value == 0) CurrentTask.Value = 7;   /* a queued save always runs in a task */ for (int i = 0; i < Q.Count; i++) if (Q[i] != null) { try { Q[i].F(); } catch (ResetException) { } Q[i] = null; } CurrentTask = was; Fixes.busy = b; }
}
namespace Sims3 { namespace Gameplay { namespace UI { public class OptionsModel { public string SaveName { get; set; } public OptionsModel() { SaveName = "old.sims3"; } } } } }
class LoadSaveFileInfo : IDisposable { public string ID; public void Dispose() { } }
static class LoadSaveManager { public static string ID = "loaded.sims3:World"; public static LoadSaveFileInfo GetCurrentSaveGameInfo() { return ID == null ? null : new LoadSaveFileInfo { ID = ID }; } }
static class CloudedSaveGuardCore { ${fileRule} public static string ReplaceFailedNotice(string n) { return "kept " + n; } public static bool Full; public static bool Ignored(bool travel, string kind) { return kind == "move"; } public const string kBusyNotice = "busy"; public static bool sTold; public static bool Told(string kind) { return sTold; } public static string ForKind(string kind, string s) { return s; } public static bool Taken; public delegate bool SepList(Predicate<string> m); public static string SepNameIn(string from, SepList list) { bool there = false; list(delegate(string n) { there |= n == "new"; return false; }); return Full ? null : there ? "new 2" : "new"; } }
static class SaveGate { public static bool Wait(int now, int since) { return false; } }   // the 30 s ceiling is over
static class TravelUtil { public static bool PlayerMadeTravelRequest; }
static class GameStates {
  public static bool IsTravelling, WorldMoveRequested;
  public static string LoadFileName = "loaded.sims3";
  public static void TransitionToLeaveInWorld() { Fixes.QuitSaveHook.LeaveHook(); }
  public static void TransitionToGameStateQuit() { Fixes.QuitSaveHook.QuitHook(); }
  public static void TransitionToGameStateQuitNoCheck() { Fixes.QuitSaveHook.QuitNowHook(); }
  public static void TransitionToLoadMovingSave() { Fixes.QuitSaveHook.MovingHook(); }
  public static void TransitionToGameStateReloadWorld(string f, Sims3.UI.GameEntry.SaveGameMetadata m, InWorldState.SubState s, bool b) { Fixes.QuitSaveHook.ReloadHook(f, m, s, b); }
}
namespace Sims3 { namespace UI { namespace GameEntry { public class SaveGameMetadata { } } } }
static class InWorldState { public enum SubState { LiveMode } public static void ExplorerExitToLauncher() { Fixes.QuitSaveHook.LauncherHook(); } }
static class Instantiator { public static bool kCloudedSaveQueue = true; }
static class CloudedIc {   // native op 24, the file in memory
  public static string File = "", In = ""; public static bool Bad;
  public static int Carry(int op, uint lo, uint hi) {
    if (Bad) return -1;
    if (lo == 0) { In += (char)hi; if ((char)hi == '\\n') { File += In; In = ""; } return 1; }
    if (lo == 1) return File.Length;   // as native: the whole file
    if (lo == 2) return File[(int)hi];
    File = ""; return 1;
  }
}
static partial class Fixes {
  public static bool busy = true; static bool off; static bool SbBusy() { return busy; }
  static bool SbSaveOff() { return off; }
  static bool refused; static bool SgSaveRefused(Sims3.Gameplay.UI.OptionsModel m) { return refused; }
  static void DiagLine(string s) { }
  static List<string> said = new List<string>(); static string order = "";
  static void ShortcutLog(string s) { }
  static bool noShow; static bool SgShow(string s) { said.Add(s); return !noShow && s != noShowOf; } static string noShowOf;
  static bool CnAny(Predicate<string> m) { return CloudedSaveGuardCore.Taken && m("new"); }
  public class DisposeSaveHook : Sims3.Gameplay.UI.OptionsModel, Sims3.UI.IOptionsModel { public bool Throw, Cancel, Other; public int Fails; public string Wrote, As = ""; public List<string> All = new List<string>(); public Sims3.Gameplay.Function During;
    public bool SaveGame(bool a, bool b, bool c) { return SaveHook(a, b, c); }
    public bool SaveHook(bool a, bool b, bool c) { order += "s"; As += c ? "T" : "F"; if (!a) return true; Wrote = SaveName; All.Add(SaveName); if (During != null) { Sims3.Gameplay.Function d = During; During = null; d(); } if (Cancel) { sSbCancelledBy = Other ? 9UL : Simulator.CurrentTask.Value; return false; } if (Fails == 0) return true; Fails--; if (Throw) throw new InvalidOperationException(); return false; } }
  static ulong sSbCancelledBy; static bool Owed() { return sSbList.Count > 0; }
  ${code.replace('static string sSbReal;', 'public static string sSbReal;')}
  ${owe}
  // exit 1 always says FAIL (most rows only set ok=false); a throw from the code under test is a failed row
  static int Main() { try { if (TestRows() == 0) return 0; } catch (Exception x) { Console.WriteLine("FAIL threw " + x.Message); return 1; } Console.WriteLine("FAIL queued save"); return 1; }
  static int TestRows() {
    var s = new DisposeSaveHook(); bool ok = true;
    Sims3.UI.Responder.Instance.OptionsModel = s;
    Action<string, string> row = delegate(string what, string want) {   // the files written, in order; a row that passes told nothing lost
      for (int i = 0; i < 3; i++) { SbOweStep(); Simulator.Run(); }
      string got = string.Join(",", s.All.ToArray()); bool pass = got == want && s.SaveName == "mine.sims3" && !said.Contains(kSbLaterLost);
      if (!pass) { ok = false; Console.WriteLine("FAIL row " + what + ": wrote " + got + " want " + want + " SaveName=" + s.SaveName); }
      s.All.Clear(); said.Clear(); order = ""; Simulator.Q.Clear(); busy = false; };
    s.SaveName = "mine.sims3"; busy = false; GameStates.IsTravelling = true;
    SbDestroyed("save", "a.sims3"); SbDestroyed("save", "b.sims3"); GameStates.IsTravelling = false;
    row("two owed saves", "a.sims3,b.sims3");
    GameStates.IsTravelling = true; SbDestroyed("save", "a.sims3"); GameStates.IsTravelling = false;
    s.During = delegate { ObjectGuid w = Simulator.CurrentTask; Simulator.CurrentTask = new ObjectGuid(); busy = true; SbLater(s, false, true, false); busy = false; Simulator.CurrentTask = w; };
    row("asked while a temporary name is in SaveName", "a.sims3,mine.sims3");
    Action<string> trip = delegate(string n) { GameStates.IsTravelling = true; SbDestroyed("save", n); GameStates.IsTravelling = false; };
    trip("a.sims3"); s.During = delegate { ObjectGuid w = Simulator.CurrentTask; Simulator.CurrentTask = new ObjectGuid(); SbLater(s, false, true, false); Simulator.CurrentTask = w; }; row("asked before the worker's save is at the gate", "a.sims3,mine.sims3");
    trip("a.sims3"); trip("b.sims3"); trip("A.sims3"); row("one file owed twice", "b.sims3,A.sims3");
    trip("a.sims3"); s.Fails = 1; s.During = delegate { trip("a.sims3"); }; row("owed again while it is written", "a.sims3,a.sims3");
    foreach (string id in new string[] { "loaded", "loaded.sims3", "loaded.sims3:World" }) { LoadSaveManager.ID = id; busy = true; SbLater(s, false, false, false); busy = false; row("the loaded save, ID " + id, "loaded.sims3"); }
    LoadSaveManager.ID = null; busy = true; SbLater(s, false, false, false); busy = false; row("no loaded save", "mine.sims3"); LoadSaveManager.ID = "loaded.sims3:World";
    busy = true; SbLater(s, false, true, false); SbLater(s, false, false, false); trip("c.sims3"); busy = false; row("three at once", "mine.sims3,loaded.sims3,c.sims3");
    s.As = ""; busy = true; SbLater(s, false, true, false); SbLater(s, false, false, true); ok &= sSbList.Count == 2 && Simulator.Q.Count == 1; Simulator.Run(); ok &= s.As == "FT"; s.As = ""; busy = false; row("a save, then Save As", "mine.sims3,mine.sims3");
    // the player changes the name while the worker waits: the running save's rename stays, ours is written under its own
    busy = true; SbLater(s, false, true, false); Simulator.OnSleep = delegate { s.SaveName = "new.sims3"; }; Simulator.Run(); ok &= s.Wrote == "mine.sims3" && s.SaveName == "new.sims3"; s.SaveName = "mine.sims3"; s.All.Clear(); busy = false;
    // asked again while the worker waits: written once
    busy = true; SbLater(s, false, true, false); Simulator.OnSleep = delegate { busy = true; SbLater(s, false, true, false); busy = false; }; Simulator.Run(); busy = false; row("asked again while the worker waits", "mine.sims3");
    // a trip destroys the worker: the named ones are written later, the unnamed one is told and opens no dialog
    busy = true; SbLater(s, false, true, false); SbLater(s, false, false, true); Simulator.OnSleep = delegate { throw new ResetException(); }; Simulator.Run(); busy = false; ok &= s.All.Count == 0;
    SbOweStep(); ok &= said.Count == 1 && said[0] == kSbLaterLost; said.Clear(); row("the worker is destroyed", "mine.sims3");
    // no file known: told, never written
    SbOwe("save", null); ok &= !Owed() && sSbLost; SbOweStep(); ok &= said.Count == 1 && said[0] == kSbLaterLost; said.Clear(); row("no file known", "");
    // an owed save is not tried while saving is off, a queued one next to it is
    trip("a.sims3"); off = true; busy = true; SbLater(s, false, true, false); Simulator.Run(); busy = false; ok &= s.Wrote == "mine.sims3" && s.All.Count == 1 && sSbList.Count == 1; off = false; row("owed next to a queued one", "mine.sims3,a.sims3");
    // allowed again before the worker gets there: a window opened since does not hold it back
    trip("a.sims3"); SbOweStep(); refused = true; Simulator.Run(); refused = false; ok &= s.All.Count == 1; row("allowed, then a window opens", "a.sims3");
    // one worker, also when the step comes while it is between two saves
    trip("a.sims3"); SbOweStep(); SbOweStep(); ok &= Simulator.Q.Count == 1; row("one worker", "a.sims3");
    // every save left at a world quit or a quit is noted, the unnamed one too
    busy = true; trip("a.sims3"); trip("b.sims3"); CloudedIc.File = ""; GameStates.TransitionToGameStateQuit(); ok &= CloudedIc.File == "a.sims3\\nb.sims3\\n" && !Owed() && order == "Q"; said.Clear(); order = ""; Simulator.Q.Clear();
    CloudedIc.File = ""; SbLater(s, false, true, false); SbLater(s, false, false, true); SbOweDrop(); ok &= CloudedIc.File == "mine.sims3\\n\\n" && !Owed(); Simulator.Q.Clear();
    sSbNoteSeen = false; SbOweStep(); ok &= said.Count == 1 && said[0].Contains("\\"mine\\", a new game."); said.Clear();
    // the ceiling gave the running save up: when it ends after all, its worker writes nothing more and makes no second quit; the rest is told by the quit
    CloudedIc.File = ""; SbLater(s, false, true, false); SbLater(s, false, false, false); s.During = delegate { GameStates.TransitionToGameStateQuit(); SbHeldStep(sSbHeldAt + kSbHeldMs); };
    Simulator.Run(); ok &= order == "sQ" && s.All.Count == 1 && CloudedIc.File == "mine.sims3\\nloaded.sims3\\n"; s.All.Clear(); said.Clear(); Simulator.Q.Clear();
    CloudedIc.File = ""; SbLater(s, false, true, false); SbLater(s, false, false, false); GameStates.TransitionToGameStateQuit(); order = ""; Simulator.OnSleep = delegate { SbHeldStep(sSbHeldAt + kSbHeldMs); };
    Simulator.Run(); ok &= order == "Q" && s.All.Count == 0 && CloudedIc.File == "mine.sims3\\nloaded.sims3\\n"; said.Clear(); Simulator.Q.Clear(); order = ""; CloudedIc.File = "";
    // the ceiling tells the save being written, not an owed one before it in the list
    trip("a.sims3"); off = busy = true; SbLater(s, false, true, false); s.During = delegate { GameStates.TransitionToGameStateQuit(); SbHeldStep(sSbHeldAt + kSbHeldMs); };
    Simulator.Q.RemoveRange(1, Simulator.Q.Count - 1); Simulator.Q[0].F(); ok &= CloudedIc.File == "mine.sims3\\n" && sSbList.Count == 1 && sSbList[0].Name == "a.sims3"; off = busy = false;
    sSbList.Clear(); s.All.Clear(); said.Clear(); Simulator.Q.Clear(); order = ""; CloudedIc.File = "";
    // owed again with a quit held: written under its own name, no second name
    trip("a.sims3"); SbOweStep(); s.Fails = 1; s.During = delegate { trip("a.sims3"); GameStates.TransitionToGameStateQuit(); }; Simulator.Run(); ok &= order == "ssQ" && s.SaveName == "mine.sims3"; row("owed again, a quit held", "a.sims3,a.sims3");
    // a new name is picked at the write; a failed queued save is retried once with no quit held; a late task is listed once
    s.SaveName = "mine.sims3"; busy = true; s.All.Clear(); SbQueueLater("a.sims3", false, true); Simulator.Run(); ok &= string.Join(",", s.All.ToArray()) == "new.sims3"; s.All.Clear(); Simulator.Q.Clear(); said.Clear();
    s.SaveName = "mine.sims3"; busy = true; s.Fails = 1; SbQueueLater("a.sims3", false, false); Simulator.Run(); ok &= string.Join(",", s.All.ToArray()) == "a.sims3,new.sims3" && !said.Contains(kSbLaterLost) && !Owed(); s.All.Clear(); Simulator.Q.Clear(); said.Clear();
    s.SaveName = "mine.sims3"; busy = true; s.Fails = 1; CloudedSaveGuardCore.sTold = true; s.During = delegate { SbBusyTell("save", "a.sims3", false, true); }; SbQueueLater("a.sims3", false, false); Simulator.Run(); CloudedSaveGuardCore.sTold = false; ok &= string.Join(",", s.All.ToArray()) == "a.sims3,new.sims3"; s.All.Clear(); Simulator.Q.Clear(); said.Clear();
    // the "Saving..." window of the save before is still open (EA refuses under it): the queued save waits for it, one write under its own name
    s.SaveName = "mine.sims3"; busy = false; Sims3.UI.UIManager.Modal = s; Simulator.OnSleep = delegate { Sims3.UI.UIManager.Modal = null; }; s.During = delegate { ok &= Sims3.UI.UIManager.Modal == null; };
    SbQueueLater("a.sims3", false, false); Simulator.Run(); ok &= string.Join(",", s.All.ToArray()) == "a.sims3" && !Owed(); Sims3.UI.UIManager.Modal = null; Simulator.OnSleep = null; s.All.Clear(); Simulator.Q.Clear(); said.Clear();
    // the worker's claim is dropped under its write (a waiter's ceiling) and the late write lists the game again under a new name: SbWork
    // tries it no second time, the listed one is written once
    s.SaveName = "mine.sims3"; busy = true; s.Fails = 1; s.During = delegate { SbDrop(); SbTellLate(); }; SbQueueLater("a.sims3", false, false); Simulator.Run();
    ok &= string.Join(",", s.All.ToArray()) == "a.sims3,new.sims3" && said.FindAll(x => x.StartsWith("Your save did not work")).Count == 1 && !said.Contains(kSbLaterLost) && !Owed();
    s.All.Clear(); Simulator.Q.Clear(); said.Clear(); sSbToldLate = sSbRelisted = 0; s.SaveName = "mine.sims3";
    s.SaveName = "mine.sims3"; busy = true; sSbToldLate = sSbRelisted = 0; SbTellLate(); SbTellLate(); ok &= said.Count == 1 && sSbList.Count == 1 && sSbList[0].NewName; sSbList.Clear(); Simulator.Q.Clear(); said.Clear(); sSbToldLate = sSbRelisted = 0; busy = false; s.SaveName = "mine.sims3";
    // a direct save not written: listed once as owed with a new name, one notice, a late retry adds none; the worker's own write is not listed
    Simulator.CurrentTask.Value = 7; sSbRelisted = 0; ok &= SbListLost() && SbListLost() && said.Count == 1 && sSbList.Count == 1 && sSbList[0].Owed && sSbList[0].NewName; SbTellLate(); ok &= said.Count == 1 && sSbList.Count == 1; sSbList.Clear(); said.Clear();
    Instantiator.kCloudedSaveQueue = false; sSbRelisted = 0; ok &= !SbListLost() && sSbRelisted == 7; SbTellLate(); ok &= said.Count == 0 && sSbList.Count == 0; Instantiator.kCloudedSaveQueue = true; sSbToldLate = sSbRelisted = 0;
    CloudedSaveGuardCore.Taken = true; said.Clear(); SbReq re = new SbReq(); re.Name = "mine.sims3"; ok &= SbRetry(re) && said.Count == 1 && said[0].Contains("\\"new 2\\""); CloudedSaveGuardCore.Taken = false; said.Clear(); sSbToldLate = sSbRelisted = 0;
    Simulator.CurrentTask.Value = 7; SbAdd(SbAsked(), false, false); said.Clear(); sSbRelisted = 0; ok &= SbListLost() && sSbList.Count == 1 && said.Count == 1 && said[0] == "Not saved yet. It is saved as soon as that is possible."; sSbList.Clear(); said.Clear(); sSbRelisted = 0; Simulator.Q.Clear();
    ulong worker = sSbTask.Value; sSbTask.Value = 7; sSbRelisted = 0; ok &= SbListLost() && said.Count == 0 && sSbList.Count == 0; sSbTask.Value = worker; sSbToldLate = sSbRelisted = 0; Simulator.CurrentTask.Value = 0; Simulator.Q.Clear();
    if (!ok) Console.WriteLine("FAIL a list row");  busy = true;
    Sims3.Gameplay.Function[] quits = { GameStates.TransitionToLeaveInWorld, GameStates.TransitionToGameStateQuit, GameStates.TransitionToGameStateQuitNoCheck, InWorldState.ExplorerExitToLauncher, GameStates.TransitionToLoadMovingSave,
      delegate { GameStates.TransitionToGameStateReloadWorld("a", null, InWorldState.SubState.LiveMode, true); } };
    foreach (var quit in quits) {
      order = ""; quit(); ok &= order.Length == 1;                              // nothing queued: EA's at once
      order = ""; ok &= SbLater(s, false, false, false); quit(); quit();
      ok &= order == "";                                                        // held: the hook returns, neither saves nor quits
      ok &= said.Count == 1 && said[0].Contains("still saving"); said.Clear();   // the held quit is told once
      Simulator.Run(); ok &= order == "s" + "LQNXMR"[Array.IndexOf(quits, quit)] && said.Count == 0;   // written, then quit once
      order = ""; SbLater(s, false, false, false); sSbOwnLoad = true; quit(); sSbOwnLoad = false; ok &= order.Length == 1; Simulator.Run();   // compaction's own load is not held
    }
    System.Action<int, bool> go = delegate(int fails, bool quit) { said.Clear(); order = ""; s.Fails = fails; s.SaveName = "old.sims3"; SbLater(s, false, false, false); if (quit) GameStates.TransitionToGameStateQuit(); ok &= said.Count == (quit ? 1 : 0); said.Clear(); Simulator.Run(); };
    go(1, false); ok &= order == "ss" && said.Count == 1 && said[0].Contains("new") && s.SaveName == "new.sims3";   // no quit held: the same second try
    go(1, true); ok &= order == "ssQ" && said.Count == 1 && said[0].Contains("new") && s.SaveName == "new.sims3";   // second try under a new name, then the quit
    s.Throw = true; go(1, true); ok &= order == "ssQ";
    go(9, true); ok &= order == "ss" && said.Count == 1 && s.SaveName == "old.sims3";   // both fail: told, stays in the game
    s.Throw = false; go(9, true); ok &= order == "ss" && said.Count == 1;
    order = ""; GameStates.TransitionToGameStateQuit(); ok &= order == "Q";   // the next quit goes straight through
    CloudedSaveGuardCore.Full = true; go(1, true); ok &= order == "s" && said.Count == 1; CloudedSaveGuardCore.Full = false;
    s.Cancel = s.Other = true; go(0, true); ok &= order == "ss" && said.Count == 1; s.Other = false;   // another task's cancel is not ours
    go(0, true); ok &= order == "sQ" && said.Count == 0; s.Cancel = false;   // a cancelled name dialog is no failure
    go(9, true); ok &= order == "ss";   // and the cancel does not stick
    order = ""; s.Fails = 0; SbLater(s, false, false, false); Simulator.Run(); ok &= order == "s";   // no quit left over
    Instantiator.kCloudedSaveQueue = false; said.Clear(); order = ""; ok &= !SbLater(s, false, false, false); GameStates.TransitionToGameStateQuit(); ok &= order == "Q" && said.Count == 0;   // switch off: EA's
    Instantiator.kCloudedSaveQueue = true; s.Cancel = false; s.Fails = 0;
    s.SaveName = "mine.sims3"; SbLater(s, false, true, false); s.SaveName = "other.sims3"; Simulator.Run(); ok &= s.Wrote == "mine.sims3" && s.SaveName == "other.sims3";   // the running save changed the name
    s.SaveName = "mine.sims3"; SbLater(s, false, false, true); s.SaveName = "other.sims3"; Simulator.Run(); ok &= s.Wrote == "other.sims3";   // Save As asks for the name itself
    // saving turned off during our wait: nothing written, owed, written under the asked name once allowed
    Sims3.UI.Responder.Instance.OptionsModel = s; busy = false; said.Clear(); order = ""; s.SaveName = "mine.sims3";
    off = true; ok &= Wrap(delegate { order += "w"; return 0u; }, "save")() == 11 && order == "" && Owed() && said.Count == 1;
    s.SaveName = "old.sims3"; SbOweStep(); Simulator.Run(); ok &= order == "" && Owed();
    off = false; busy = true; SbOweStep(); ok &= Owed(); busy = false;
    SbOweStep(); Simulator.Run(); ok &= order == "s" && s.Wrote == "mine.sims3" && s.SaveName == "old.sims3" && !Owed() && said.Count == 1;
    s.Fails = 1; SbAdd("asked.sims3", false, true); SbOweStep(); Simulator.Run(); ok &= said.Count == 2;   // a failed retry is told
    order = ""; ok &= Wrap(delegate { order += "w"; return 0u; }, "save")() == 0 && order == "w" && !Owed();
    // a trip destroys a waiting save: owed under the asked name; no trip, a town move or an unnamed Save As: not written
    said.Clear(); order = ""; SbDestroyed("save", "asked.sims3"); ok &= !Owed();
    GameStates.IsTravelling = true; SbDestroyed("move", "m.sims3"); ok &= !Owed();
    SbDestroyed("save", null); ok &= !Owed() && sSbLost; sSbLost = false;
    SbDestroyed("save", "asked.sims3"); ok &= Owed(); SbOweDrop(); ok &= Owed(); SbOweStep(); Simulator.Run(); ok &= order == "";   // the trip's own world quit keeps it
    GameStates.IsTravelling = false; refused = true; SbOweStep(); Simulator.Run(); ok &= order == "" && Owed(); refused = false;
    SbOweStep(); Simulator.Run(); ok &= order == "s" && s.Wrote == "asked.sims3";
    SbAdd("asked.sims3", false, true); sSbOwnLoad = true; SbOweDrop(); ok &= Owed(); sSbOwnLoad = false;
    said.Clear(); CloudedIc.File = ""; sSbNoteSeen = false; SbOweDrop(); ok &= !Owed() && said.Count == 0 && !sSbLost && CloudedIc.File == "asked.sims3\\n";
    SbOweStep(); ok &= said.Count == 0;   // the closing world does not take its own note
    sSbNoteSeen = false; SbOweStep(); ok &= said.Count == 1 && said[0].Contains("\\"asked\\"") && CloudedIc.File == "";   // told in the next world
    sSbNoteSeen = false; SbOweStep(); ok &= said.Count == 1;   // once
    said.Clear(); CloudedIc.File = "Town A.sims3\\nTown B.sims3\\nTown A.sims3\\n"; sSbNoteSeen = false; SbOweStep();   // two warnings, another town's
    ok &= said.Count == 1 && said[0].Contains("\\"Town A\\", \\"Town B\\".");
    said.Clear(); CloudedIc.File = "*Old\\n"; sSbNoteSeen = false; SbOweStep(); ok &= said.Count == 1 && said[0] == "kept Old" && CloudedIc.File == "";   // interrupted Save As
    said.Clear(); CloudedIc.File = "*Old\\n*New\\n/Old\\n"; sSbNoteSeen = false; SbOweStep(); ok &= said.Count == 1 && said[0] == "kept New";   // written ones are not told
    said.Clear(); CloudedIc.Bad = true; sSbNoteSeen = false; SbOweStep(); ok &= said.Count == 0;   // unreadable: nothing
    SbAdd("asked.sims3", false, true); SbOweDrop(); ok &= sSbLost; CloudedIc.Bad = false; sSbLost = false;   // not written: told from memory
    // the held quit: waits for a running save, goes with a warning at the ceiling or when the save's task is gone
    busy = true;
    order = ""; SbLater(s, false, false, false); GameStates.TransitionToGameStateQuit(); said.Clear();
    SbHeldStep(sSbHeldAt + kSbHeldMs - 1); ok &= sSbThen != null && said.Count == 0;
    SbHeldStep(sSbHeldAt + kSbHeldMs); ok &= sSbThen == null && said.Count == 1; Simulator.Q[Simulator.Q.Count - 1].F(); ok &= order == "Q"; Simulator.Q.Clear(); sSbTask = ObjectGuid.InvalidObjectGuid;
    order = ""; SbLater(s, false, false, false); GameStates.TransitionToGameStateQuit(); Simulator.Q[0] = null; said.Clear();
    CloudedIc.File = ""; s.SaveName = "mine.sims3"; SbHeldStep(sSbHeldAt); ok &= sSbThen == null && said.Count == 1 && CloudedIc.File.EndsWith(".sims3\\n"); Simulator.Run(); ok &= order == "Q"; Simulator.Q.Clear();
    // a trip destroys a Save As still waiting in the options menu: it has no name yet, so the current one is not owed
    GameStates.IsTravelling = true; sSbLost = false; sSbList.Clear(); busy = true;
    try { SbOptionsRefused(true, true); ok = false; } catch (ResetException) { }
    ok &= !Owed() && sSbLost; sSbLost = false;
    // two waiters: a menu save queues while the Save As waits, then the trip: the Save As still owes no name
    during = delegate { try { SbQueue("save", SbAsked()); } catch (ResetException) { } sSbLost = false; sSbList.Clear(); };
    try { SbOptionsRefused(true, true); ok = false; } catch (ResetException) { }
    ok &= !Owed() && sSbLost; sSbLost = false;
    try { SbOptionsRefused(true, false); ok = false; } catch (ResetException) { }
    ok &= Owed() && !sSbLost; GameStates.IsTravelling = busy = false;
    // a quit while the owed save is about to run is held until it is written
    sSbList.Clear(); SbAdd("asked.sims3", false, true); s.Fails = 0; order = ""; SbOweStep(); GameStates.TransitionToGameStateQuit(); ok &= order == ""; Simulator.Run(); ok &= order == "sQ"; Simulator.Q.Clear();
    // a dead owed task is not the next request's save; a waiting Save As at the ceiling is noted with no name
    sSbTask = Simulator.AddObject(new LoopTask(null)); Simulator.Q[0] = null; busy = true;
    CloudedIc.File = ""; s.SaveName = "mine.sims3"; SbLater(s, false, false, true); ok &= sSbTask.N == 2;
    GameStates.TransitionToGameStateQuit(); SbHeldStep(sSbHeldAt + kSbHeldMs); ok &= CloudedIc.File == "\\n"; busy = false; Simulator.Q.Clear(); sSbTask = ObjectGuid.InvalidObjectGuid;
    // Show returned null: the note stays, is asked again only after the wait, in the same world, and is told once
    said.Clear(); noShow = true; CloudedIc.File = "Town.sims3\\n"; sSbNoteSeen = false; SbOweStep(); SbOweStep(); ok &= said.Count == 1 && CloudedIc.File == "Town.sims3\\n";
    noShow = false; SbOweStep(); ok &= said.Count == 1 && CloudedIc.File != "";
    sSgFailedAt -= kSgRetryMs; SbOweStep(); ok &= said.Count == 2 && CloudedIc.File == "";
    SbOweStep(); ok &= said.Count == 2;
    // a replace notice that cannot be shown keeps the file; what was shown is not repeated
    said.Clear(); noShowOf = "kept Old"; CloudedIc.File = "Town.sims3\\n*Old\\n"; sSbNoteSeen = false; SbOweStep(); ok &= said.Count == 2 && CloudedIc.File != "";
    noShowOf = null; sSgFailedAt -= kSgRetryMs; SbOweStep(); ok &= said.Count == 3 && said[2] == "kept Old" && CloudedIc.File == "";
    // any other notice not shown waits, once, and is shown once
    said.Clear(); noShow = true; ok &= !SgNotice("x") && !SgNotice("x"); noShow = false; SbOweStep(); ok &= said.Count == 2;
    sSgFailedAt -= kSgRetryMs; SbOweStep(); SbOweStep(); ok &= said.Count == 3 && said[2] == "x" && sSgUnshown.Count == 0;
    // a world quit or load drops queued words, our own reload keeps them
    noShow = true; SgNotice("y"); SgNotice(kSbLaterLost); sSbOwnLoad = true; SbOweDrop(); sSbOwnLoad = false; ok &= sSgUnshown.Count == 2;
    SbOweDrop(); ok &= sSgUnshown.Count == 1 && sSgUnshown[0] == kSbLaterLost; sSgUnshown.Clear(); noShow = false; sSgFailed = false;
    // the lost-save words too
    said.Clear(); noShow = true; sSbLost = true; SbOweStep(); noShow = false; sSgFailedAt -= kSgRetryMs; SbOweStep(); SbOweStep(); ok &= said.Count == 2 && said[1] == kSbLaterLost && !sSbLost;
    // a long note (review 1229: native loads the whole file): every name is told, then the file is dropped
    said.Clear(); CloudedIc.File = ""; for (int i = 0; i < 100; i++) CloudedIc.File += i + " Long town.sims3\\n";
    sSbNoteSeen = false; SbOweStep();
    ok &= said.Count == 1 && CloudedIc.File == "" && said[0].Contains("\\"0 Long town\\"") && said[0].Contains("\\"99 Long town\\"") && said[0].Split('"').Length == 201;
    live = true; CloudedIc.File = ""; said.Clear(); busy = false; off = false;
    // the worker has lent SaveName and is not at the gate yet
    Simulator.CurrentTask = new ObjectGuid { Value = 7 };   // an earlier row leaves no task
    ObjectGuid me = Simulator.CurrentTask, other = new ObjectGuid { Value = 8 };
    Action<bool, string> need = delegate(bool good, string what) { if (!good) { ok = false; Console.WriteLine("FAIL row " + what + ": SaveName=" + s.SaveName + " wrote=" + s.Wrote); } };
    bool sy, u, mine, mineA; string back, backA;
    // another task has its own name in SaveName and is not at the gate yet
    s.SaveName = "mine.sims3"; Simulator.CurrentTask = other; bool mineB = SbClaim(); SbSet(s, "temp.sims3"); Simulator.CurrentTask = me;
    Simulator.OnSleep = delegate { Simulator.CurrentTask = other; s.SaveName = "mine.sims3"; SbRelease(mineB); Simulator.CurrentTask = me; }; SbOptionsRefused(true, false);
    need(s.SaveName == "mine.sims3" && !SbLent(), "in-task save during a lent name");
    // two saves inside EA's sleep: A keeps its name, so it changes nothing, and still owns SaveName until it has written
    sy = false; u = true; backA = SbLend(s, "mine.sims3", ref sy, ref u, out mineA);
    Simulator.CurrentTask = other; need(mineA && backA == null && SbLent(), "an unchanged name is claimed");
    s.All.Clear(); busy = false; need(SbLater(s, false, false, false), "a request during the claim is listed");
    Simulator.OnSleep = delegate { ObjectGuid w = Simulator.CurrentTask; Simulator.CurrentTask = me; need(s.SaveName == "mine.sims3" && s.All.Count == 0, "the worker waits for the owner"); SbGiveBack(s, backA, mineA); Simulator.CurrentTask = w; };
    Simulator.Run(); need(s.Wrote == "loaded.sims3" && s.SaveName == "mine.sims3" && !SbLent(), "the listed save follows the owner"); Simulator.Q.Clear(); s.All.Clear();
    // a nested call by the owner passes and does not free it
    Simulator.CurrentTask = me; mineA = SbClaim(); need(mineA && !SbClaim(), "nested claim"); SbRelease(false); Simulator.CurrentTask = other; need(SbLent(), "a nested release frees nothing");
    // the owner is destroyed and its finally never runs
    Simulator.CurrentTask = me; SbSet(s, "fresh.sims3"); Simulator.CurrentTask = other; Simulator.Dead = me.Value;
    need(!SbLent() && s.SaveName == "mine.sims3", "dead owner"); Simulator.Dead = 0;
    // GetTask null for the running task: liveness is unknown, so no owner is ever treated as dead
    sSbProbed = false; Simulator.Dead = me.Value; Simulator.CurrentTask = me; mineA = SbClaim(); SbSet(s, "fresh.sims3"); Simulator.CurrentTask = other;
    need(SbLent() && s.SaveName == "fresh.sims3", "blind GetTask: the owner is kept"); Simulator.Dead = 0; SbRestore(); sSbProbed = sSbBlind = false;
    // quit or load during a claim
    mineA = SbClaim(); SbSet(s, "fresh.sims3"); SbRestore(); need(s.SaveName == "mine.sims3" && !sSbHeld, "reset during a claim");
    // outside a task nothing can wait: the call gets its own name, the stopped owner gets its name back
    Simulator.CurrentTask = me; mineA = SbClaim(); SbSet(s, "fresh.sims3"); Simulator.CurrentTask = new ObjectGuid();
    Simulator.OnSleep = delegate { throw new InvalidOperationException(); }; sy = true; u = false; back = SbLend(s, "asked.sims3", ref sy, ref u, out mine);
    need(!mine && u && s.SaveName == "asked.sims3", "outside a task: its own name"); SbGiveBack(s, back, mine);
    need(s.SaveName == "fresh.sims3" && sSbHeld, "outside a task: the owner's name is back"); Simulator.CurrentTask = me; SbRestore(); Simulator.OnSleep = null;
    // a town move behind another owner, the gate busy past its ceiling: it waits for the owner and never touches its SaveName
    sKind = "move"; s.SaveName = "mine.sims3"; Simulator.CurrentTask = other; mineB = SbClaim(); SbSet(s, "temp.sims3"); Simulator.CurrentTask = me; busy = true; s.All.Clear();
    Simulator.OnSleep = delegate { busy = true; need(s.SaveName == "temp.sims3", "move: the owner's name is untouched while it waits"); Simulator.CurrentTask = other; s.SaveName = "mine.sims3"; SbRelease(mineB); Simulator.CurrentTask = me; };
    sy = true; u = false; back = SbLend(s, "mine.sims3", ref sy, ref u, out mine); need(mine && back == null && s.SaveName == "mine.sims3", "move behind an owner: its own name"); s.SaveHook(sy, u, false); SbGiveBack(s, back, mine);
    need(s.Wrote == "mine.sims3" && s.SaveName == "mine.sims3" && !sSbHeld, "move behind an owner: written and given back");
    // the wait cannot go on inside a task: the claim fails and SaveName stays the owner's
    Simulator.CurrentTask = other; mineB = SbClaim(); SbSet(s, "temp.sims3"); Simulator.CurrentTask = me; busy = true;
    Simulator.OnSleep = delegate { busy = true; throw new InvalidOperationException(); };
    sy = true; u = false; back = SbLend(s, "asked.sims3", ref sy, ref u, out mine); need(!mine && back == null && s.SaveName == "temp.sims3", "in a task no name is written under a live owner"); SbGiveBack(s, back, mine);
    Simulator.OnSleep = null; SbRestore(); sKind = "save"; busy = false;
    // a queued save: an owner that stamps the gate is waited out past 10 minutes, one that stops has its claim dropped 10 minutes later
    Simulator.CurrentTask = other; bool mineQ = SbClaim(); SbSet(s, "temp.sims3"); Simulator.CurrentTask = me; busy = true; int q = 0; Action turn = null;
    turn = delegate { Clock += 1000; busy = ++q < 900; if (q > 3000) throw new InvalidOperationException(); Simulator.OnSleep = turn; };
    Simulator.OnSleep = turn; SbQueue("save", "asked.sims3"); Simulator.OnSleep = null;
    need(q >= 1498 && q <= 1501 && !sSbHeld && s.SaveName != "temp.sims3", "queued save: ceiling after the last progress, turns=" + q);
    sSbGone.Clear(); s.SaveName = "mine.sims3"; busy = false;
    // an owner that hangs for ever inside its write: the move save gets the name back after 10 minutes of real time
    Simulator.CurrentTask = other; bool syB = false, uB = false; string hung = SbLend(s, "temp.sims3", ref syB, ref uB, out mineB);
    Simulator.CurrentTask = me; sKind = "move"; int naps = 0; Action nap = null;
    nap = delegate { Clock += naps == 0 ? 3600000 : 1000; if (++naps > 1000) throw new InvalidOperationException(); Simulator.OnSleep = nap; };
    Clock = int.MaxValue - 100000; Simulator.OnSleep = nap; sy = false; u = false; back = SbLend(s, "asked.sims3", ref sy, ref u, out mine); Simulator.OnSleep = null; s.SaveHook(sy, u, false);
    need(naps == 600 && mine && s.Wrote == "mine.sims3", "hung owner: the move save goes on under the player's name, naps=" + naps);
    // the owner wakes: the save that went on keeps its claim and its name, then and after it gave back
    s.SaveName = "newer.sims3"; Simulator.CurrentTask = other; int turns = 0, broken = sSbBroken; nap = delegate { Clock += 1000; if (++turns > 700) throw new InvalidOperationException(); Simulator.OnSleep = nap; }; Simulator.OnSleep = nap; bool syN = false, uN = false; bool mineN; string backN = SbLend(s, "nested.sims3", ref syN, ref uN, out mineN); Simulator.OnSleep = null;
    need(turns == 701 && sSbHeld && sSbBroken == broken, "a late task drops no newer claim, turns=" + turns);
    need(SbLate() && !mineN && backN == null && s.SaveName == "newer.sims3", "late nested owner claims and renames nothing"); SbGiveBack(s, backN, mineN); need(SbLate(), "a nested release keeps the late mark");
    SbBack(s, hung); need(s.SaveName == "newer.sims3", "late outer owner puts no name back");
    Simulator.CurrentTask = other; SbGiveBack(s, hung, mineB); need(sSbHeld && s.SaveName == "newer.sims3", "late owner under the save that went on");
    Simulator.CurrentTask = me; SbGiveBack(s, back, mine); s.SaveName = "newer.sims3"; Simulator.CurrentTask = other; sSbGone.Add(other.Value); need(!SbClaim() && !sSbHeld, "a late owner claims no free name"); SbGiveBack(s, hung, mineB); need(s.SaveName == "newer.sims3", "late owner after it"); need(!SbLate(), "the outermost release ends the late mark");
    Simulator.CurrentTask = me; SbRestore(); sKind = "save"; busy = false; s.SaveName = "mine.sims3";
    // the ceiling is each owner's own: a new owner during the wait is not dropped for the old one's time
    { ObjectGuid third = new ObjectGuid { Value = 9 }; Simulator.CurrentTask = other; SbClaim(); Simulator.CurrentTask = me; sKind = "move"; naps = 0; broken = sSbBroken;
    nap = delegate { Clock += 1000; naps++; if (naps == 500) { Simulator.CurrentTask = other; SbRelease(true); Simulator.CurrentTask = third; SbClaim(); } if (naps == 900) { Simulator.CurrentTask = third; SbRelease(true); } Simulator.CurrentTask = me; if (naps > 1000) throw new InvalidOperationException(); Simulator.OnSleep = nap; };
    Simulator.OnSleep = nap; bool syO = false, uO = false, mineO; string backO = SbLend(s, "asked.sims3", ref syO, ref uO, out mineO); Simulator.OnSleep = null; need(naps == 900 && sSbBroken == broken && mineO, "a new owner gets its own ceiling, naps=" + naps); SbGiveBack(s, backO, mineO); SbRestore(); sKind = "save"; s.SaveName = "mine.sims3"; }
    // waited behind a Save As
    s.SaveName = "mine.sims3"; busy = true; s.All.Clear(); Simulator.OnSleep = delegate { s.SaveName = "new.sims3"; }; string askd = SbTarget(true); SbOptionsRefused(true, false); sy = false; u = false; back = SbLend(s, askd, ref sy, ref u, out mine); s.SaveHook(sy, u, false); SbGiveBack(s, back, mine);
    if (s.SaveName != "new.sims3" || sSbHeld) { ok = false; Console.WriteLine("FAIL row the Save As name is not given back: " + s.SaveName); }
    if (s.Wrote != "mine.sims3") { ok = false; Console.WriteLine("FAIL row in-task save behind a Save As: wrote " + s.Wrote); } s.SaveName = "mine.sims3"; busy = false;
    // destroyed with no trip: quit or load
    said.Clear(); CloudedIc.File = ""; SbDestroyed("save", "a.sims3");
    if (CloudedIc.File != "a.sims3\\n" || !said.Contains(kSbLaterLost)) { ok = false; Console.WriteLine("FAIL row destroyed without a trip: note=" + CloudedIc.File + " said=" + said.Count); }
    live = false;
    return ok ? 0 : 1;
  }
}`);
  execFileSync(CSC, ['/nologo', `/out:${exe}`, f], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 20000);
}
const stubs: [string, string][] = [['LeaveOrig', 'L'], ['QuitOrig', 'Q'], ['QuitNowOrig', 'N'], ['LauncherOrig', 'X'], ['ReloadOrig', 'R'], ['MovingOrig', 'M']];
const counted = stubs.reduce((c, [n, l]) => c.replace(new RegExp(`(public static void ${n}\\([^)]*\\) \\{) \\}`), `$1 order += "${l}"; }`), later);
// compaction: it asks in its state test and again right before its own reload, with no yield in between
const cpSrc = compaction.replace(/\r\n/g, '\n');
const cpShape = (s: string) => s.includes('if (CpSaveWaiting()) return "') && /if \(CpSaveWaiting\(\)\) throw [^\n]*\n *sSbOwnLoad = true;/.test(s);
const tripShape = (s: string) => s.includes('return TravelUtil.PlayerMadeTravelRequest || GameStates.WorldMoveRequested;') && s.includes('if (CpTripAsked()) return "') && s.includes('if (CpTripAsked()) throw');
const cpOk = tripShape(cpSrc) && !tripShape(cpSrc.replace('if (CpTripAsked()) throw', 'throw')) && cpShape(cpSrc) && !cpShape(cpSrc.replace('if (CpSaveWaiting()) return "', 'return "')) && !cpShape(cpSrc.replace('if (CpSaveWaiting()) throw', 'throw'));
if (!cpOk) console.log('FAIL compaction: a queued save is not waited for');
const sbSrc = readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8');
const oweShape = (s: string) => /!mustWrite && !off0 && kind != CloudedSaveGuardCore\.kMove[\s\S]{0,200}if \(!SbSaveOff\(\)\) return ea\(\); SbOwe\(kind, asked\); return 11;/.test(s)
  && /if \(sSbList\.Count == 0 \|\| SbBusy\(\) \|\| GameStates\.IsTravelling \|\| SbSaveOff\(\)\) return;/.test(s);
const oweOk = oweShape(sbSrc) && !oweShape(sbSrc.replaceAll('if (!SbSaveOff()) return ea();', 'return ea();'));
if (!oweOk) console.log('FAIL a trip during the wait: not written, owed, written later');
const laterOk = laterRun(counted, '');
if (!laterOk) console.log('FAIL queued save: a throw is told, a quit waits for it');
let laterKilled = 0;
const laterMut: [string, string][] = [['SbSet(m, want);\n', '\n'], ['SbBack(m, back); SbRelease(mine);', 'SbRelease(mine);'], ['back != null && !SbLate()', 'back != null'], ['SbRelease(mine); }\n\n', '}\n\n'], ['mine = SbClaim();\n            if (!mine', 'mine = false;\n            if (!mine'], ['SbRestore(); return false;', 'return true;'], ['if (sSbReal == null) sSbReal = m.SaveName ?? ""; ', ''], ['m.SaveName = want ?? sSbReal ?? held;', ''], ['if (SbLate() || SbLent() || sSbHeld) return false;', 'if (false) return false;'], ['(!SbHold(GameStates.TransitionToLeaveInWorld)) ', ''], ['(!SbHold(GameStates.TransitionToGameStateQuit)) ', ''],
  ['(!SbHold(GameStates.TransitionToGameStateQuitNoCheck)) ', ''], ['(!SbHold(InWorldState.ExplorerExitToLauncher)) ', ''],
  ['(!SbHold(GameStates.TransitionToLoadMovingSave)) ', ''],
  ['(!SbHold(delegate { GameStates.TransitionToGameStateReloadWorld(file, meta, state, flag); })) ', ''], ['ok = SbRetry(r);', '{ }'], ['sSbThen = null;   // EA stays', ''],
  ['if (then != null) then();', ''], ['sSbTask = ObjectGuid.InvalidObjectGuid;   // the quit', '// the quit'], ['SgNotice(kSbLaterLost);\n', '\n'],
  ['saveAs) || sSbCancelledBy == Simulator.CurrentTask.Value;', 'saveAs);'], ['== Simulator.CurrentTask.Value;', '!= 0;'], ['sSbOwnLoad || ', ''], ['finally { if (name != null && !SbLate()) m.SaveName = now; ', 'finally { '], ['sSbCancelledBy = 0;\n', '\n'],
  ['&& unchecked(now - sSbHeldAt) < kSbHeldMs', ''], ['SbPending() && ', ''], ['SgNotice(kSbQuitHeld); ', ''], ['SbNoteWrite(r.Name);', '']];
for (const [from, to] of [['if (name != null) SbSet(m, name);', ''], ['m.SaveGame(true,', 'm.SaveGame(false,'], ['forceSaveAs ? null : ', ''], ['null, saveAs)', 'null, false)'], ['&& !SbLent() ||', '||'],
  ['sSbList.RemoveAll(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));', ''], ['r.Name, name, StringComparison.OrdinalIgnoreCase', 'r.Name, name, StringComparison.Ordinal'], ['!x.Owed || !SbSaveOff()', '!SbSaveOff()'], ['!x.Owed || !SbSaveOff() &&', '!x.Owed ||'],
  ['while ((SbBusy() || SbLent() || SbWindow()) && !SbTurn("save", ref last, ref waited, ref by)) Simulator.Sleep(0);', ''], ['SbLent() || SbWindow())', 'SbLent())'], ['if (sSbNow != r) return;\n', '\n'], ['if (sSbNow != r) return;   //', '//'], ['if (!sSbList.Contains(r)) continue;', ''], ['&& sSbList.Contains(r) && sSbRelisted', '&& sSbRelisted'], ['r.NewName ? SbRetry(r) : ', ''], ['&& sSbRelisted != Simulator.CurrentTask.Value) ok', ') ok'], ['SbQueueLater(SbAsked(), false, true)', 'false'],
  ['if (!sSbList.Remove(r) || ok || ', 'sSbList.Remove(r); if (ok || '], ['bool mine = SbClaim();   // SbWork', 'bool mine = false;   // SbWork'], ['if (name != null && !SbLate()) m.SaveName = now; SbRelease(mine);', 'if (name != null && !SbLate()) m.SaveName = now;'], ['sSbNow ?? (', '(false ? null : '],
  ['sSbList.Remove(r);\n', '\n'], ['&& !sSbOwnLoad && !SbPending())', '&& !sSbOwnLoad)'], ['SgNotice(kSbLaterLost); SbDropAll();', 'SgNotice(kSbLaterLost);']]) laterMut.push([from, to]);
laterMut.push(['sSbTask = Simulator.AddObject', 'Simulator.AddObject']);
laterMut.push(['Simulator.CurrentTask.Value == 0 && SbLent()', 'SbLent()'], ['|| sSbBlind ', '']);
laterMut.push(['SbRestore(); sSbBroken++;', 'sSbBroken++;'], ['SbLate() || SbLent()', 'SbLent()'], ['sSbGone.Remove(Simulator.CurrentTask.Value); ', ''], ['sSbGone.Add(sSbBy.Value); ', '']);
for (const [from, to] of laterMut) {
  const at = from.startsWith('(!') ? 'if ' + from : from;
  if (isKilled(from, () => laterRun(once(counted, at, to), '-mut'))) laterKilled++;
}
const oweMut: [string, string][] = [['if (!listed.NewName) tell', 'if (false) tell'], ['return SbHung(kind, waited);', 'return false;'], ['if (SbBusy()) waited = 0;', ''], [' || SbLate()) return false;', ') return false;'], ['Math.Min(unchecked(now - last), 1000)', 'unchecked(now - last)'], ['SbBusy() || SbLent()', 'SbBusy()'], ['&& !SbLent()', ''], ['if (!SbNoteWrite(want)) sSbLost = true;', ''], ['if (name == null) { sSbLost = true; return; }', ''], ['(SbLent() ? sSbReal : null) ?? Sims3', 'Sims3'], ['if (!useSaveName)', 'if (false)'],
  ['if (!SbSaveOff()) return ea(); SbOwe', 'return ea(); SbOwe'], ['|| SbSaveOff()) return;', ') return;'], ['foreach (SbReq r in sSbList) r.Owed = false;', ''], ['if (SbPending()) return;', ''], ['if (sSbList.RemoveAll(r => r.Name == null) > 0) SgNotice(kSbLaterLost);', ''], ['if (read.EndsWith("\\n"))', 'if (false)'],
  ['forceSaveAs ? null : SbTarget', 'SbTarget'],
  ['SbOwe(kind, want);', ''], ['|| SbLent())', '|| !SbBusy() && SbLent())'], ['if (!SbNoteWrite(r.Name)) sSbLost = true;', ''], ['sSbNoteSeen = true;   // ours', ''], ['CloudedIc.Carry(kSbNoteOp, 3, 0); }', '}'], ['if (shown) {', 'if (true) {'], ['shown &= SbNoteSay(', 'SbNoteSay('], ['< kSgRetryMs))', '< 0))'], ['if (!sSgUnshown.Contains(text)) sSgUnshown.Add(text);', ''], ['if (sSbNoteShown.Contains(text)) return true;', ''], ['else sSbNoteSeen = false;', ''], ['sSgUnshown.RemoveAll(t => t != kSbLaterLost);', ''],
  ['told += (told.Length == 0 ? "" : ", ") + one;', 'told = "a game";'], ['SbNoteShow();   /* once per world */', ''], ['if (SgSaveRefused((Sims3.Gameplay.UI.OptionsModel)(object)Sims3.UI.Responder.Instance.OptionsModel)) return;', '']];
for (const [from, to] of oweMut) if (isKilled(from, () => laterRun(counted, '-mut', once(owed, from, to)))) laterKilled++;
// Equivalent mutant (SbLater without '!Instantiator.kCloudedSaveQueue || '), expected to survive: with the queue off, the rest of the test
// only reads (SbBusy, CheckYieldingContext(false), SbTarget) and SbQueueLater says false at once. The one write is SbLent's SbRestore of a
// dead owner: idempotent, and SaveHook's next lines, the same in both, reach it (SbTarget -> SbAsked, or SbOptionsRefused's
// !SbBusy() && !SbLent()) before anything reads SaveName or the claim, with no yield between and no Enter. Same result, same state after
const same = '!Instantiator.kCloudedSaveQueue || ';
const sameRun = counted.split(same).length === 2 ? laterRun(counted.replace(same, ''), '-mut') : null;
if (sameRun !== true) console.log(`FAIL mutant marked equivalent ${sameRun === false ? 'is killed, unmark it' : 'has no single anchor or does not compile'}: ${same}`);
console.log(`queued save: ${laterOk ? 'ok' : 'FAIL'}, mutations killed ${laterKilled}/${laterMut.length + oweMut.length}`);
process.exit(killed === mutants.length && okOver === over.length && laterOk && laterKilled === laterMut.length + oweMut.length && sameRun === true && cpOk && oweOk ? 0 : 1);
