// Offline self-check of the inventory put-away floor fallback rule (mods/ts3fixes/src/InvPutDownFloorCore.cs, docs/2176).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/invputdownfloor/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'invputdownfloor-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'InvPutDownFloorTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'InvPutDownFloorCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
