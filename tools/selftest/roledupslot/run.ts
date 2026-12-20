// Offline self-check of roledupslot (mods/ts3fixes/src/RoleDupSlotCore.cs, docs/2241): which Role keeps a giver's
// slot, and what happens to the others. Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/roledupslot/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'roledupslot-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RoleDupSlotTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RoleDupSlotCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
