// Offline self-check of the social reply fixes (mods/ts3fixes/src/SocialRulesCore.cs, docs/2023): the household gate,
// the tie weight (EA's Specificity formula without the override), the defined rule order and the desired-commodity
// target rule. Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/socialrules/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'socialrules-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SocialRulesTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SocialRulesCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
