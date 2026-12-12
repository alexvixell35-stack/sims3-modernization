// Offline self-check of the game-independent rules of badspotstep (mods/ts3fixes/src/BadSpotStepCore.cs, docs/2003).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/badspotstep/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'badspotstep-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BadSpotStepTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BadSpotStepCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'DoorStopStepCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
