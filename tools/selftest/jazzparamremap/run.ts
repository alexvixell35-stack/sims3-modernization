// Offline self-check of the game-independent rule of jazzparamremap (mods/ts3fixes/src/JazzParamRemapCore.cs, docs/2211):
// the pair table and when a parameter name is swapped. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/jazzparamremap/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'jazzparamremap-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'JazzParamRemapTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'JazzParamRemapCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
