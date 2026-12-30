// Offline self-check of save-load rows without a reader (docs/370 sec. 233): the block of CloudedSaveLoad.cs and its EndLoadObjects hook
// are cut out of the source and run on a model world, then source mutants that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/cslreader/run.ts [--self-check]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const text = readFileSync(join(SRC, 'CloudedSaveLoad.cs'), 'utf8').replace(/\r\n/g, '\n');
function cut(a: string, b: string): string {
  const from = text.indexOf(a), to = text.indexOf(b, from);
  if (from < 0 || to < 0) { console.log(`FAIL: ${a.trim()} not found in CloudedSaveLoad.cs`); process.exit(1); }
  return text.slice(from, to);
}
const body = cut('        // ---- docs/370 sec. 233: rows without a reader', '        // ---- end of the rows without a reader ----')
  + cut('            static void EndLoadHook()', '            static void EndLoadOrig()');
const libs = ['CloudedCore.cs', 'CloudedSaveGuardCore.cs', 'UnloadDesimCore.cs', 'CloudedSpawnGateCore.cs', 'RecloudCore.cs', 'CloudedIdentityCore.cs'].map(f => join(SRC, f));

function run(code: string, tag: string): 'pass' | 'fail' | 'no-compile' {
  const f = join(out, `cslreader${tag}.cs`), exe = join(out, `cslreader-test${tag}.exe`);
  writeFileSync(f, 'using System;\nusing System.Collections.Generic;\nnamespace Ts3Fixes\n{\n    public static partial class Fixes\n    {\n' + code + '    }\n}\n');
  try {
    execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'CslReaderTest.cs'), f, ...libs], { stdio: tag ? 'ignore' : 'inherit' });
  } catch { return 'no-compile'; }
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit', timeout: 300000 }); return 'pass'; } catch { return 'fail'; }
}
if (run(body, '') !== 'pass') process.exit(1);

const mutants: [string, string, string][] = [
  ['loads a second copy', 'if (on == 0 || on == uint.MaxValue) return false;', 'return false;'],
  ['a part counts as all', 'if (on != all)', 'if (false)'],
  ['a half loaded lot is not marked', '                    sSgPartial[id] = 1;\n', ''],
  ['the loads of a half loaded lot start anew', 'if (!sSgPartial.ContainsKey(id))\n', 'if (true)\n'],
  ['a native before 19 is believed', 'CloudedIc.Version() < 19 ? uint.MaxValue : CloudedIc.DeferRow(Lo(id), Hi(id), 5)', 'CloudedIc.Version() < 19 ? on : CloudedIc.DeferRow(Lo(id), Hi(id), 5)'],
  ['a native before 19 is asked', 'CloudedIc.Version() < 19 ? uint.MaxValue : CloudedIc', 'CloudedIc'],
  ['a lot kept without a reader is a normal lot', 'SgNoScript(id, "kept without the load\'s reader");', ''],
  ['only a lot that came in parts is marked', 'SgNoScript(id, "kept without', 'if (sSgPartial.ContainsKey(id)) SgNoScript(id, "kept without'],
  ['a blind page-in is fine', 'SgNoScript(id, "paged in without the load\'s reader");', ''],
  ['a blind lot may be unloaded', 'sCslNoReader[id] = 0;', ''],
  ['every page-in is blind', 'if (!blind || ', 'if ('],
  ['a refused blind page-in is marked', ' || !(rc == 0 || rc == -21)', ''],
  ['a count that differs is no page-in', '!(rc == 0 || rc == -21)', 'rc != 0'],
  ['a lot saved empty is out', ' || CloudedIc.DeferRow(Lo(id), Hi(id), 0) == 0) return;', ') return;'],
  ['load-now\'s unbound lots are not marked', 'SgNoScript(id, "load-now did not bind its scripts");', '{ }'],
  ['load-now: an empty lot is marked', 'if (on != 0 && on != uint.MaxValue)', 'if (on != uint.MaxValue)'],
  ['load-now: a lot not in the list is marked', 'if (on != 0 && on != uint.MaxValue)', 'if (on != 0)'],
  ['load-now: an older native is asked', 'CloudedIc.Version() < 17 ? 0 : ', ''],
  ['an empty lot is kept empty', 'if (on == 0 || on == uint.MaxValue)', 'if (on == uint.MaxValue)'],
  ['load-now: the lots are not judged', 'if (!CslDeferred(id)) SgRowShort(id);', '{ }'],
  ['load-now: a lot still out is judged', 'if (!CslDeferred(id)) SgRowShort(id);', 'SgRowShort(id);'],
  ['load-now: one throw stops the verdicts', 'try { if (!CslDeferred(id)) SgRowShort(id); } catch (Exception x) { SgThrew(id, "load-now ids", x); }', 'if (!CslDeferred(id)) SgRowShort(id);'],
  ['load-now: the lots are listed after the load', 'if (CslDeferred(CloudedIc.Id(i))) ids.Add(CloudedIc.Id(i));\n            int fail = CloudedIc.DeferLoadNow();', '{ }\n            int fail = CloudedIc.DeferLoadNow();\n            for (int i = 0; i < CloudedIc.Count(); i++) ids.Add(CloudedIc.Id(i));'],
  ['a live reader is ignored', 'if (sCslReader != null || CloudedIc.Version() < 17', 'if (CloudedIc.Version() < 17'],
  ['an older native is asked', 'CloudedIc.Version() < 17 || ', ''],
  ['a lot without a row is kept', ' || !CslDeferred(id)) return false;', ') return false;'],
  ['the row stays', '            CloudedIc.Done(Lo(id), Hi(id), 0, 1);\n', ''],
  ['not marked', 'sCslNoReader[id] = (int)on;', ''],
  ['EA\'s step not held', 'sCbEnsureHeld[id] = CloudedCore.kEnsureUnbound;', ''],
  ['the books throw out', 'catch (Exception x) { SgThrew(id, "kept as loaded", x); }', 'finally { }'],
  ['a refused lot loses the reader', 'bool held = CslHold();', 'bool held = false;'],
  ['EA disposes the held reader', '            return held;', '            return false;'],
  ['no hold, EA\'s body skipped', '            return held;', '            return true;'],
  ['all in, EA\'s body skipped', 'if (left <= 0) return false;', 'if (left <= 0) return true;'],
  ['a second load-now over a hold', 'if (sCslReader != null) { DiagLine(', 'if (false) { DiagLine('],
  ['held for another game', 'if (match && CslHold()) return;', 'if (CslHold()) return;'],
  ['the throw path ignores the hold', 'try { if (CslLoadNow(n, "end-load threw")) return; }', 'try { CslLoadNow(n, "end-load threw"); }'],
];
let bad = 0;
mutants.forEach(([name, a, b], i) => {
  if (body.split(a).length !== 2) { console.log(`FAIL mutant anchor (${body.split(a).length - 1}x): ${name}`); bad++; return; }
  const r = run(body.replace(a, () => b), `-m${i}`);
  if (r !== 'fail') { console.log(`FAIL mutant ${r === 'pass' ? 'survives' : 'does not compile'}: ${name}`); bad++; }
});
if (bad) process.exit(1);
console.log(`cslreader mutants killed ${mutants.length}/${mutants.length}`);
