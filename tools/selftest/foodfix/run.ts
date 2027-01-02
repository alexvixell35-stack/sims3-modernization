// Offline self-check of the food fixes (mods/ts3fixes/src/FoodFixCore.cs, docs/2044): the household gate and the pure
// rule of each fix, with EA's own formulas as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/foodfix/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'foodfix-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FoodFixTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FoodFixCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
