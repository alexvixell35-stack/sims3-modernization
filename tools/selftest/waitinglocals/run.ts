// Save-unsafe hook frames (tools/waiting-hook-locals.ts, docs/1041, docs/51 section 873).
//  1. Planted fixture (Planted.cs, plain csc): every Bad* kind (class local, closure, delegate, enumerator, argument, evaluation-stack
//     value, struct holding a class, generic of ours, transitive caller) must fail; Ok*/NotAHook must pass; an allow line with a proof
//     clears AllowedLocal, one without a proof is itself an error.
//  2. Real Ts3Fixes.dll: discovery over every *Orig caller; a method NOT in known-offenders.txt with a finding fails (ratchet).
//   node tools/selftest/waitinglocals/run.ts
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { loadStandalone } from '../../managed-callgraph.ts';
import { check, discoverSet, stableType } from '../../waiting-hook-locals.ts';
import { analyze } from '../../waiting-hook-sleep.ts';
import type { Index } from '../../managed-callgraph.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest-waitinglocals');
mkdirSync(out, { recursive: true });
const CSC = process.env.TS3_CSC ?? 'C:/Windows/Microsoft.NET/Framework/v4.0.30319/csc.exe';
execFileSync(CSC, ['/nologo', '/target:library', '/optimize+', '/langversion:5', '/out:' + join(out, 'Planted.dll'), join(import.meta.dirname, 'Planted.cs')], { stdio: 'pipe' });
const fail = (w: string) => { console.error('FAIL ' + w); process.exit(1); };
const pa = loadStandalone(join(out, 'Planted.dll'), 'Ts3Fixes');
const ALLOW = 'allow Ts3Fixes.Planted::AllowedLocal Ts3Fixes.OwnC # fixture: proof that this frame is never saved asleep\n';
const r = check(pa, ALLOW);
const hit = (n: string) => r.violations.some((v) => v.includes('Planted::' + n + '('));
for (const n of ['BadLocalClass', 'BadClosure', 'BadDelegate', 'BadEnumerator', 'BadArg', 'BadStack', 'BadStruct1', 'BadGeneric', 'BadTransitiveOuter']) if (!hit(n)) fail('planted offender not found: ' + n + '\n' + r.violations.join('\n'));
for (const n of ['OkPlain', 'NotAHook', 'AllowedLocal', 'BadTransitiveInner']) if (hit(n)) fail('clean method flagged: ' + n);
if (!r.violations.some((v) => /BadStack.*stack/.test(v))) fail('BadStack must be found as an evaluation-stack value');
if (!r.violations.some((v) => /BadArg.*arg/.test(v))) fail('BadArg must be found as an argument');
if (!check(pa, 'allow Ts3Fixes.Planted::AllowedLocal Ts3Fixes.OwnC\n').violations.some((v) => /proof is required/.test(v))) fail('an allow line without a proof must fail');
if (!check(pa, ALLOW + 'allow Ts3Fixes.Nope::X T # a stale entry that matches nothing\n').violations.some((v) => /matches nothing/.test(v))) fail('a stale allow line must fail');

