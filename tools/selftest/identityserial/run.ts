// Offline self-check of IdentitySerialCore (mods/ts3fixes/src/IdentitySerialCore.cs): instance keys that cannot collide,
// and the objfailmemo / paparazzicooldown memos keyed by them.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/identityserial/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'identityserial-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'IdentitySerialTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'IdentitySerialCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ObjFailMemoCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PaparazziCooldownCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
