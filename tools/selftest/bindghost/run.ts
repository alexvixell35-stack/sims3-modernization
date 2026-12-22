// Offline self-check of bindghost (mods/ts3fixes/src/BindGhostCore.cs, docs/5800): when the Return To Grave alarm is removed after
// a bind, when an unplayable urn leaves the Bind Ghost picker, and when EA's species cap refuses a pet bind.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/bindghost/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'bindghost-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BindGhostTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BindGhostCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
