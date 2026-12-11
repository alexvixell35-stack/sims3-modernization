// Offline self-check of workoutexit (mods/ts3fixes/src/WorkoutExitCore.cs): bench animation switches bounded in real time.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/workoutexit/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'workoutexit-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'WorkoutExitTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'WorkoutExitCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HhSharedCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PaparazziCooldownCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
