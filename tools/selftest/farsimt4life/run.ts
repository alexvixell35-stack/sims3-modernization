// Offline self-check of FS-18 (docs/355 §8.9): build spacing, placeholder career drift and the docs/343 E lines of a demote
// and a restore, with mutation cases. Windows (.NET csc).
//   node tools/selftest/farsimt4life/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimt4life-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimT4LifeTest.cs'),
  join(SRC, 'FarSimT4Core.cs'), join(SRC, 'FarSimLiveCore.cs'), join(SRC, 'FarSimModel.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
