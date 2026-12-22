// Offline self-check of fglnmemo and fglnadjroom (mods/ts3fixes/src/FglFamilyCore.cs, docs/931).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/fglfamily/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'fglfamily-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FglFamilyTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FglFamilyCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
