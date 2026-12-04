// Offline self-check of firefalsefail's rules (mods/ts3fixes/src/FireFalseFailCore.cs, docs/982). Windows (.NET Framework csc).
//   node tools/selftest/firefalsefail/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'firefalsefail-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FireFalseFailTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FireFalseFailCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
