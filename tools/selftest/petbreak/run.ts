// Offline self-check of who pet_break refuses (mods/ts3agent/src/plugin/PetBreakRules.cs).
// Windows (.NET Framework csc).
//   node tools/selftest/petbreak/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'petbreak-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PetBreakTest.cs'), join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'PetBreakRules.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
