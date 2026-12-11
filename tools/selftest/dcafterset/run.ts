// Offline self-check of dreamcleanup's woken-node step (mods/ts3fixes/src/DcWokeCore.cs, docs/896): same nodes and order as
// the old per-node List.Contains rule, on random lists; reference identity even for an Equals override.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/dcafterset/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'dcafterset-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DcWokeTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DcWokeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
