// Offline self-check of the per-step guard of Fixes.Apply (docs/12318): tools/setup/step-guard.ts on a small Fixes.cs, compiled with
// the real StepGuard.cs and run; the same source without the guard as the control; coverage of the real Fixes.cs; and the test
// tool's reading of the log (tools/harness/step-fails.ts).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/stepguard/run.ts
// check for the mutants: --check "node tools/selftest/stepguard/run.ts"
import assert from 'node:assert/strict';
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { guardSteps } from '../../setup/step-guard.ts';
import { ownFails, reproSwitches, stepFails } from '../../harness/step-fails.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const FIX = `using System; using System.Collections.Generic;
namespace Ts3Fixes { public static partial class Fixes {
        public static void Apply()
        {
            if (AppDomain.CurrentDomain.GetData("ts3fixes.applied") != null) return;
            AppDomain.CurrentDomain.SetData("ts3fixes.applied", new List<object>());
            A();   // a note; with ApplyNot(); and a "quote
            B(delegate { if (true) { Ran("in B"); } }); C(";}");
            Boom();
            int n = 2;
            if (n == 2) { Ran("if"); Boom(); Ran("never"); }
            else Ran("else");
            n = 3;
            for (int i = 0; i < n; i++) Ran("loop" + i);
            /* Boom(); */ Inner();
            try { Boom(); } catch (Exception) { Ran("own catch"); }
            D(n);
        }
        internal static void ApplyTuned(string when)
        {
            A(); Boom(); C(when); if (when == "reset") Reset(); D(1);
        }
        internal static List<object> AppliedLog() { return (List<object>)AppDomain.CurrentDomain.GetData("ts3fixes.applied"); }
        static void Ran(string s) { Console.Write(s + " "); }
        static void A() { Ran("A"); }
        static void B(Action a) { a(); }
        static void C(string s) { Ran("C" + s); }
        static void D(int n) { Ran("D" + n); }
        static void Boom() { throw new ArgumentException("no\\nsuch method"); }
        static void Inner() { try { Boom(); } catch (Exception e) { throw new TypeLoadException("outer", e); } }
        static void Reset() { throw new Sims3.SimIFace.ResetException(); }
} }
`;
const MAIN = `using System; using Ts3Fixes;
namespace Sims3.SimIFace { public class ResetException : Exception { } }
public static class P { static void T(string n, Action a) { try { a(); } catch (Exception e) { Console.Write("THROWN " + e.GetType().Name); } Console.WriteLine(); }
  public static void Main() { T("", delegate { Fixes.Apply(); }); T("", delegate { Fixes.ApplyTuned("t"); }); T("", delegate { Fixes.ApplyTuned("reset"); });
    foreach (object o in Fixes.AppliedLog()) Console.WriteLine(o); } }
