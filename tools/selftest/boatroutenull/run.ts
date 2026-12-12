// Offline self-check of boatroutenull's rules (mods/ts3fixes/src/BoatRouteNullCore.cs): a disposed boat's entry answer
// and the NullReferenceException answered false (BoatRouteNull.cs, docs/2007 §1), with hand mutants.
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/boatroutenull/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'boatroutenull-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BoatRouteNullTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BoatRouteNullCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
