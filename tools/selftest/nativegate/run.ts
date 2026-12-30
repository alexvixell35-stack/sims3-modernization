// Offline self-check of the ASI gate (mods/ts3fixes/src/NativeGate.cs): the pure rules, the pair number against the native
// side, the gate ahead of every patch, and mutations that must FAIL. Windows (.NET Framework csc).
//   node tools/selftest/nativegate/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

const gate = readFileSync(join(SRC, 'NativeGate.cs'), 'utf8');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'utf8');
const native = readFileSync(join(ROOT, 'native', 'ts3native', 'unseen.cpp'), 'latin1');
const core = gate.slice(gate.indexOf('public static class NativeGateCore'), gate.indexOf('public static partial class Fixes'));

const test = `
static class T {
  static int bad;
  static void Check(string n, bool ok) { if (!ok) { System.Console.WriteLine("FAIL " + n); bad++; } }
  static int Main() {
    Check("matching pair is ready", NativeGateCore.Decide(v => true) == NativeGateCore.kReady);
    Check("present but other pair", NativeGateCore.Decide(v => v == 0) == NativeGateCore.kWrongVersion);
    Predicate<uint> pair1 = v => v == 0 || v == 1, pair2 = v => v == 0 || v == 2;
    Check("an older native (pair 1) turns the mod off", NativeGateCore.Off(NativeGateCore.Decide(pair1)));
    Check("the native of this pair keeps it on", NativeGateCore.Decide(pair2) == NativeGateCore.kReady);
    Check("no answer is missing", NativeGateCore.Decide(v => false) == NativeGateCore.kMissing);
    Check("probe throws is not ready", NativeGateCore.Decide(v => { throw new System.Exception(); }) == NativeGateCore.kNotReady);
    Check("ready stays on", !NativeGateCore.Off(NativeGateCore.kReady));
    Check("not ready stays on", !NativeGateCore.Off(NativeGateCore.kNotReady));
    Check("missing is off", NativeGateCore.Off(NativeGateCore.kMissing));
    Check("wrong version is off", NativeGateCore.Off(NativeGateCore.kWrongVersion));
    var p = new List<string> { "native gate: off" };
    var made = NativeGateCore.Flush(null, p);
    Check("gate off: list made with the line", made.Count == 1 && (string)made[0] == "native gate: off" && p.Count == 0);
    var applied = new List<object> { "OK patch" };
    p.Add("native gate: mod left on");
    var kept = NativeGateCore.Flush(applied, p);
    Check("mod on: line added after Apply's", ReferenceEquals(kept, applied) && kept.Count == 2 && (string)kept[0] == "OK patch");
    return bad == 0 ? 0 : 1;
  }
}`;

function run(src: string, tag: string): boolean {
  const f = join(out, `nativegate${tag}.cs`), exe = join(out, `nativegate-test${tag}.exe`);
  writeFileSync(f, 'using System;\nusing System.Collections.Generic;\n' + src + test);
  execFileSync(CSC, ['/nologo', '/platform:x86', `/out:${exe}`, f], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
}
if (!run(core, '')) process.exit(1);

const pair = /kPair = (\d+);/.exec(core)?.[1];
const ctor = inst.slice(inst.indexOf('static Instantiator()'));
const shape: [string, boolean][] = [
  ['pair number matches TS3N_PAIR', !!pair && pair === /TS3N_PAIR = (\d+);/.exec(native)?.[1]],
  ['the marks carry the pair number', core.includes(`kPairMark = "ts3n-pair=${pair}"`) && native.includes(`this file is ts3n-pair=${pair}:`)],
  ['native answers code 40', native.includes('if (code == 40) return !lo || lo == TS3N_PAIR;')],
  ['gate before Fixes.Apply', ctor.indexOf('Fixes.NativeGateOff()') > 0 && ctor.indexOf('Fixes.NativeGateOff()') < ctor.indexOf('Fixes.Apply()')],
  ['gate before any other subscription', !ctor.slice(0, ctor.indexOf('Fixes.NativeGateOff()')).includes('+=')],
  ['no applied list read before Apply', !gate.includes('AppliedLog()') && !ctor.slice(0, ctor.indexOf('Fixes.Apply()')).includes('AppliedLog()')],
  ['notes flushed after Apply', ctor.lastIndexOf('Fixes.CctorNotesFlush()') > ctor.indexOf('Fixes.Apply()')],
  ['gate off flushes', /if \(!sNgOff\) return false;\s+CctorNotesFlush\(\);/.test(gate)],
  ['off flag set before anything can throw', /sNgOff = NativeGateCore\.Off\(s\);\s+CctorNote\(/.test(gate)],
  ['notice marked told only after Show, then logged', /sNgTries >= 3\) return;\s+sNgTries\+\+;\s+Sims3\.UI\.StyledNotification\.Show\([^\n]*\);\s+sNgTold = true;\s+CctorNote\("native gate: notice shown"\);\s+CctorNotesFlush\(\);/.test(gate)],
  ['gate off returns', /if \(Fixes\.sNgOff\)\s*\{[\s\S]{0,300}?CctorNotesFlush\(\);[^\n]*\n\s*return;/.test(ctor) && ctor.indexOf('if (Fixes.sNgOff)') < ctor.indexOf('Fixes.Apply()')],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log('FAIL shape: ' + n); bad++; }
if (bad) process.exit(1);

const mutants: [string, string, string][] = [
  ['the old pair number', 'kPair = 2;', 'kPair = 1;'],
  ['missing reads ready', '!ask(0) ? kMissing', '!ask(0) ? kReady'],
  ['pair not asked', 'ask(kPair) ? kReady', 'ask(0) ? kReady'],
  ['throw turns the mod off', 'return kNotReady; }', 'return kMissing; }'],
  ['wrong version stays on', ' || state == kWrongVersion', ''],
  ['lines not moved', 'foreach (string line in pending) log.Add(line);', ''],   // the whole loop: an empty body would make pending.Clear() its body (a crash, no kill)
  ['applied list replaced', 'applied as List<object> ?? new', 'new'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (isKilled(name, () => run(once(core, from, to), '-mut'))) killed++;
}
if (killed !== mutants.length) process.exit(1);
console.log(`nativegate shape ok (${shape.length}), mutations killed ${killed}/${mutants.length}`);
