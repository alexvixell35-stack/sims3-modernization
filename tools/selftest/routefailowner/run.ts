// Offline self-check of routefailowner (mods/ts3fixes/src/RouteFailOwnerCore.cs): which blocker key EA route-fail reads.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/routefailowner/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'routefailowner-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RouteFailOwnerTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RouteFailOwnerCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
