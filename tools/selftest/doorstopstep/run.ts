// Offline self-check of the game-independent rules of the docs/2009 doorstopstep rules (mods/ts3fixes/src/DoorStopStepCore.cs).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/doorstopstep/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'doorstopstep-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DoorStopStepTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DoorStopStepCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
