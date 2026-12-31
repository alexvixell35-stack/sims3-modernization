// Offline self-check of the travel fixes (mods/ts3fixes/src/TravelFix1214Core.cs, docs/2052): the pure rule of each
// fix, with EA's own behaviour as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/travelfix1214/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'travelfix1214-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'TravelFix1214Test.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'TravelFix1214Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
