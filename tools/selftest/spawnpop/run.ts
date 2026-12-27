// Offline self-check of the spawn and population fixes (mods/ts3fixes/src/SpawnPopCore.cs, docs/2043): the pure rule of
// each of the three fixes, with EA's own formulas as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/spawnpop/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'spawnpop-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SpawnPopTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SpawnPopCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
