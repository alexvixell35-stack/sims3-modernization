// Offline self-check of cascategoryreset (mods/ts3fixes/src/CasCategoryResetCore.cs, docs/2079): which clicks reset the
// remembered clothing sub-tab, and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/cascategoryreset/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cascategoryreset-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CasCategoryResetTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CasCategoryResetCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
