// Offline self-check of showstagerelease and npcshowautonomy (mods/ts3fixes/src/EpCareerCore.cs, docs/973).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/epcareer/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'epcareer-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'EpCareerTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'EpCareerCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
