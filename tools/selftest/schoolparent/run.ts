// Offline self-check of the school and parenting fixes (mods/ts3fixes/src/SchoolParentCore.cs, docs/2046): the household
// gate and the pure rule of each of the six fixes, with EA's own formulas as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/schoolparent/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'schoolparent-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SchoolParentTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SchoolParentCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
