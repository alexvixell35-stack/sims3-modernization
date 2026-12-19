// Offline self-check of the pet save after chess rule (mods/ts3fixes/src/PetSaveChessCore.cs): EA's Init as the mutant.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/petsavechess/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'petsavechess-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PetSaveChessTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PetSaveChessCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
