// Offline self-check of invitemeetall (mods/ts3fixes/src/InviteMeetAllCore.cs, docs/2128): when a waiting "Meet at"
// situation is moved to its meet-up when the caller arrives, and the switches.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/invitemeetall/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'invitemeetall-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'InviteMeetAllTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'InviteMeetAllCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
