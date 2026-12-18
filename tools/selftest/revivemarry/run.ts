// Offline self-check of revivemarry (mods/ts3fixes/src/ReviveMarryCore.cs, docs/2090): when Marryable is restored
// and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/revivemarry/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'revivemarry-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ReviveMarryTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ReviveMarryCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
