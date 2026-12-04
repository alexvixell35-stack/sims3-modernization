// Offline self-check of FS-17 (mods/ts3fixes/src/FarSimT4Core.cs, docs/355 §8.8): the Instantiate caller classifier
// (stack type names only) and the "foreign build" wake, with mutation cases. Windows (.NET csc).
//   node tools/selftest/farsimrebuild/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimrebuild-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimRebuildTest.cs'),
  join(SRC, 'FarSimT4Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
