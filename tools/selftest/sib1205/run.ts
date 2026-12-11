// Offline self-check of the game-independent rules of portalbeamgone, waterjumpgone, watchfirefail and sibstalehh
// (mods/ts3fixes/src/Sib1205Core.cs, docs/982). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/sib1205/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'sib1205-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'Sib1205Test.cs'), src('Sib1205Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
