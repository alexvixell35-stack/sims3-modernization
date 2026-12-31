// Offline self-check of the save guard: CloudedSaveGuardCore.cs + CloudedSaveGuard.cs run on a model world, and the hook points by text.
// The mutants are the `// mutant:` lines of both files (gate-check.ts --run-mutants). Windows (.NET Framework csc).
//   node tools/selftest/saveguard/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync, readdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'saveguard-test.exe');
const files = ['CloudedSaveGuard.cs', 'CloudedSaveManifest.cs', 'CloudedSaveGuardCore.cs', 'CloudedCore.cs', 'UnloadDesimCore.cs', 'CloudedSpawnGateCore.cs', 'RecloudCore.cs', 'CloudedIdentityCore.cs', 'CloudedSaveAll.cs'];
// the real judging of a write (SgWriteJudge, CslSaveRefuse) for the release-settings cases; urns are not modelled
const fn = (f: string, name: string) => { const m = readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n').match(new RegExp(`^ *static \\w+ ${name}\\([^]*?^ {8}\\}$`, 'm')); if (!m) throw new Error(`saveguard: ${name} not found`); return m[0]; };
// the two calls into the guard from CloudedBorn.cs (not compiled here)
const ceilBorn = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8');
for (const call of ['SgReplayUnbound(lot, id);', 'if (ready) SgCeilingLate(id);']) if (!ceilBorn.includes(call)) throw new Error('CloudedBorn.cs no longer calls ' + call);
const judge = join(out, 'saveguard-judge.cs');
writeFileSync(judge, `using System; using System.Collections.Generic; namespace Ts3Fixes { public static partial class Fixes {\nstatic void SaveSleep(uint ticks) { Sims3.SimIFace.Simulator.Sleep(ticks); }\n${fn('CloudedSaveBarrier.cs', 'SgWriteJudge')}\n${fn('CloudedSaveLoad.cs', 'CslSaveRefuse')}\n} }\n`);
execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', '/define:SAVEALL_TEST', `/out:${exe}`, join(import.meta.dirname, 'SaveGuardTest.cs'), judge, ...files.map(f => join(SRC, f))], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit', timeout: 300000 });

