// Offline self-check of the household cleanup rules (mods/ts3fixes/src/HhCleanupCore.cs, docs/588 B10 §13).
// Windows (.NET Framework csc).
//   node tools/selftest/hhcleanup/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'hhcleanup-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', `/out:${exe}`,
  join(import.meta.dirname, 'HhCleanupTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HhCleanupCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
