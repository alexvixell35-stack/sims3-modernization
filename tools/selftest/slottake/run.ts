// Offline self-check of slot_take pick and count rules (mods/ts3agent/src/plugin/SlotTakeCore.cs). Windows (.NET Framework csc).
//   node tools/selftest/slottake/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'slottake-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SlotTakeTest.cs'), join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'SlotTakeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
