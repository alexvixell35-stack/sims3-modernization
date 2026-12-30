// Offline self-check of the game-independent rules of the burnttilefloor memo (docs/277 §8.5, mods/ts3fixes/src/BurntTileFloorCore.cs).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/burnttilefloor/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'burnttilefloor-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BurntTileFloorTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BurntTileFloorCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
