// Offline self-check of the docs/938 autonomy guard helpers (mods/ts3fixes/src/AutGuardCore.cs): throw memo,
// guard scope, search time buckets, tallies and the pick-histogram distance.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/autguard/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'autguard-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AutGuardTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'AutGuardCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
