// Offline self-check of houseboatnodest's rules (mods/ts3fixes/src/HouseboatNoDestCore.cs, docs/2006): spot, goal set, due and
// cooldown of the log-only dump, with hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/houseboatnodest/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'houseboatnodest-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'HouseboatNoDestTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HouseboatNoDestCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
