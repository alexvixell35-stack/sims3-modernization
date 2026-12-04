// Offline self-check of FS-6 (mods/ts3fixes/src/FarSimOwnCore.cs, docs/340 §6.3, docs/355 §2.3-2.5, §2.9). Windows (.NET Framework csc).
//   node tools/selftest/farsimown/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimown-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarSimOwnTest.cs'), join(SRC, 'FarSimOwnCore.cs'), join(SRC, 'FarSimModel.cs'), join(SRC, 'FarHoldCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
