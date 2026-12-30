// Offline self-check of the NRaas compat shim decisions (mods/ts3fixes/src/NraasCompatCore.cs, docs/386 L2-L4) and their
// CompatResolve rows (CompatResolveCore.cs). No NRaas code. Windows (.NET Framework csc).
//   node tools/selftest/nraascompat/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'nraascompat');
mkdirSync(out, { recursive: true });
const exe = join(out, 'nraascompat-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'NraasCompatTest.cs'),
  join(SRC, 'NraasCompatCore.cs'), join(SRC, 'CompatResolveCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
