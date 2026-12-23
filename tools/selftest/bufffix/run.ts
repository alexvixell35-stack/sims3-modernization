// Offline self-check of the buff and moodlet fixes (mods/ts3fixes/src/BuffFixCore.cs, docs/2041): the household gate
// and the pure rule of each of the six fixes, with EA's own paths as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/bufffix/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'bufffix-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BuffFixTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BuffFixCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// Depleted Magic's removal stays EA's when a Sim travels (docs/2041 §6): travelbuffsideeffects must not hook it.
const src = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'BuffFix.cs'), 'utf8');
const hooked = [...src.matchAll(/Patch\(typeof\((Buff\w+)\), "OnRemoval"/g)].map(m => m[1]).sort().join(',');
if (hooked !== 'BuffBotinitusMinorous,BuffPowerNap,BuffWarmed') throw new Error(`bufffix: OnRemoval hooks are ${hooked}, want BuffBotinitusMinorous,BuffPowerNap,BuffWarmed`);
