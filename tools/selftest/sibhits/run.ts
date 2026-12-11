// Offline self-check of the sibling-hit decisions (mods/ts3fixes/src/SibHitsCore.cs, docs/967): household gate, TV disc
// listener drop, fryer target skip, lineswitchaio switch choice and tracking.
// Windows (.NET Framework csc); on Linux through csc-shim with TS3_CSC set.
//   node tools/selftest/sibhits/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'sibhits-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SibHitsTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SibHitsCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
