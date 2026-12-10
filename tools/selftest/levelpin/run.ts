// Offline self-check of levelpin's rules (mods/ts3fixes/src/LevelPinCore.cs, docs/699). Windows (.NET Framework csc) or TS3_CSC.
//   node tools/selftest/levelpin/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'levelpin-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LevelPinTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'LevelPinCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
