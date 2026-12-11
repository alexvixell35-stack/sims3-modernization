// Offline self-check of the docs/698 frontdoornull rule (mods/ts3fixes/src/FrontDoorNullCore.cs): when EA's
// calculated front-door search found no door and the null may be cached.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/frontdoornull/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'frontdoornull-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FrontDoorNullTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FrontDoorNullCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
