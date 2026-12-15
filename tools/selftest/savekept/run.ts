// Offline self-check of the save's page-in of re-clouded lots (docs/370 sec. 231): RcSaveBegin .. RcSaveFinish are cut out of
// mods/ts3fixes/src/CloudedRecloud.cs and CbStarted out of CloudedBorn.cs, and run on a model world, then source mutants that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/savekept/run.ts [--self-check]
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
const body = cut('CloudedRecloud.cs', '        static int sRcSaveWaited;', '        // ---- harness (CloudedBornCheck')
  + cut('CloudedBorn.cs', '        static int CbStarted(', '        static void CbRunChecks()');
const libs = ['CloudedSaveGuardCore.cs', 'CloudedCore.cs', 'UnloadDesimCore.cs', 'CloudedSpawnGateCore.cs', 'RecloudCore.cs', 'CloudedIdentityCore.cs'].map(f => join(SRC, f));

function run(code: string, tag: string): 'pass' | 'fail' | 'no-compile' {
  const f = join(out, `savekept${tag}.cs`), exe = join(out, `savekept-test${tag}.exe`);
  writeFileSync(f, 'using System;\nusing System.Collections.Generic;\nusing Sims3.SimIFace;\nnamespace Ts3Fixes\n{\n    public static partial class Fixes\n    {\n' + code + '    }\n}\n');
  try {
    execFileSync(CSC, ['/nologo', '/nowarn:0649,0169,0414', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'SaveKeptTest.cs'), f, ...libs], { stdio: tag ? 'ignore' : 'inherit' });
  } catch { return 'no-compile'; }
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit', timeout: 20000 }); return 'pass'; } catch { return 'fail'; }
}

if (run(body, '') !== 'pass') process.exit(1);
// the check in play counts the same way (kept here: CbRunChecks itself is not cut out)
if (!/int nat, vis = CbStarted\(lot, k\.Id, out nat\);\n\s*if \(lot != null && !CloudedCore\.CheckReady\(k\.Passes, vis, nat\)\) continue;/.test(src('CloudedBorn.cs'))) { console.log('FAIL: CbRunChecks does not count with CbStarted'); process.exit(1); }

const mutants: [string, string, string][] = [
  ['waiting lot kept (the old rule)', 'if (!ends && ', 'if ('],
  ['waiting lot finished before its replay', 'x.Id == id && x.Replayed', 'x.Id == id'],
  ['any lot\'s waiting check counts', 'x => x.Id == id && x.Replayed', 'x => x.Replayed'],
  ['dropped twins not waited for', ' || CbStillOnLot(s.Lot, s.K.Dropped) > 0', ''],
  ['script init not waited for', '!CloudedCore.CheckReady(s.K.Passes, vis, nat)', 'false'],
  ['check ended twice', 'k != null && sCbChecks.Remove(k)', 'k != null && (sCbChecks.Remove(k) || true)'],
  ['page rows stay out', '!RecloudCore.SavePageIn(st) && ', ''],
  ['kill list ignored', ' && !FpoKillPending(id)', ''],
  ['mods not told', 'if (s.Ends) MpQueue(k.Id, lot); ', ''],
  ['lot gone from the world waited for', 's.Lot == null || ', ''],
  ['effects waited for', 'Simulator.GetProxyPreInit(g) == null) nat--;', 'Simulator.GetProxyPreInit(g) == null) { }'],
  ['queued start-up taken for an effect', ' && Simulator.GetProxyPreInit(g) == null', ''],
  ['a Sim stands in for an object', 'return vis;', 'return shown.Count;'],
  ['a cap for each settle pass', 'sRcSaveWaited += frames;', ''],
  ['frames of the last save still count', '            sRcSaveWaited = 0;\n            if (sRcLots', '            if (sRcLots'],
  ['no two passes after the cap', 'kCheckMaxPasses - sRcSaveWaited, 2)', 'kCheckMaxPasses - sRcSaveWaited, 0)'],
  ['late retry without its own cap', '{ sRcSaveWaited = 0; RcSavePageInAll(new', '{ RcSavePageInAll(new'],
  ['stuck lots not named', 'if (vis < nat) unready++;', ''],
  ['wait not logged', 'if (lots > 0 || frames > 0) DiagLine(', 'if (false) DiagLine('],
  ['wait logged when nothing waited', 'if (lots > 0 || frames > 0) ', ''],
];
let bad = 0;
mutants.forEach(([name, a, b], i) => {
  if (body.split(a).length !== 2) { console.log(`FAIL mutant text found ${body.split(a).length - 1} times: ${name}`); bad++; return; }
  const r = run(body.replace(a, () => b), `-mut${i}`);
  if (r !== 'fail') { console.log(`FAIL mutant ${r === 'pass' ? 'survived' : 'does not compile'}: ${name}`); bad++; }
});
if (bad) process.exit(1);
console.log(`savekept mutants killed ${mutants.length}/${mutants.length}`);
