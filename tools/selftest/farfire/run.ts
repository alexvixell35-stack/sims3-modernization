// Offline self-check of the FO-11 fire model (mods/ts3fixes/src/FarObjFire.cs, docs/358 §18), with a mutation case. Windows (.NET Framework csc).
//   node tools/selftest/farfire/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farfire-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarFireTest.cs'),
  ...['FarObjFire.cs', 'FarObjClasses.cs', 'FarObjApply.cs', 'FarObjModel.cs', 'FarHoldCore.cs', 'FarSeedCore.cs'].map(f => join(SRC, f))], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
