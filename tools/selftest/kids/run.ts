// Offline self-check of the docs/939 rules (mods/ts3fixes/src/PenWaitCore.cs, FlagWaitCore.cs, ObjFailMemoCore.cs HhCounts, HhSharedCore.cs):
// penwait / penwaithh end every stale-field wait EA never leaves and leave every wait EA leaves exactly as EA does;
// objfailmemohh counts only structural failures and never refuses a non-autonomous search.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/kids/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'kids-test.exe');
const src = join(ROOT, 'mods', 'ts3fixes', 'src');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'KidsTest.cs'), join(src, 'PenWaitCore.cs'), join(src, 'FlagWaitCore.cs'), join(src, 'ObjFailMemoCore.cs'), join(src, 'HhSharedCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
