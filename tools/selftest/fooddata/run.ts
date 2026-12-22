// Offline self-check of the food data and leftovers fixes (mods/ts3fixes/src/FoodDataCore.cs, docs/2049): the world-load
// rule, each data rule and the ingredient pick, with EA's shipped values and rules as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/fooddata/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'fooddata-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FoodDataTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FoodDataCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
