// Offline self-check of the mourning-Sim reaction skip rule (mods/ts3fixes/src/MournReactCore.cs): EA's instance-vs-definition test as the mutant.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/mournreact/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'mournreact-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'MournReactTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'MournReactCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
