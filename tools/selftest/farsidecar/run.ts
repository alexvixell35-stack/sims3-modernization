// Offline self-check of the far sidecar world block and history ring (mods/ts3fixes/src/FarSidecarCore.cs, docs/343, docs/358 §10). Windows (.NET Framework csc).
//   node tools/selftest/farsidecar/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsidecar-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarSidecarTest.cs'), join(SRC, 'FarSidecarCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
