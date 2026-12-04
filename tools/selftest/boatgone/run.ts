// Offline self-check of the game-independent rule of boatgone (mods/ts3fixes/src/BoatGoneCore.cs, docs/974 §2).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/boatgone/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'boatgone-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BoatGoneTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BoatGoneCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
