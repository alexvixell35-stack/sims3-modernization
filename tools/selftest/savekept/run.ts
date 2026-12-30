// Offline self-check of the save's page-in of re-clouded lots (docs/370 sec. 231): RcSaveBegin .. RcSaveFinish are cut out of
// mods/ts3fixes/src/CloudedRecloud.cs and CbStarted out of CloudedBorn.cs, and run on a model world, then source mutants that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/savekept/run.ts [--self-check]
import { execFileSync, CSC } from '../csc-shim.ts';
import { createHash } from 'node:crypto';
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
// docs/1021 §5: the v0.3.5 bodies kept for old saves. A frame lands by IL checksum, so their source stays as at tag v0.3.5
// (3840738f7c; hashes of the comment-free, whitespace-collapsed text) and their callee stays void: an int call adds a pop.
function bodyHash(text: string, name: string): string {
  const c = text.replace(/\/\/.*$/gm, ''), i = c.indexOf(' ' + name + '(');
  if (i < 0) return 'missing';
  let d = 0, j = c.indexOf('{', i);
  for (; j < c.length; j++) { if (c[j] === '{') d++; else if (c[j] === '}' && --d === 0) break; }
  return createHash('sha256').update(c.slice(c.lastIndexOf('\n', i), j + 1).replace(/\s+/g, ' ').trim()).digest('hex').slice(0, 16);
}
function keptBad(save: string, sim: string, recloud: string): string[] {
  const bad: string[] = [];
  if (bodyHash(save, 'SaveHook_v035') !== 'fbcd3c34cc8ed941') bad.push('SaveHook_v035 is not the v0.3.5 body');
  if (bodyHash(sim, 'SimHook_v035') !== '70c641608c2db41f') bad.push('SimHook_v035 is not the v0.3.5 body');
  if (!/\bstatic void RecloudSavePageIn\(\)/.test(recloud)) bad.push('RecloudSavePageIn must return void (SaveHook_v035 calls it)');
  return bad;
}
const kept: [string, string, string] = [src('DisposeSpread.cs'), src('FarHold.cs'), src('CloudedRecloud.cs')];
if (keptBad(...kept).length) { console.log('FAIL: ' + keptBad(...kept).join('; ')); process.exit(1); }
for (const [i, a, b] of [[2, 'static void RecloudSavePageIn()', 'static int RecloudSavePageIn()'], [0, 'try { RecloudSavePageIn(); }', 'try { }'], [1, 'if (sFhGen != FarSwGen()) FhRefresh();\n                if', 'if']] as [number, string, string][]) {
  const m = [...kept] as [string, string, string];
  m[i] = m[i].split(a).join(b);
  if (m[i] === kept[i] || !keptBad(...m).length) { console.log(`FAIL kept-body mutant: ${a}`); process.exit(1); }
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
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit', timeout: 300000 }); return 'pass'; } catch { return 'fail'; }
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
