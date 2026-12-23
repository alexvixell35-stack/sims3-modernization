// Offline self-check of the Seasons fixes (mods/ts3fixes/src/SeasonFix1214Core.cs, docs/2045): the household gate and
// the pure rule of each fix, with EA's own code as mutants, and the gift-pile shares under EA's tiers.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/seasonfix1214/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'seasonfix1214-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SeasonFix1214Test.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SeasonFix1214Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