`;
const main = join(out, 'StepGuardMain.cs'); writeFileSync(main, MAIN);
const run = (name: string, text: string): string[] => {
  const cs = join(out, `${name}.cs`), exe = join(out, `${name}.exe`);
  writeFileSync(cs, text);
  execFileSync(CSC, ['/nologo', '/langversion:5', '/optimize+', `/out:${exe}`, cs, main, join(SRC, 'StepGuard.cs')], { stdio: ['ignore', 'pipe', 'pipe'] });
  return execFileSync(exe, [], { encoding: 'utf8' }).toString().trimEnd().split(/\r?\n/).map(l => l.trimEnd());
};
const g = guardSteps(FIX, 'C:/src/Fixes.cs');
const got = run('StepGuardOn', g.text), ctl = run('StepGuardOff', FIX);
assert.equal(ctl[0], 'A in B C;} THROWN ArgumentException', 'control: without the guard the first throw ends Apply');
assert.equal(got[0], 'A in B C;} if loop0 loop1 loop2 own catch D3', 'the steps before and after ran, in order; a block fails as one step');
assert.equal(got[1], 'A Ct D1', 'ApplyTuned too');
assert.equal(got[2], 'A Creset THROWN ResetException', 'a task reset goes on to EA');
const log = got.slice(3);
assert.deepEqual(log.map(l => /^Fixes\.(\w+): step failed \(Fixes\.cs line (\d+), the later steps ran\): (\w+)/.exec(l)?.slice(1, 4).join(' ')),
  ['Boom 9 ArgumentException', 'Block 11 ArgumentException', 'Inner 15 TypeLoadException', 'Boom 21 ArgumentException', 'Boom 21 ArgumentException']);
assert.match(log[2], /TypeLoadException: outer .*<- ArgumentException: no such method/, 'inner exception, on one line');

// line numbers: a compiler error in the copy names the source file and its line
assert.equal(g.text.split('\n').length, FIX.split('\n').length + 1);
const broken = guardSteps(FIX.replace('D(n);', 'D(nope);'), 'C:/src/Fixes.cs');
let msg = ''; try { run('StepGuardErr', broken.text); } catch (e: any) { msg = `${e.stdout ?? ''}${e.stderr ?? ''}`; }
assert.match(msg, /Fixes\.cs\(17,\d+\): error CS0103/, `compiler error line: ${msg.slice(0, 300)}`);

// the real file: every line that calls Apply* or Patch in the two methods is a guarded step, order unchanged, only text added
const real = readFileSync(join(SRC, 'Fixes.cs'), 'utf8'), rg = guardSteps(real, 'x'), lines = real.split('\n');
const a = lines.findIndex(l => l.includes('static void Apply()')), z = lines.findIndex((l, i) => i > a && /^ {8}static void TunedLog\(/.test(l));
assert.ok(a > 0 && z > a, 'Apply / TunedLog found');
const want: number[] = []; lines.slice(a, z).forEach((l, i) => { if (/^\s+(Apply\w+|Patch)\(/.test(l)) want.push(a + i + 1); });
assert.ok(want.length > 600, `${want.length} step lines`);
const at = rg.steps.map(s => s.line), missing = want.filter(n => !at.includes(n));
assert.deepEqual(missing, [], 'lines of Apply / ApplyTuned without a guard');
assert.deepEqual(rg.bare, [], 'calls that are no plain step');
assert.deepEqual(at, [...at].sort((x, y) => x - y), 'order');
const undo = rg.text.replace(/^#line .*\n/, '').replace(/try \{ (.*?) \} catch \(System\.Exception stepGuardE\) \{ if \(StepFailed\("[\w.]+", \d+, stepGuardE\)\) throw; \}/gs, '$1');
assert.equal(undo, real, 'without the guards the copy is the source, byte for byte');
// a branch that adds a plain line is covered by itself
assert.ok(guardSteps(real.replace('            PatchCounters();\n', '            PatchCounters();\n            ApplyBrandNew();  // x\n'), 'x').steps.some(s => s.name === 'ApplyBrandNew'));

// build-fixes.ts compiles the copy
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
assert.ok(bf.includes("compile(src, dll, [], { 'Fixes.cs': guardedCs });") && bf.includes('.map(f => instead[f] ?? f)'), 'build-fixes.ts compiles the guarded copy');

// the test tool
const f = (step: string) => `Fixes.${step}: step failed (Fixes.cs line ${rg.steps.find(s => s.name === step)!.line}, the later steps ran): X: y`;
const cast = f('ApplyCastFill'), stop = 'Fixes.Apply stopped: X: y';
assert.deepEqual(stepFails(['GoHome.Run: ok', cast, stop, 'tuned: x on: y patched']), [cast, stop]);
assert.deepEqual(stepFails(undefined), []);
assert.deepEqual(ownFails([cast], ['castfill'], SRC), [cast]);
assert.deepEqual(ownFails([cast], ['queuewake'], SRC), [], 'another fix failed: the verdict stands');
assert.deepEqual(ownFails([f('ApplyQueueWake')], ['queuewake'], SRC).length, 1, 'ApplyTuned step');
assert.deepEqual(ownFails([stop], ['queuewake'], SRC), [stop]);
assert.deepEqual(ownFails(['Fixes.ApplyGone: step failed (Fixes.cs line 1, x): X'], ['queuewake'], SRC).length, 1, 'unknown step: no verdict');
assert.deepEqual(reproSwitches({ steps: [{ cmd: 'patches', args: { a: true } }, { cmd: 'x', args: { no: 1 } }], cleanup: [{ cmd: 'patches', args: { b: false } }] }, 'c=true'), ['c', 'a', 'b']);
const rp = readFileSync(join(ROOT, 'tools', 'harness', 'repro.ts'), 'utf8');
assert.ok(rp.indexOf('if (ownFailed.length)') > 0 && rp.indexOf('if (ownFailed.length)') < rp.indexOf('const native = async'), 'repro.ts stops before the steps');
console.log(`stepguard: ok (${rg.steps.length} steps of Apply and ApplyTuned guarded)`);
