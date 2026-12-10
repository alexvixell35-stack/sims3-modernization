// Offline self-check of the fireclip rules (mods/ts3fixes/src/FireClipCore.cs, docs/629): when a failed put-out is
// the fix's case, scope, the grace, the order of the places and the last-resort snap point.
// Windows (.NET Framework csc); Linux with TS3_CSC set (csc-shim).
//   node tools/selftest/fireclip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'fireclip-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FireClipTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FireClipCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
