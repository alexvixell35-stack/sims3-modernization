// Offline self-check of the game-independent rules of docs/910 (mods/ts3fixes/src/SmoothCore.cs): taxiwarm, servicewarm, shorememo.
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/smooth2/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'smooth2-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'Smooth2Test.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SmoothCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
