// Offline self-check of FS-11's near detector and spread queue (mods/ts3fixes/src/FarSimRingCore.cs, docs/355 §2), with the
// far-Sim machine and FS-6's clamp for the sweep. Windows (.NET Framework csc).
//   node tools/selftest/farsimring/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimring-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimRingTest.cs'),
  join(SRC, 'FarSimRingCore.cs'), join(SRC, 'FarSimOwnCore.cs'), join(SRC, 'FarSimModel.cs'), join(SRC, 'FarHoldCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
