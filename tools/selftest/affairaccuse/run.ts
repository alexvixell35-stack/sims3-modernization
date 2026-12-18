// Offline self-check of affairaccuse (mods/ts3fixes/src/AffairAccuseCore.cs, docs/2084): when the accuse listener
// runs EA's body, hides a stale mark, parks, and which auto flag is cleared.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/affairaccuse/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'affairaccuse-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AffairAccuseTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'AffairAccuseCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
