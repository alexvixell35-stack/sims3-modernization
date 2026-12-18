// Offline self-check of socialjigmemo (mods/ts3fixes/src/SocialJigMemoCore.cs, docs/2081): keys,
// stored result types, the bound, and a model of the three-step placement loop (same pick with and without the memo).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/socialjigmemo/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'socialjigmemo-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SocialJigMemoTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SocialJigMemoCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
