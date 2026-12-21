// Offline self-check of renobudgetsign (mods/ts3fixes/src/RenoBudgetSignCore.cs, docs/2580): the renovation over-budget test
// uses EA's own AvailableFunds sum (balance + family funds), not EA's delta - balance.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/renobudgetsign/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'renobudgetsign-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RenoBudgetSignTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RenoBudgetSignCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
