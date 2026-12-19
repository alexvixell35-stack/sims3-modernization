// Offline self-check of hospitalexactcost (mods/ts3fixes/src/HospitalExactCostCore.cs, docs/2105): the hospital charge rule for
// therapy and shots, and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/hospitalexactcost/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'hospitalexactcost-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'HospitalExactCostTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HospitalExactCostCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
