// Offline self-check of the chance-scale fixes (mods/ts3fixes/src/MathScanCore.cs, docs/2028): the household gate and
// the pure rules, with EA's own rolls on the shipped tuning values as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/mathscan/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'mathscan-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'MathScanTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'MathScanCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
