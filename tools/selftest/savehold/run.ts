// Offline self-check of the SaveHold token pattern the sleeping save hooks use (mods/ts3fixes/src/SaveHold.cs, docs/1016 §20).
//   node tools/selftest/savehold/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'savehold-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SaveHoldTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SaveHold.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PenWaitCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
