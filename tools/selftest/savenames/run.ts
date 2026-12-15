// Offline self-check of the names of hooked methods in saves (mods/ts3fixes/src/SaveNames.cs + SaveNamesCore.cs, docs/1016 §5):
// both files compiled with small fakes of the game's save reader and writer. Saves are written and read back with the mod and
// with a stand-in game that knows none of our classes. The mutants are marker lines in the two source files:
//   node tools/harness/run-mutants.ts mods/ts3fixes/src/SaveNames.cs --check "node tools/selftest/savenames/run.ts"
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/savenames/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
// In the game a Precreate or Write stub receives EA's body at the swap; here it calls the fake formatter.
let n = 0, w = 0;
const hooks = readFileSync(join(SRC, 'SaveNames.cs'), 'utf8').replace(/(object PrecreateOrig\([^)]*\) \{ return )null;/g,
  (_, a) => `${a}ScriptCore.${['DelegateFormatter', 'MulticastDelegateFormatter'][n++]}.Ea(reader, pr, type);`)
  .replace(/(public void WriteOrig\(object obj, FastStreamWriter writer, IPersistWriter pw\) \{) \}/g,
  (_, a) => `${a} ${['DelegateFormatter.EaWrite(obj, pw)', 'MulticastDelegateFormatter.EaWrite(obj, writer, pw)'][w++].replace(/^/, 'ScriptCore.')}; }`);
if (n !== 2 || w !== 2) throw new Error(`expected 2 PrecreateOrig and 2 WriteOrig stubs, found ${n} and ${w}`);
const copy = join(out, 'SaveNames.stubbed.cs');
writeFileSync(copy, hooks);
const exe = join(out, 'savenames-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/define:SELFTEST', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SaveNamesTest.cs'), join(import.meta.dirname, 'Fakes.cs'), copy, join(SRC, 'SaveNamesCore.cs'), join(SRC, 'DelegateBind.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
