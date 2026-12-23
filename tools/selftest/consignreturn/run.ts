// Offline self-check of consignreturn (mods/ts3fixes/src/ConsignReturnCore.cs, docs/2099): which consigned items get their interactions back
// after the trip home, and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/consignreturn/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'consignreturn-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ConsignReturnTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ConsignReturnCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
