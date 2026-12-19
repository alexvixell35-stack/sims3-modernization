// Offline self-check of the gem cut journal record rule (mods/ts3fixes/src/GemCutRecordCore.cs): EA's own formula as the mutant.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/gemcutrecord/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'gemcutrecord-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'GemCutRecordTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'GemCutRecordCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
