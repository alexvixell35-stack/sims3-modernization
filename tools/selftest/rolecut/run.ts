// Offline self-check of rolecut (mods/ts3fixes/src/RoleCutCore.cs, docs/12130): a role Sim's next plan to its
// workplace gets the longer limit once per 6 sim-hours, never another plan.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/rolecut/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'rolecut-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RoleCutTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RoleCutCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
