// Offline self-check of the game-independent rules of the docs/705 rules (mods/ts3fixes/src/LaneHolderPushCore.cs).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/laneholderpush/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'laneholderpush-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LaneHolderPushTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'LaneHolderPushCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