// Closure allow lines match by method + closure class, not by the compiler's number (it shifts with unrelated code).
{
  const cv = r.violations.filter((v) => v.includes('Planted::BadClosure(')).join('\n');
  const ct = /local (\S+<>c__DisplayClass\S*) \(closure/.exec(cv)?.[1];
  if (!ct) fail('closure type of BadClosure not found: ' + cv);
  const shifted = ct!.replace(/DisplayClass[0-9a-f]+/, 'DisplayClass9999');
  const p = ' # fixture: proof that this frame is never saved asleep';
  const hits = (txt: string) => check(pa, txt).violations.some((v) => v.includes('Planted::BadClosure(') && v.includes('(closure'));
  if (hits('allow Ts3Fixes.Planted::BadClosure ' + shifted + p)) fail('a shifted closure number must still match its allow line');
  if (!hits('allow Ts3Fixes.Planted::BadDelegate ' + ct + p)) fail('a closure in another method must not match');
  if (stableType('A+<>c__DisplayClass12_3') !== stableType('A+<>c__DisplayClass7') || stableType('A+<>c__DisplayClass3eb') !== stableType('A+<>c__DisplayClass3c0')) fail('stableType');
}

// Sleep triage (tools/waiting-hook-sleep.ts) on a synthetic callgraph: direct sleep, sleep through an override, no sleep, unresolved call.
{
  const K = ['call', 'cv', 'virt', 'iface', 'ifaceN', 'newobj', 'dlg', 'dinv', 'cons'];
  const rec = (k: string, f: number, c: [number, string][]) => ({ k, a: 0, f, c: c.flatMap(([t, kd]) => [t, K.indexOf(kd)]), fr: [], fw: [], sr: [], sw: [] });
  const fx: Index = { version: 1, asms: [{ name: 'Sims3Fake', mvid: '' }], kinds: K, fields: [], stats: {}, methods: [
    rec('Sims3.SimIFace.Simulator::Sleep(float)', 0, []),
    rec('Sims3.Fake.Game::DirectOrig()', 0, [[0, 'call']]),
    rec('Sims3.Fake.Game::ViaOverrideOrig()', 0x40, []),
    rec('Sims3.Fake.Game::ViaOverrideImpl()', 0x40, [[0, 'call']]),
    rec('Sims3.Fake.Game::LeafOrig()', 0, []),
    rec('Sims3.Fake.Game::DelegatingOrig()', 0, [[0, 'dinv']]),
  ] };
  const sl = analyze(pa, fx, true, (d) => (d === 2 ? [3] : [])).results;
  const cls = (n: string) => sl.find((r) => r.id.includes('PlantedSleep::' + n + '('))?.cls;
  for (const [n, want] of [['SleepDirect', 'yes'], ['SleepViaOverride', 'yes'], ['NoSleep', 'no'], ['Unresolved', 'unknown'], ['OwnStubNoSite', 'unknown']] as const) if (cls(n) !== want) fail(`sleep triage ${n}: want ${want}, got ${cls(n)}`);
}


// Why our plain Tasks (StuckWatchdog, every LoopTask, ...) need no allow line (docs/1043 G5) [verified in the decompiled scripts]:
// Simulator.AddObject(ITask) hands a plain Task to native code with no ScriptProxy; the only way a task state is written is
// LoadSaveManager.SaveObjectStack, which returns -1 unless Simulator.GetProxy (= GetTask as IScriptProxy) finds a ScriptProxy, and
// TaskStateCollection.AddTaskState has no other caller (TestTaskSave is a test entry). So a frame of a plain Task is never saved.
// That fails the day we start an object the game DOES save: an IScriptLogic / ScriptObject / OneShotFunction of ours (a ScriptProxy
// the lot's group walks, ScriptObjectGroup.PreSave -> ISaveScriptObjectStack). Only the listed test logic is allowed.
// mutant: add 'class ZzMut : IScriptLogic {}' to any ts3fixes source other than ErrorTrapLoop.cs -> the check above must fail (killed 2026-12-20)
{
  const SAVED_KIND = /:\s*(?:[\w.]+\s*,\s*)*(?:IScriptLogic|ISaveScriptObjectStack|ScriptObject)\b|new\s+(?:Sims3\.Gameplay\.)?OneShotFunction\s*\(/;
  const OK = new Set(['ErrorTrapLoop.cs']); // ErrLoopTestLogic: test-only (errortraploop), never attached to a lot group
  const src = join(ROOT, 'mods', 'ts3fixes', 'src');
  const bad = readdirSync(src).filter((f) => f.endsWith('.cs') && !OK.has(f) && readFileSync(join(src, f), 'utf8').split(/\r?\n/).some((l) => !/^\s*\/\//.test(l) && SAVED_KIND.test(l)));
  if (bad.length) fail('a class of ours the game can SAVE (IScriptLogic / ScriptObject / OneShotFunction) in ' + bad.join(', ') + ': its sleeping frames are written, so every value in them must be saveable (plain Tasks are never saved, docs/1043 G5); fix like the SaveHold hooks or extend this check with the reason');
}

const dir = join(out, 'real');
mkdirSync(dir, { recursive: true });
execFileSync('node', [join(ROOT, 'tools', 'setup', 'build-fixes.ts')], { cwd: ROOT, env: { ...process.env, TS3_BUILD_DIR: dir }, stdio: 'pipe', maxBuffer: 1 << 28 });
const a = loadStandalone(join(dir, 'Ts3Fixes.dll'), 'Ts3Fixes');
const base = new Set(readFileSync(join(import.meta.dirname, 'known-offenders.txt'), 'utf8').split(/\r?\n/).filter((l) => l && !l.startsWith('#')));
const real = check(a, readFileSync(join(import.meta.dirname, 'waiting-hooks.txt'), 'utf8'), base);
if (real.violations.length) fail('new save-unsafe hook frame(s) (fix, or allow-list with a proof in waiting-hooks.txt):\n' + real.violations.join('\n'));

// Allow lines "# no-sleep <hash>" are proofs from the sleep triage: recompute from the real DLL and the callgraph index; stale = fail.
const IDX = join(ROOT, 'game-copy', 'analysis', 'callgraph', 'index.json');
const nsl = readFileSync(join(import.meta.dirname, 'waiting-hooks.txt'), 'utf8').split(/\r?\n/).map((l) => /^allow (\S+) \S+ # no-sleep ([0-9a-f]{10}):/.exec(l)).filter((x): x is RegExpExecArray => !!x);
if (nsl.length && !existsSync(IDX) || nsl.length && !existsSync(join(ROOT, 'game-copy', 'assemblies'))) console.log(`note: ${nsl.length} no-sleep proofs not re-verified (callgraph index or game assemblies absent)`);
else if (nsl.length) {
  const res = new Map(analyze(a, JSON.parse(readFileSync(IDX, 'utf8')) as Index).results.map((r) => [r.id, r]));
  const stale = nsl.filter((x) => { const r = res.get(x[1]); return !r || r.cls !== 'no' || r.hash !== x[2]; });
  if (stale.length) fail('stale no-sleep proof(s) (code or callgraph changed; rerun node tools/waiting-hook-sleep.ts <dll> --emit-allow):\n' + stale.map((x) => x[1]).join('\n'));
}
// Callee report (tools/waiting-hook-callees.ts): needs the callgraph index; closure callees are not in the checked set, no Orig stubs, only methods with findings, class yes carries a witness callee.
if (existsSync(IDX)) {
  const co = execFileSync('node', [join(ROOT, 'tools', 'waiting-hook-callees.ts'), join(dir, 'Ts3Fixes.dll')], { cwd: ROOT, encoding: 'utf8', maxBuffer: 1 << 28 }).split(/\r?\n/);
  const m0 = /^set (\d+) closure-callees (\d+)$/.exec(co[0] ?? '');
  if (!m0 || +m0[1] < 100 || +m0[2] < 100) fail('waiting-hook-callees header: ' + co[0]);
  const rows = co.slice(2).filter((l) => l).map((l) => l.split('\t'));
  const inSet = new Set(discoverSet(a).map((m: any) => m.id));
  if (!rows.some((r) => r[0] === 'yes')) fail('waiting-hook-callees found no yes callee (conservative class)');
  for (const r of rows) {
    if (!r[2]) fail('waiting-hook-callees row without a finding: ' + r[1]);
    if (inSet.has(r[1])) fail('waiting-hook-callees lists a checked-set method as a callee: ' + r[1]);
    if (/Orig\(/.test(r[1])) fail('waiting-hook-callees lists an Orig stub: ' + r[1]);
    if (r[0] === 'yes' && (!r[3] || r[3].includes('('))) fail('waiting-hook-callees yes row needs a witness callee without a signature: ' + r[1]);
  }
}
console.log(`waitinglocals ok: planted kinds found, ${real.checked.length} real methods checked, ${real.known.length} known (known-offenders.txt: ${base.size}), ${real.allowed.length} allowed`);
