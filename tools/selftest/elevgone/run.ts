// Offline self-check of the game-independent rules of the docs/996 left-over elevator state and kept-cancel rules (mods/ts3fixes/src/ElevGoneCore.cs).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/elevgone/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'elevgone-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ElevGoneTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ElevGoneCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
