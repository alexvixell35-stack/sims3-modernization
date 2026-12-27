// Offline self-check of the rules of pickalone and pickaloneno (mods/ts3fixes/src/PickAloneRule.cs, docs/12549). Windows (.NET Framework csc) or TS3_CSC.
//   node tools/selftest/pickalone/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'pickalone-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PickAloneTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PickAloneRule.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
