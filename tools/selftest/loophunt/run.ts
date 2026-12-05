// Offline self-check of loophunt wait rules (mods/ts3fixes/src/LoopExitCore.cs, docs/958 §7): hhcreatecap, cleanpetwait and
// babywaitcap end every stuck wait EA never leaves, and leave every wait EA leaves exactly as EA does.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/loophunt/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'loophunt-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LoopExitTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'LoopExitCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
