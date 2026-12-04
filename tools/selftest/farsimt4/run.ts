// Offline self-check of FS-16's T4 placeholder rules (mods/ts3fixes/src/FarSimT4Core.cs, docs/355 §8.7): eligibility,
// wake first, P4, the save flush, and a mutation (a rebuild that leaves no Sim must count a conflict). Windows (.NET csc).
//   node tools/selftest/farsimt4/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimt4-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimT4Test.cs'),
  join(SRC, 'FarSimT4Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
