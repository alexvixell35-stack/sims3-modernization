// Offline self-check of the must-load rules of clouded progressive world load (mods/ts3fixes/src/CloudedCore.cs, docs/370).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedcensus/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedcensus-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CloudedCensusTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
