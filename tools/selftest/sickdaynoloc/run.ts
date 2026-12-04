// Offline self-check of sickdaynolochh's rules (mods/ts3fixes/src/SickDayNoLocCore.cs, docs/968): which sick calls and
// work-day ends the hooks take over, and EA's caught chance. Windows (.NET Framework csc).
//   node tools/selftest/sickdaynoloc/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'sickdaynoloc-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SickDayNoLocTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SickDayNoLocCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
