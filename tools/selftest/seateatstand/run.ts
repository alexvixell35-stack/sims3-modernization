// Offline self-check of seateatstand (mods/ts3fixes/src/SeatEatStandCore.cs, docs/2077): which seats stand up first,
// which keep EA's code, and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/seateatstand/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'seateatstand-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SeatEatStandTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SeatEatStandCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
