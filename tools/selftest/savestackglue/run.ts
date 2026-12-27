// Offline self-check of the hooks that give a save the game's own form of a stack (mods/ts3fixes/src/SaveStackHooks.cs with
// SaveStackMapCore.cs and SaveNamesCore.cs, docs/1016 §9), against stand-ins for the game's task writer in their own assembly.
// The mutants are marker lines in SaveStackHooks.cs:
//   node tools/harness/run-mutants.ts mods/ts3fixes/src/SaveStackHooks.cs --check "node tools/selftest/savestackglue/run.ts"
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/savestackglue/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
// In the game a stub receives the game's body at the swap; here it calls the stand-in.
let hooks = readFileSync(join(SRC, 'SaveStackHooks.cs'), 'utf8');
const bodies: [RegExp, string][] = [
  [/(void WriteOrig\([^)]*\) \{) \}/, '$1 EaWrite(writer, pw); }'],
  [/(bool ContextOrig\([^)]*\) \{) [^}]*\}/, '$1 return TaskControl.GetTaskContext(id, methodsOnly, out c); }'],
  [/(object ValueOrig\([^)]*\) \{) [^}]*\}/, '$1 return TaskControl.GetFieldValue(id, r); }'],
  [/(bool ResolveOrig\([^)]*\) \{) [^}]*\}/, '$1 return TaskControl.ResolveFieldReference(id, ref r); }'],
];
for (const [re, to] of bodies) {
  if (!re.test(hooks)) throw new Error(`stub not found: ${re}`);
  hooks = hooks.replace(re, to);
}
const copy = join(out, 'SaveStackHooks.stubbed.cs');
writeFileSync(copy, hooks);
// The other hook on a Write: what SaveNames.cs does with one delegate, taken from the source. Its stub gets the game's body.
const names = readFileSync(join(SRC, 'SaveNames.cs'), 'utf8').replaceAll('\r\n', '\n');
const part = (re: RegExp) => { const m = names.match(re); if (!m) throw new Error(`not found in SaveNames.cs: ${re}`); return m[0]; };
const one = part(/ {8}public class SnOneHook\n[\s\S]*?\n {12}\}\n/)
  .replace(/(void WriteOrig\([^)]*\) \{) \}/, '$1 pw.WriteReference(((Delegate)obj).Target); pw.WriteReference(((Delegate)obj).Method); }');
if (!one.includes('pw.WriteReference(((Delegate)obj).Method)')) throw new Error('SnOneHook.WriteOrig not found');
const snCopy = join(out, 'SnOneHook.stubbed.cs');
writeFileSync(snCopy, `using System; using System.Reflection; using ScriptCore; using Sims3.SimIFace;
namespace Ts3Fixes { public static partial class Fixes {
${one}        }
${part(/ {8}static MethodInfo SnForSave\(MethodInfo m\)\n[\s\S]*?\n {8}\}\n/)}} }\n`);
// The order of installation: names, then stacks, both before the probe that compiles the serializer.
const calls = [...readFileSync(join(SRC, 'Fixes.cs'), 'utf8').matchAll(/^\s*(?:\w+\(\); )?(ApplySaveNames|ApplySaveStacks|ApplyCachedReflection)\(\);/gm)].map(m => m[0].trim()).join(' ');
if (calls !== 'ApplySaveNames(); ApplySaveStacks(); ApplyCachedReflection();') throw new Error(`order of installation in Fixes.cs: ${calls}`);
const dll = join(out, 'savestackglue-game.dll');
const exe = join(out, 'savestackglue-test.exe');
const opts = ['/nologo', '/optimize+', '/define:SELFTEST', '/nowarn:649', '/platform:x86', '/langversion:5'];
execFileSync(CSC, [...opts, '/target:library', `/out:${dll}`, join(import.meta.dirname, 'Game.cs')], { stdio: 'inherit' });
execFileSync(CSC, [...opts, `/r:${dll}`, `/out:${exe}`, join(import.meta.dirname, 'SaveStackGlueTest.cs'), copy, snCopy,
  join(SRC, 'SaveStackMapCore.cs'), join(SRC, 'SaveNamesCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
