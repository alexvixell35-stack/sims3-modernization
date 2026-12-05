// Offline self-check of the game-independent placement rules of the agent step stair_force
// (mods/ts3agent/src/plugin/StairForceCore.cs). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/stairforce/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'stairforce-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'StairForceTest.cs'), join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'StairForceCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
