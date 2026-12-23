// Offline self-check of the game-independent rule of lockeyremap (mods/ts3fixes/src/LocKeyRemapCore.cs, docs/2202):
// the key table and when a missing key is swapped. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/lockeyremap/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'lockeyremap-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LocKeyRemapTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'LocKeyRemapCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
