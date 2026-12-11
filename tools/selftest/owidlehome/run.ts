// Offline self-check of owidlehome (mods/ts3fixes/src/OwIdleHomeCore.cs, docs/903): only Overwatch's "Stationary" reset of
// an NPC idle at home is skipped; every other suffix, state or scope keeps Overwatch's reset.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/owidlehome/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'owidlehome-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'OwIdleHomeTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'OwIdleHomeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
