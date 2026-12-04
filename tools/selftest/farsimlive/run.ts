// Offline self-check of FS-9 (mods/ts3fixes/src/FarSimLiveCore.cs with FarSimModel.cs; docs/340 §6.3, docs/345 §4.2, §6.4). Windows (.NET Framework csc).
//   node tools/selftest/farsimlive/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimlive-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarSimLiveTest.cs'), join(SRC, 'FarSimLiveCore.cs'), join(SRC, 'FarSimModel.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
