// Offline self-check of the leftover EA fixes (mods/ts3fixes/src/LeftoversCore.cs, docs/2033): the household gate and
// the traitlearnempty rule, with EA's own else-if chain as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/leftovers/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'leftovers-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LeftoversTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'LeftoversCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
