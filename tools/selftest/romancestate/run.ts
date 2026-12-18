// Offline self-check of romancestate (mods/ts3fixes/src/RomanceStateCore.cs, docs/2083): which romantic pairs get EA's
// romance state, per switch, and when Clean Slate makes one first.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/romancestate/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'romancestate-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RomanceStateTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RomanceStateCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
