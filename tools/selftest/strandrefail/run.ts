// Offline self-check of strandrefail (mods/ts3fixes/src/StrandRefailCore.cs): a stranded start proven by
// no-path plans to 3 goals apart from one spot, grace, move and window resets, success clears, bounded table;
// seen arm (SeenScope, MayArm: one EA stuck-check arming per 180 sim-minutes).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/strandrefail/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'strandrefail-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'StrandRefailTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'StrandRefailCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
