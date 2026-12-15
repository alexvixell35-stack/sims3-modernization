// Offline self-check of the ensure gate (docs/370 sec. 233: no second mailbox / trash can on a paged-in lot). CbStarted and the gate
// block are cut out of mods/ts3fixes/src/CloudedBorn.cs and run on a model world, then source mutants that must FAIL; the old
// code (EA's step at the check's end, whatever the lot's state) is the first mutant: it reproduces the failure. Windows (.NET Framework csc).
//   node tools/selftest/bornensure/run.ts [--self-check]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

const src = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
function cut(f: string, a: string, b: string): string {
  const t = src(f), from = t.indexOf(a), to = t.indexOf(b, from);
  if (from < 0 || to < 0) { console.log(`FAIL: ${a.trim()} not found in ${f}`); process.exit(1); }
  return t.slice(from, to);
}
const body = cut('CloudedBorn.cs', '        static int CbStarted(', '        static void CbRunChecks()')
  + '        static readonly Dictionary<ulong, int> sCslNoReader = new Dictionary<ulong, int>();\n' + cut('CloudedBorn.cs', '        // ---- docs/370 sec. 233: the ensure gate', '        // ---- end of the ensure gate ----');
const libs = ['CloudedCore.cs', 'CloudedSaveGuardCore.cs', 'UnloadDesimCore.cs', 'CloudedSpawnGateCore.cs', 'RecloudCore.cs', 'CloudedIdentityCore.cs'].map(f => join(SRC, f));

function run(code: string, tag: string): 'pass' | 'fail' | 'no-compile' {
  const f = join(out, `bornensure${tag}.cs`), exe = join(out, `bornensure-test${tag}.exe`);
  writeFileSync(f, 'using System;\nusing System.Collections.Generic;\nusing Sims3.SimIFace;\nnamespace Ts3Fixes\n{\n    public static partial class Fixes\n    {\n' + code + '    }\n}\n');
  try {
    execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'BornEnsureTest.cs'), f, ...libs], { stdio: tag ? 'ignore' : 'inherit' });
  } catch { return 'no-compile'; }
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit', timeout: 20000 }); return 'pass'; } catch { return 'fail'; }
}

if (run(body, '') !== 'pass') process.exit(1);