// SepSaveTest: the real CloudedSeparateSave.cs and the real head of SbRun on EA's three save routes (IL 1.69), EA's own bodies modelled
const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n').replace(/^ *\/\/ mutant:.*\n/gm, '');
const cut = (s: string, from: string | RegExp, to: string) => { const n = s.replace(from, to); if (n === s) throw new Error('SepSaveTest anchor gone: ' + from); return n; };
let sep = src('CloudedSeparateSave.cs');
if (!sep.includes('run.sSgMoveFailed ? CloudedSaveGuardCore.MoveNewNameNotice(name) :')) throw new Error("the move's second try claims a failed copy");
sep = cut(sep, '(OptionsModel)(object)this', 'Responder.Instance.OptionsModel');
sep = cut(sep, '{ return false; } // OptionsModel.SaveGameSynchronous', '{ return SepWorld.Sync(forceUseSaveName, forceSaveAs); } //');
sep = cut(sep, /\(string (\w+)\) \{ return false; \} \/\/ \w+\.SaveFileNameExists/g, '(string $1) { return SepWorld.Exists($1); } //');
sep = cut(sep, '{ return false; } // GameUtils.DeleteSaveFile', '{ return SepWorld.Delete(name); } //');
sep = cut(sep, '{ } // PassportWizardModel.SaveAndEnd', '{ SepWorld.Wizard(); } //');
const copied = src('CloudedSaveGuard.cs').match(/^ *static readonly Dictionary<ulong, bool> sSgCopyTold[^]*?static void SgMarkCopied\([^]*?^ {8}\}$/m);
if (!copied) throw new Error('SepSaveTest: SgMarkCopied not found');
const say = src('CloudedSaveGuard.cs').match(/^ *static void SgSay\([^]*?^ {8}\}$/m);
if (!say) throw new Error('SepSaveTest: SgSay not found');
const notWritten = src('CloudedSaveGuard.cs').match(/^ *static void SgNotWritten\([^]*?^ {8}\}$/m), notSaved = src('CloudedSaveGuard.cs').match(/^ *const string kSgNotSaved = [^\n]*$/m);
// SgKeepWrite's write under a new name: arm, write, "was it taken?"
const newName = src('CloudedSaveGuard.cs').match(/^ *bool fresh = SaveRun\.Cur\.sSgFresh;\n[^]*?"new name result", x\); \}$/m);
if (!notWritten || !notSaved || !newName) throw new Error('SepSaveTest: SgNotWritten or the new name write not found');
const keep = src('CloudedSaveGuard.cs').match(/^ *static int SbKeepOld\([^]*?^ {8}\}\n\n *static string SgRenamed\([^\n]*$/m);
if (!keep) throw new Error('SepSaveTest: SbKeepOld not found');
sep += `\nnamespace Ts3Fixes { public static partial class Fixes {\n${copied[0]}\n${say[0]}\n${keep[0]}\n${notSaved[0]}\n${notWritten[0]}\nstatic void SgThrew(ulong id, string what, Exception x) { }\nstatic uint NewNameWrite(Func<uint> ea) { uint w;\n${newName[0]}\nreturn w; }\n} }\n`;
const head = src('CloudedSaveBarrier.cs').match(/static uint SbRun\([^]*?(SaveRun run = SaveRun\.Cur = new SaveRun\(\);[^]*?)CnApply\(name \?\? last, gone\);/);
if (!head) throw new Error('SepSaveTest: head of SbRun not found');
const sweep = src('CloudedSaveBarrier.cs').match(/^ *static bool sSbIdle;[^]*?static void SbSweep\(int now\)[^]*?^ {8}\}$/m);
if (!sweep) throw new Error('SepSaveTest: SbSweep not found');
const claim = src('DisposeSpread.cs').match(/^ *static bool sSbHeld;[^]*?(?=^ *static void SbAdd\()|^ *static string SbLend\([^]*?static void SbGiveBack\([^\n]*$|^ *const string kSbLaterLost[^]*?static void SbTellLate\([^]*?^ {8}\}$/gm);
if (claim?.length !== 3) throw new Error('SepSaveTest: claim region not found');
sep += `\nnamespace Ts3Fixes { public static partial class Fixes {\n${claim.join('').replaceAll('Sims3.UI.IOptionsModel', 'Sims3.Gameplay.UI.OptionsModel')}\n} }\n`;
const sepCs = join(out, 'sepsave-src.cs'), headCs = join(out, 'sepsave-head.cs'), sepExe = join(out, 'sepsave-test.exe');
const note = src('CloudedSaveBarrier.cs').match(/^ *const int kSbNoteOp = 24;[^]*?static void SbNoteUnmark\([^]*?^ {8}\}$/m);
if (!note) throw new Error('SepSaveTest: note region not found');
sep += `\nnamespace Ts3Fixes { public static partial class Fixes {\n${note[0]}\n} }\n`;
writeFileSync(sepCs, sep);
writeFileSync(headCs, `using Sims3.SimIFace; using Sims3.Gameplay; namespace Ts3Fixes { public static partial class Fixes { static uint SbHead(string name, string kind = "save") { ${head[1]} return 0; } static bool sSbTravel, sThBusy; static bool SgNewNameFollows(string k) { return true; } static bool SaveInProgress() { return false; } static class TravelUtil { public static bool PlayerMadeTravelRequest = false; } ${sweep[0]} } }`);
execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${sepExe}`, join(import.meta.dirname, 'SepSaveTest.cs'), sepCs, headCs, ...files.slice(2, -1).map(f => join(SRC, f))], { stdio: 'inherit' });
execFileSync(sepExe, [], { stdio: 'inherit', timeout: 300000 });

const rd = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r\n/g, '\n');
const born = rd('CloudedBorn.cs'), rc = rd('CloudedRecloud.cs'), sb = rd('CloudedSaveBarrier.cs'), ds = rd('DisposeSpread.cs');
const all = readdirSync(SRC).filter(f => f.endsWith('.cs')).map(f => rd(f).replace(/^\/\/ mutant:.*\n/gm, '')).join('\n');
const count = (re: RegExp) => (all.match(re) ?? []).length;
// the kept unused v0.3.4/v0.3.5 hook bodies (docs/1021) call EA's save without the barrier by design: not live forwarders
const frozenBodies = (born.match(/public static uint SaveGameHook_v03[45]\((?:(?!public static uint SaveGameOrig)[^])*|public static uint SaveTravelHook_v03[45]\(\)[^\n]*/g) ?? []).join('\n');
const shape: [string, boolean][] = [
  ['an attached or linked urn drops what was noted about its absence', /if \(p\.In\) \{ SgUrnBack\(p\.Guid\); continue; \}\s*if \(p\.Doomed [^\n]*if \(!p\.Doomed\) SgUrnBack\(p\.Guid\); continue; \}/.test(rd('CloudedBornUrn.cs'))],
  ['a failed write keeps the Sim not put back for SaveHook to tell', sb.includes('if (r != 0 && warn != null) SaveRun.Cur.sSgSimOut = SbWho(warn);')],
  ['a first vacation arrival keeps the trip history (docs/1074)', born.includes('bool trip = GameStates.IsTravelling;') && born.includes('bool savedTravel = trip && !GameStates.IsNewGame;')],
  ['re-cloud asks the bad-lot mark in RcOut, before anything touches the lot', /is clouded already[^\n]*\n[^\n]*\n\s*if \(CloudedIc\.Carry\(22, Lo\(id\), Hi\(id\)\) == 1\) \{ ans\[0\][^\n]*yield break; \}/.test(rc)],
  ['born / deferred page-in judged in CbFinish after the set-piece pairing', /int paired = CbPageInMovieSetPaired\(id, st\);[^\n]*\n\s*SgJudge\(k, null, st, paired\);/.test(born)],
  ['re-cloud judged in RcFinish after the boat filter, before the late kills', /static void RcFinish\((?:(?!\n        static )[^])*?HsSkip\(k\.Id\)(?:(?!\n        static )[^])*?SgJudge\(k, r\.Census, null, 0\);(?:(?!\n        static )[^])*?FpoKillAfterPageIn\(/.test(rc)],
  ['retry runs in the settle pass, the judging in the write', /work \+= SgRetry\(travel, paged\);/.test(sb) && /if \(CbLive\(\)\) SgWriteJudge\(travel, kind, notSettled\);/.test(sb)],
  ['the list of clouded lots: around every write, told once after the second one', /SgWriteJudge\(travel, kind, notSettled\); if \(\(warn != null \|\| kept\) && kind != CloudedSaveGuardCore\.kHold\) \{ copied = SbCopyOld\(travel\); if \(blocked = copied == -1 && !travel && CbLive\(\) && sSgName\.Length > 0 && !CloudedSaveGuardCore\.TargetGone\) \{ SgNotWritten\(\); return 11; \} \} return SgKeepWrite\(travel, kind, delegate \{ return SgManifestWrite\(travel, kind, /.test(sb) && /static uint SbRunRedo\([^\n]*\n\s*\{\s*try \{ return SbRunTwice\(travel, kind, write, own\); \}\s*finally \{ SgManifestTell\(\); \}/.test(sb) && count(/\bSgManifestTell\(\)/g) === 2],
  ['a deferred row is known after its row ended', /k\.Flags = CloudedIc\.Expect\(Lo\(id\), Hi\(id\), 3\); k\.Defer = CslDeferred\(id\);/.test(born)],
  ['every save run starts disarmed', /out int broke\)\n\s*\{\s*carried = 0; broke = -1;\s*SgDisarm\(\);/.test(sb)],
  ['the saved census is kept before RcSaveBegin clears it', sb.indexOf('sSgSaved = rcSaved;') > 0 && sb.indexOf('sSgSaved = rcSaved;') < sb.indexOf('RcSaveBegin();')],
  // load-now fills the lists before CbWorldLoaded, which also runs ScReset / SbReset: a refusal must outlive every reset but world quit
  ['the refusals are cleared at world quit and nowhere else', /static void CbWorldQuit\((?:(?!\n        static )[^])*?ScReset\(\);[^\n]*?SgShortReset\(\);/.test(born) && count(/\bSgShortReset\(\)/g) === 2 && ['sSgShort', 'sSgPartial', 'sSgNoScript', 'sSgNoScriptAsked', 'sSgNoScriptKept'].every(n => count(new RegExp('\\b' + n + '\\.Clear\\(', 'g')) === 1)],
  ['record skip: a save check that throws or faults refuses like a short lot', /int n = RecSkipNative\.Pick\(12, 0, 0, 0, 0\);\n\s*if \(n < -1\) throw /.test(rd('CloudedRecSkip.cs')) && /catch \(Exception x\)\n\s*\{\n[^\n]*save check threw[^\n]*\n\s*RsShort\(ulong\.MaxValue, /.test(rd('CloudedRecSkip.cs'))],
  ['save guard: a keep arm no save used is dropped before the next save', /try \{ CloudedIc\.Carry\(13, 1, 0\); \} catch \(Exception\) \{ \}[^\n]*\n\s*SaveFreeze\(kind\);/.test(rd('CloudedSaveBarrier.cs'))],
  ['record skip: nothing is picked with a native older than 20', /static bool RsOn\(\) \{ try \{ return Instantiator\.kCloudedRecordSkip && RsNative\(\) && CloudedIc\.Version\(\) >= 20; \}/.test(rd('CloudedRecSkip.cs'))],
  ['record skip: an older native has its pick list erased at the save check', /if \(CloudedIc\.Version\(\) < 20\) \{ RecSkipNative\.Pick\(0, 0, 0, 0, 0\); RecSkipNative\.Pick\(2, 0, 0, 0, 0\); \}/.test(rd('CloudedRecSkip.cs'))],
  ['record skip: the picker passes its IC version to the closed mark', /RecSkipNative\.Pick\(11, 0, 0, 20, 0\);/.test(rd('CloudedRecSkip.cs'))],
  ['record skip: the save check runs on the native half alone, not on the XML switch', /static void RsSaveCheck\(\)\n\s*\{\n\s*try\n\s*\{\n\s*if \(!RsNative\(\)\) return;/.test(rd('CloudedRecSkip.cs')) && /static bool RsNative\(\) \{ try \{ return CbLive\(\) && /.test(rd('CloudedRecSkip.cs'))],
  // TEST ONLY switch (docs/1060 §11.15): off by default, no key, one skip in the settle pass and one in the write, never for a trip
  ['save without page-in is test only: an op, never a key; the game save only; household lot out refuses; short-lot refusal and full copy kept; one save only, cleared by saveguard-on', count(/\bSgNoPageInTake\(/g) === 2 && /SaveRun run = SaveRun\.Cur = new SaveRun\(\);[^\n]*\n\s*run\.NoPageIn = SgNoPageInTake\(kind, name\);/.test(sb) && /static bool sSgNoPageIn;/.test(all) && count(/\bsSgNoPageIn = true/g) === 1 && /op == "saveguard-nopagein"\) sSgNoPageIn = true;/.test(all) && /if \(!sSgNoPageIn \|\| kind != CloudedSaveGuardCore\.kGame\) return null;/.test(all) && count(/\bSaveRun\.Cur\.NoPageIn\b/g) === 2 && /sSgNoPageIn = false; sSgHalf = sKoLot = 0;/.test(all) && /return SgSampleWrite\(travel, kind, sample, delegate \{ return FcL1SaveWrite\(ea\); \}\);/.test(sb)],
  ['no list of refusals is made anew', ['sSgShort', 'sSgPartial', 'sSgNoScript'].every(n => count(new RegExp('\\b' + n + ' = new ', 'g')) === 1)],
  ['every save of EA asks the guard: both forwarders only run inside the barrier', count(/(?<!static uint )\bSaveGameOrig\(/g) - (frozenBodies.match(/(?<!static uint )\bSaveGameOrig\(/g) ?? []).length === 1 && count(/(?<!static uint )\bSaveTravelOrig\(/g) - (frozenBodies.match(/(?<!static uint )\bSaveTravelOrig\(/g) ?? []).length === 1 && /SbRun\([^\n]*\n\s*\{\s*(?:uint r = |return )SaveGameOrig\(/.test(born) && /SbRun\([^\n]*(?:uint r = |return )SaveTravelOrig\(/.test(born)],
  ['a lot without its saved scripts is never listed as a deferred lot (a carried one is: its record is whole)', /if \(CarryStage\(lot\.LotId\)\) \{[^\n]*\n\s*if \(sSgNoScript\.ContainsKey\(lot\.LotId\)\) \{ noScript\+\+; continue; \}[^]*?CloudedIc\.DeferStage\(vac/.test(rd('CloudedSaveLoad.cs'))],
  ['load line at world load', /static void CbWorldLoaded\([^]{0,900}SgLoadLine\(\);/.test(born)],
  ['a save inside a running one is refused before its pre-work', /public bool SaveHook\([^)]*\)\s*\{\s*\/\/[^\n]*\n\s*if \(SbLater\(this, synchronous, forceUseSaveName, forceSaveAs\)\) return true;\s*string want = [^\n]*\n\s*if \(SbOptionsRefused\(forceUseSaveName, forceSaveAs\)\) return false;/.test(ds)],
  ['the save queued outside a task takes the newest request, also one made while it writes', /sSbList\.RemoveAll\(r => string\.Equals\(r\.Name, name, StringComparison\.OrdinalIgnoreCase\)\);\s*sSbList\.Add\(/.test(ds) && /while \(\(r = sSbList\.Find\([^]*?if \(!sSbList\.Contains\(r\)\) continue;[^]*?SbWrite\(r\.Name, r\.SaveAs\)[^]*?if \(!sSbList\.Remove\(r\) \|\| ok \|\| sSbRelisted == Simulator\.CurrentTask\.Value\) continue;/.test(ds)],
  ['a save queued outside a task is asked once, and never a synchronous one', /if \(!Instantiator\.kCloudedSaveQueue \|\| synchronous \|\| !SbBusy\(\) && !SbLent\(\) \|\| Simulator\.CheckYieldingContext\(false\)\) return false;\s*return SbQueueLater\(/.test(ds) && /static bool SbQueueLater\((?:(?!\n        static )[^])*?SbAdd\(name, saveAs, false\);[^]*?if \(!SbPending\(\)\)/.test(ds)],
  ['the last try keeps placeholders in use and names the real count', /bool any = sSgLastTry == id;[^\n]*\n\s*if \(any\) e\.RemoveAll\(g => CbInUse\(g, anySim\)\);/.test(born) && /if \(stay != n - e\.Count && !any\) \{ lag/.test(born) && /Mark\(5, Lo\(id\), Hi\(id\), \(uint\)stay, /.test(born)],
  ['CbInUse: a Sim using it counts always, the queues of every Sim only without a household', /static bool CbInUse\(GameObject g, bool anySimIsPlayers\)\s*\{\s*if \(g\.ActorsUsingMe != null && g\.ActorsUsingMe\.Count > 0\) return true;\s*if \(!anySimIsPlayers\) return false;/.test(born)],
  ['a placeholder in use is never destroyed, without a household by any Sim', /foreach \(GameObject g in e\) if \(CbInUse\(g, anySim\)\) return -7;\n\s*foreach \(GameObject g in e\) if \(!g\.HasBeenDestroyed\)/.test(born) && /bool anySim = ah == null && !GameStates\.IsPlayFlowState;/.test(born) && /foreach \(Sim s in LotManager\.Actors\)\n[^\n]*InteractionQueue != null\)\n[^\n]*q\.Target == g\) return true;/.test(born)],
  ['whose lots a page-in spares: the active, the last one on a trip, the travelling one', /h == null && GameStates\.IsOnVacation\) h = GameStates\.sOldActiveHousehold;\n\s*if \(h == null && GameStates\.IsTravelling && GameStates\.IsEditTownState\) h = GameStates\.TravelHousehold;\n\s*known = CloudedCore\.PageInScopeKnown\(h != null, GameStates\.IsPlayFlowState, GameStates\.GetInWorldSubState\(\) != null, GameStates\.IsTravelling, GameStates\.sNextSimToSelect != null\);/.test(born) && (born.match(/= CbScopeHousehold\(out /g) ?? []).length === 5],
  ['Edit Town before the arrival ends (no base camp): page-ins, nothing else', /if \(GameStates\.IsTravelling\)\n\s*\{[^\n]*\n\s*if \(n > 0 && !sSaveBarrier && GameStates\.IsEditTownState\) \{ CbClock\(\); CbPageAll\("edit town", false, null\); \}\n\s*return;\n/.test(born)],
  ['the household check comes before the last try rule', born.indexOf('CloudedCore.BornHouseholdPageIn(lot.Household') > 0 && born.indexOf('CloudedCore.BornHouseholdPageIn(lot.Household') < born.indexOf('bool any = sSgLastTry == id;')],
  ['a half loaded lot: no spawn hint, no hidden ids, no page-in while held', /hint = spi \|\| sSgPartial\.ContainsKey\(id\) \? null/.test(born) && /hidden > 0 && !sSgPartial\.ContainsKey\(id\)/.test(born) && /!spi && \(SgHold\(id\)/.test(born) && /SpiWantNo\(id\) != null\) return;/.test(rd('CloudedSliced.cs')) && /CloudedSlicedCore\.WantNo\(SgHold\(id\), SgWait\(id\), RcDropStuck\(id\), CslDeferred\(id\)\)/.test(rd('CloudedSliced.cs'))],
  ['short page-in: judged right after the load, before the binds and native Done', /rc = SgLoaded\(k, rc, spi\);[^\n]*\n[^]{0,500}BsBind\(id\);[^]{0,900}CloudedIc\.Done\(Lo\(id\), Hi\(id\), rc, 1\)/.test(born)],
  ['a throw between the native load and the verdict never ends the row as loaded', /rc = SgLoaded\(k, rc, spi\); judged = true;/.test(born) && /catch \(Exception x\) \{ rc = CloudedSaveGuardCore\.Thrown\(rc, judged\); [^\n]*\}\n[^\n]*\n\s*finally \{ sCdOwn--; (?:sCbNow = 0; )?CloudedIc\.Done\(Lo\(id\), Hi\(id\), rc, 1\); \}/.test(born)],
  ['a throw in CbClearEnsure after its load is a partial load, not "objects beside it"', /int rc = CloudedIc\.PageIn\(Lo\(id\), Hi\(id\)\);\n\s*try\n[^]{0,2600}catch \(Exception x\) \{ rc = CloudedSaveGuardCore\.Thrown\(rc, false\); [^\n]*\}[^\n]*\n\s*return rc;/.test(born)],
  ['the second page-in of a repair is switched too', /SgRepairSwitch\(id\);\n\s*sCbKeepLive\.Remove\(id\);[^\n]*\n\s*int rc = CloudedIc\.PageIn\(Lo\(id\), Hi\(id\)\);/.test(born)],
  ['a row that ended always gets its check', /try \{ CslAfterDone\(\); \} catch \(Exception x\)/.test(born) && /catch \(Exception x\) \{ SgThrew\(id, "page-in end", x\); \}\n\s*(?:sCbAfterFlush\.Done\(id\);[^\n]*\n\s*)?sCbSettle\.Remove\(id\);[^\n]*sCbChecks\.Add\(k\);/.test(born)],
  ['short page-in: the wait and the last backoff are asked, sliced page-ins too', /!spi && \(SgHold\(id\) \|\| SgWait\(id\)\)/.test(born) && /5 s doubling to 5 min\n\s*SgBackoff\(id\);/.test(born) && /SpiWantNo\(id\) != null\) return;/.test(rd('CloudedSliced.cs')) && /CloudedSlicedCore\.WantNo\(SgHold\(id\), SgWait\(id\), RcDropStuck\(id\), CslDeferred\(id\)\)/.test(rd('CloudedSliced.cs'))],
  ['short page-in: the page\'s own objects and all of a household lot stay', /if \(hhLot && !half\) \{/.test(born) && /if \(half\) e\.RemoveAll\(g => hhLot \|\| SgOnPage\(id, g\.ObjectId\.Value\)\);/.test(born)],
  ['a stuck drop leaves the sliced queue, it would hold back every other lot', /if \(!RcDropStuck\(id\)\) sSpiQueue\.Add\(w\); (?:else DiagLine\([^;\n]*\); )?return false;/.test(rd('CloudedSliced.cs')) && /r\.PendTold && RcDropPending\(id\); \}/.test(rc)],
  ['the world load keeps a lot given up on out of the background fill', /static void CbWorldLoaded\([^]{0,900}sCbBackoff\.Clear\(\); foreach \(ulong id in sSgPartial\.Keys\) SgBackoff\(id\);/.test(born)],
  ['one too many: asked right after the native load (before the post-loads), without what stood there before', /int pre = !spi && k\.Defer \? CloudedIc\.LotCount\(Lo\(id\), Hi\(id\)\) : -1;[^\n]*\n\s*sCbKeepLive\.Remove\(id\);[^\n]*\n\s*if \(!spi\) rc = CloudedIc\.PageIn\(Lo\(id\), Hi\(id\)\);\n\s*if \(!spi && k\.Defer && rc == -21\) k\.RowExtra = SgRowExtra\(id, pre\);[^]{0,1500}finally \{ CslAfter\(csl\); \}/.test(born)],
  ['the bare re-cloud pick skips a marked lot', /if \(RcWouldRefuse\(lots\[i\]\) \|\| CloudedIc\.Carry\(22, Lo\(lots\[i\]\.LotId\), Hi\(lots\[i\]\.LotId\)\) == 1\) continue;/.test(rc)],
  ['short page-in: every drop end is named', /NoteFlush\([^\n]*1 of 22 objects\)\n\s*sRcDropEnd\[id\] = /.test(rc)],
];
const bad = shape.filter(([, ok]) => !ok);
for (const [n] of bad) console.log('FAIL shape: ' + n);
if (bad.length) process.exit(1);
console.log(`saveguard source shape ok (${shape.length} checks)`);
