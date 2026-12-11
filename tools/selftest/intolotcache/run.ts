// Offline self-check of the docs/892 intolotcache rules (mods/ts3fixes/src/IntoLotCacheCore.cs): when Lot.PlanRouteIntoLot's
// entry cache is decided again (front-door change, an entry one Sim's failed plan erased), with hand mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/intolotcache/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'intolotcache-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'IntoLotCacheTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'IntoLotCacheCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
