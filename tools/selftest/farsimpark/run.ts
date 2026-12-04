// Offline self-check of FS-7 (mods/ts3fixes/src/FarSimParkCore.cs, docs/340 §6.3, docs/355 §3-4). Windows (.NET Framework csc).
//   node tools/selftest/farsimpark/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimpark-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarSimParkTest.cs'), join(SRC, 'FarSimParkCore.cs'), join(SRC, 'FarSimOwnCore.cs'), join(SRC, 'FarSimModel.cs'), join(SRC, 'FarHoldCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
