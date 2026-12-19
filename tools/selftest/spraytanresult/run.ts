// Offline self-check of spraytanresult (mods/ts3fixes/src/SprayTanResultCore.cs, docs/1027): when the Day Spa spray tan's
// result notice is skipped, and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/spraytanresult/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'spraytanresult-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SprayTanResultTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SprayTanResultCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
