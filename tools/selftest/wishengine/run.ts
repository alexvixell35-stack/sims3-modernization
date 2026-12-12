// Offline self-check of the game-independent rules of the wish engine fixes
// (mods/ts3fixes/src/WishEngineCore.cs, docs/924). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/wishengine/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'wishengine-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'WishEngineTest.cs'), src('WishEngineCore.cs'),
  join(import.meta.dirname, 'WishDispatchTest.cs'), join(import.meta.dirname, 'WishDispatchLiveTest.cs'), src('WishDispatchCore.cs'),
  join(import.meta.dirname, 'WishUpdateTaskTest.cs'), src('WishUpdateTaskCore.cs'),
  join(import.meta.dirname, 'WishM7CensusTest.cs'), src('WishM7CensusCore.cs'),
  join(import.meta.dirname, 'WishSharedShadowTest.cs'), src('WishSharedShadowCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
