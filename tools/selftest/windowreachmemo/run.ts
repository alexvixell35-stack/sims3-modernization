// Offline self-check of windowreachmemo (mods/ts3fixes/src/WindowReachMemoCore.cs, docs/714).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/windowreachmemo/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'windowreachmemo-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'WindowReachMemoTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'WindowReachMemoCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
