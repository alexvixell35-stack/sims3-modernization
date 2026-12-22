// Offline self-check of the SaveHold token pattern of save-stack group B hooks (docs/1016 section 20).
// Windows (.NET Framework csc).
//   node tools/selftest/savestackb/run.ts
import { execFileSync } from 'node:child_process';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const CSC = 'C:/Windows/Microsoft.NET/Framework/v4.0.30319/csc.exe';
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'savestackb-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SaveStackBTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SaveHold.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
