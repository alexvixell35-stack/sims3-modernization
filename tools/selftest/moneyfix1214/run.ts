// Offline self-check of designerfunds (mods/ts3fixes/src/MoneyFix1214Core.cs, docs/2047): the renovation funds
// rules against EA's ChangeBalance, with EA's own formulas as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/moneyfix1214/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'moneyfix1214-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'MoneyFix1214Test.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'MoneyFix1214Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
