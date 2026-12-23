// Offline self-check of the docs/12111 error text rules (mods/ts3fixes/src/ErrTextCore.cs).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/errtext/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'errtext-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ErrTextTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ErrTextCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
