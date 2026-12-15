// Offline self-check of FS-8 (mods/ts3fixes/src/FarHoldSimCore.cs, docs/340 §6.3, docs/355 §8.2). Windows (.NET Framework csc).
//   node tools/selftest/farholdsim/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farholdsim-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarHoldSimTest.cs'), join(SRC, 'FarHoldSimCore.cs'), join(SRC, 'FarHoldCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
