// Offline self-check of the festival-lot clouding rules (mods/ts3fixes/src/CloudedFestivalCore.cs, docs/370 §164): EA's season
// pick, the kick test, the window with lead and midnight wrap, the hold / due / replay decisions. Windows (.NET Framework csc).
//   node tools/selftest/festivalcloud/run.ts        (coverage + mutation: node tools/selftest/festivalcloud/covmut.ts)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'festivalcloud-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FestivalCloudTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedFestivalCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
