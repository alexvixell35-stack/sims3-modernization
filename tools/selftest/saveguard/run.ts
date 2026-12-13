// Offline self-check of the save guard: CloudedSaveGuardCore.cs + CloudedSaveGuard.cs run on a model world, and the hook points by text.
// The mutants are the `// mutant:` lines of both files (gate-check.ts --run-mutants). Windows (.NET Framework csc).
//   node tools/selftest/saveguard/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'saveguard-test.exe');
const files = ['CloudedSaveGuard.cs', 'CloudedSaveGuardCore.cs', 'CloudedCore.cs', 'UnloadDesimCore.cs', 'CloudedSpawnGateCore.cs', 'RecloudCore.cs', 'CloudedIdentityCore.cs'];
execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'SaveGuardTest.cs'), ...files.map(f => join(SRC, f))], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit', timeout: 60000 });

const rd = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r\n/g, '\n');
const born = rd('CloudedBorn.cs'), rc = rd('CloudedRecloud.cs'), sb = rd('CloudedSaveBarrier.cs'), ds = rd('DisposeSpread.cs');
const shape: [string, boolean][] = [
  ['born / deferred page-in judged in CbFinish after the set-piece pairing', /int paired = CbPageInMovieSetPaired\(id, st\);[^\n]*\n\s*SgJudge\(k, null, st, paired\);/.test(born)],
  ['re-cloud judged in RcFinish after the boat filter, before the late kills', /static void RcFinish\((?:(?!\n        static )[^])*?HsSkip\(k\.Id\)(?:(?!\n        static )[^])*?SgJudge\(k, r\.Census, null, 0\);(?:(?!\n        static )[^])*?FpoKillAfterPageIn\(/.test(rc)],
  ['retry runs in the settle pass, the refusal in the write', /work \+= SgRetry\(travel, paged\);/.test(sb) && /CslSaveRefuse\(travel, kind, notSettled\) \| SgRefuse\(travel, kind\)\) return 11;/.test(sb.replace('| SgRefuse(travel, kind)))', '| SgRefuse(travel, kind))'))],
  ['a deferred row is known after its row ended', /k\.Flags = CloudedIc\.Expect\(Lo\(id\), Hi\(id\), 3\); k\.Defer = CslDeferred\(id\);/.test(born)],
  ['the saved census is kept before RcSaveBegin clears it', sb.indexOf('sSgSaved = rcSaved;') > 0 && sb.indexOf('sSgSaved = rcSaved;') < sb.indexOf('RcSaveBegin();')],
  ['reset at world quit', /static void SbReset\(\) \{[^\n]*SgShortReset\(\);/.test(sb)],
  ['load line at world load', /static void CbWorldLoaded\([^]{0,900}SgLoadLine\(\);/.test(born)],
  ['a save inside a running one is refused before its pre-work', /public bool SaveHook\([^)]*\)\s*\{\s*\/\/[^\n]*\n\s*if \(SbBusy\(\) && !CloudedSaveGuardCore\.Ignored\(false, SgSaveKind\(\)\)\) \{[^\n]*return false; \}/.test(ds)],
  ['the last try keeps placeholders in use and names the real count', /bool any = sSgLastTry == id;[^\n]*\n\s*if \(any\) e\.RemoveAll\(g => g\.ActorsUsingMe != null && g\.ActorsUsingMe\.Count > 0\);/.test(born) && /if \(stay != n - e\.Count && !any\) \{ lag/.test(born) && /Mark\(5, Lo\(id\), Hi\(id\), \(uint\)stay, /.test(born)],
  ['the household check comes before the last try rule', born.indexOf('CloudedCore.BornHouseholdPageIn(lot.Household') > 0 && born.indexOf('CloudedCore.BornHouseholdPageIn(lot.Household') < born.indexOf('bool any = sSgLastTry == id;')],
  ['a half loaded lot: no spawn hint, no hidden ids, no page-in while held', /hint = spi \|\| sSgPartial\.ContainsKey\(id\) \? null/.test(born) && /hidden > 0 && !sSgPartial\.ContainsKey\(id\)/.test(born) && /!spi && \(SgHold\(id\)/.test(born) && /SgHold\(id\) \|\| SgWait\(id\) \|\| RcDropStuck\(id\)\) return;/.test(rd('CloudedSliced.cs'))],
  ['short page-in: judged right after the load, before the binds and native Done', /rc = SgLoaded\(k, rc, spi\);[^\n]*\n[^]{0,500}BsBind\(id\);[^]{0,900}CloudedIc\.Done\(Lo\(id\), Hi\(id\), rc, 1\)/.test(born)],
  ['a throw between the native load and the verdict never ends the row as loaded', /rc = SgLoaded\(k, rc, spi\); judged = true;/.test(born) && /catch \(Exception x\) \{ rc = CloudedSaveGuardCore\.Thrown\(rc, judged\); [^\n]*\}\n[^\n]*\n\s*finally \{ sCdOwn--; CloudedIc\.Done\(Lo\(id\), Hi\(id\), rc, 1\); \}/.test(born)],
  ['a throw in CbClearEnsure after its load is a partial load, not "objects beside it"', /int rc = CloudedIc\.PageIn\(Lo\(id\), Hi\(id\)\);\n\s*try\n[^]{0,2600}catch \(Exception x\) \{ rc = CloudedSaveGuardCore\.Thrown\(rc, false\); [^\n]*\}[^\n]*\n\s*return rc;/.test(born)],
  ['a row that ended always gets its check', /try \{ CslAfterDone\(\); \} catch \(Exception x\)/.test(born) && /catch \(Exception x\) \{ SgThrew\(id, "page-in end", x\); \}\n\s*sCbSettle\.Remove\(id\);[^\n]*sCbChecks\.Add\(k\);/.test(born)],
  ['short page-in: the wait and the last backoff are asked, sliced page-ins too', /!spi && \(SgHold\(id\) \|\| SgWait\(id\)\)/.test(born) && /5 s doubling to 5 min\n\s*SgBackoff\(id\);/.test(born) && /\|\| SgHold\(id\) \|\| SgWait\(id\) \|\| RcDropStuck\(id\)\) return;/.test(rd('CloudedSliced.cs'))],
  ['short page-in: the page\'s own objects and all of a household lot stay', /if \(hhLot && !half\) \{/.test(born) && /if \(half\) e\.RemoveAll\(g => hhLot \|\| SgOnPage\(id, g\.ObjectId\.Value\)\);/.test(born)],
  ['a stuck drop leaves the sliced queue, it would hold back every other lot', /if \(!RcDropStuck\(id\)\) sSpiQueue\.Add\(w\); return false;/.test(rd('CloudedSliced.cs')) && /r\.PendTold && RcDropPending\(id\); \}/.test(rc)],
  ['short page-in: every drop end is named', /NoteFlush\([^\n]*1 of 22 objects\)\n\s*sRcDropEnd\[id\] = /.test(rc)],
];
const bad = shape.filter(([, ok]) => !ok);
for (const [n] of bad) console.log('FAIL shape: ' + n);
if (bad.length) process.exit(1);
console.log(`saveguard source shape ok (${shape.length} checks)`);
