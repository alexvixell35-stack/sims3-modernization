// Offline self-check of the game-independent rule of eanamerefs (mods/ts3fixes/src/EaNameRefsCore.cs, docs/2214):
// which effect and sound names are remapped, and when. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/eanamerefs/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'eanamerefs-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'EaNameRefsTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'EaNameRefsCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
