// Offline self-check of straycap (mods/ts3fixes/src/StrayCapCore.cs, docs/2051): the cap, spawn-gate, herd, trim, role
// and orphan rules, with EA's behaviour (the herd respawning all horses, a cap of 0 still spawning) as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/straycap/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'straycap-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'StrayCapTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'StrayCapCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