// wiring in the real file: every place that could run EA's step or move a held lot
const born = src('CloudedBorn.cs'), fails: string[] = [];
const need = (ok: boolean, what: string) => { if (!ok) fails.push(what); };
need(born.split('.EnsureLotObjects()').length === 2, 'EnsureLotObjects is called in one place only (CbEnsure)');
need(/try \{ CbEnsure\(lot, id, "check"\); lot\.UpdateVirtualResidentialSlots\(\);/.test(born), 'CbFinish goes through CbEnsure');
need(/if \(sCbEnsureHeld\.Count > 0\) \{ sCdOwn\+\+; try \{ CbEnsureLate\("step", false\); \}/.test(born), 'CbStep asks the held lots again');
need(/if \(sCbEnsureHeld\.Count > 0\) \{ sCdOwn\+\+; try \{ CbEnsureLate\("save", true\); \}/.test(cut('CloudedBorn.cs', '        static int CbSaveFlush(', '        static int CbStarted(')), 'CbSaveFlush asks the held lots before the write');
need(born.split('sCbEnsureHeld.Clear();').length === 3, 'both world resets clear the held lots');
need(/\|\| CbEnsureHeld\(id\);/.test(src('CloudedRecloudTrigger.cs')) && /if \(CbEnsureHeld\(id\)\) return "objects not started \(ensure held\)";/.test(src('CloudedRecloudTrigger.cs')), 'the re-cloud trigger leaves a held lot loaded');
need(/if \(CbEnsureHeld\(id\)\) \{ c\[kRcRefused\]\+\+;[^\n]*yield break; \}/.test(src('CloudedRecloud.cs')), 'the re-cloud job refuses a held lot');
need(/if \(csl && sCslReader == null\) DiagLine\("cloudedsaveload: ERROR deferred page-in without its reader/.test(born), 'a deferred page-in without its reader is named');
need(/if \(left <= 0\) return false;\s+try \{ CslLoadNowLeft\(\); \} catch \(Exception x\) \{ SgThrew\([^\n]*\); \}\s+bool held = CslHold\(\);/.test(src('CloudedSaveLoad.cs')) && src('CloudedSaveLoad.cs').split('if (CslLoadNow(n, ').length === 3, 'lots a load-now refuses keep the reader (hold), in both paths of the end-load hook');
need(/if \(!spi && CslKeepLoaded\(id, why\)\) return true;/.test(born) && born.split('sCslNoReader.Clear();').length === 3, 'a lot whose saved objects are in and has no reader is never loaded again');
need(/bool blind = !spi && k\.Defer && sCslReader == null;/.test(born) && /SgPageInEnd\(k, rc\);\s+try \{ CslBlindIn\(id, blind, rc\); \}/.test(born), 'a page-in without its reader is marked after its result');
need(/bool refuse = SgOutRefuse\(ids, ignored, why\);\s+if \(ids != null\) left = ids\.Count;/.test(src('CloudedSaveLoad.cs')), 'the refusal names the lots without scripts');
need(/ClSavePost\(r, SwMarkFile\(g_swTravel, |const wchar_t\* const done = SwMarkFile\(g_swTravel, g_swNhd\);\s+ClSavePost\(r, done\);/.test(readFileSync(join(ROOT, 'native', 'ts3native', 'savewrite.cpp'), 'utf8')), 'a travel save writes a list without a mark');
need(born.split('sCbEnsureBase.Clear();').length === 3, 'both world resets clear the re-cloud bases');
need(/List<ulong> nativeOnly = RcNativeOnly\(id, vector\);\s+int rcEnsure = CbEnsureCount\(nativeOnly\);/.test(src('CloudedRecloud.cs')) && /sl\.FxSlots = fxSlots;[^\n]*\n\s+sCbEnsureBase\[id\] = rcEnsure;/.test(src('CloudedRecloud.cs')), 'the re-cloud page-out records the gate base after its last refusal, before the keep drop');
if (fails.length) { fails.forEach(f => console.log('FAIL wiring: ' + f)); process.exit(1); }

const mutants: [string, string, string][] = [
  ['the old code: EA\'s step whatever the state (the reported failure)', 'if (st != CloudedCore.kEnsureReady)', 'if (false)'],
  ['queued start-ups taken for ready', 'int nat, n, vis = CbStarted(lot, id, out nat);\n            ns = 0;', 'int nat, n, vis = CbStarted(lot, id, out nat); vis = nat;\n            ns = 0;'],
  ['script-less objects not counted', 'if (CbEnsureNoScript(o)) ns++;', 'if (CbEnsureNoScript(o)) { }'],
  ['effects hold the lot', 'return !CloudedCore.NativeOnlyOut(kt) && !CbTransientNative(o);', 'return !CbTransientNative(o);'],
  ['transients hold the lot', 'return !CloudedCore.NativeOnlyOut(kt) && !CbTransientNative(o);', 'return !CloudedCore.NativeOnlyOut(kt);'],
  ['a queued start-up counted as script-less', ' || Simulator.GetProxyPreInit(g) != null) return false;', ') return false;'],
  ['the mark\'s script-less objects ignored', '{ via = "mark"; return mark.Count; }', '{ via = "mark"; return -1; }'],
  ['no mark allows any', 'via = "none"; return -1;', 'via = "none"; return 99;'],
  ['re-cloud base ignored (AW27: the NPC home held all session)', 'if (sCbEnsureBase.TryGetValue(id, out b)) { via', 'if (sCbEnsureBase.TryGetValue(id, out b) && false) { via'],
  ['re-cloud base allows any', '{ via = "recloud"; return b; }', '{ via = "recloud"; return 99; }'],
  ['the mark wins over the newer re-cloud base', '            if (sCbEnsureBase.TryGetValue(id, out b)) { via = "recloud"; return b; }\n            if (sCbMarkNoScript.TryGetValue(id, out mark) && mark != null) { via = "mark"; return mark.Count; }', '            if (sCbMarkNoScript.TryGetValue(id, out mark) && mark != null) { via = "mark"; return mark.Count; }\n            if (sCbEnsureBase.TryGetValue(id, out b)) { via = "recloud"; return b; }'],
  ['page-out count by another rule', 'foreach (ulong o in ids) if (CbEnsureNoScript(o)) n++;', 'foreach (ulong o in ids) n++;'],
  ['hold line without its base', ' + " base=" + bse + " via=" + via);', ');'],
  ['not held', '                sCbEnsureHeld[id] = st;\n', ''],
  ['hold never ends', 'if (held) { sCbEnsureHeld.Remove(id); DiagLine(', 'if (held) { DiagLine('],
  ['hold line every look', 'if (!held || was != st) DiagLine(', 'DiagLine('],
  ['hold not logged', 'if (!held || was != st) DiagLine(', 'if (false) DiagLine('],
  ['late step not logged', 'sCbEnsureHeld.Remove(id); DiagLine("cloudedborn: ensure-late lot=0x" + id.ToString("X16") + " at=" + at', 'sCbEnsureHeld.Remove(id); if (false) DiagLine("cloudedborn: ensure-late lot=0x" + id.ToString("X16") + " at=" + at'],
  ['a save waits for the step count', '(!now && ++sCbEnsureTick', '(++sCbEnsureTick'],
  ['every frame', ' % CloudedCore.kEnsureLateEvery != 0', ' % 1 != 0'],
  ['a gone lot stays held', 'if (lot == null) { sCbEnsureHeld.Remove(id); continue; }', 'if (lot == null) continue;'],
  ['caches not refreshed after a late step', '{ lot.UpdateCachedValues(true); ', '{ '],
  ['a throw ends the loop', 'catch (Exception x) { DiagLine("cloudedborn: ensure-late lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }', 'catch (InvalidCastException x) { DiagLine(x.Message); }'],
  ['unreadable key taken for an effect', 'catch (Exception) { }   // unreadable', 'catch (Exception) { kt = CloudedCore.kFxType; }   // unreadable'],
  ['pure: pending not told', 'if (visible < scripted) return kEnsurePending;', ''],
  ['pure: unbound is ready', '? kEnsureUnbound : kEnsureReady;', '? kEnsureReady : kEnsureReady;'],
];
if (process.argv.includes('--self-check')) { console.log(`bornensure self-check ok (${mutants.length} mutants listed)`); process.exit(0); }
const core = src('CloudedCore.cs');
let bad = 0;
mutants.forEach(([name, a, b], i) => {
  const pure = name.startsWith('pure: '), text = pure ? core : body;
  if (text.split(a).length !== 2) { console.log(`FAIL mutant text found ${text.split(a).length - 1} times: ${name}`); bad++; return; }
  let r: string;
  if (pure) {   // a mutated copy of CloudedCore.cs, never the live file
    const mc = join(out, `bornensure-core-mut${i}.cs`); writeFileSync(mc, core.replace(a, () => b));
    const keep = libs[0]; libs[0] = mc; r = run(body, `-mut${i}`); libs[0] = keep;
  } else r = run(body.replace(a, () => b), `-mut${i}`);
  if (r !== 'fail') { console.log(`FAIL mutant ${r === 'pass' ? 'survived' : 'does not compile'}: ${name}`); bad++; }
});
if (bad) process.exit(1);
console.log(`bornensure mutants killed ${mutants.length}/${mutants.length}`);
