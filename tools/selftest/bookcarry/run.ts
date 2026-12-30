// Offline self-check of the decision of bookcarry (mods/ts3fixes/src/BookCarryCore.cs): when Book.StopUsingBook
// dropped the carry state machine.
// Windows (.NET Framework csc).
//   node tools/selftest/bookcarry/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, mkdtempSync, rmSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const base = join(ROOT, 'build', 'selftest');
mkdirSync(base, { recursive: true });
// own folder per run: two selftest-all runs at once (agents, a game job) shared one fixed exe path and failed on the locked file
const out = mkdtempSync(join(base, 'bookcarry-'));
const exe = join(out, 'bookcarry-test.exe');
try {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'BookCarryTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BookCarryCore.cs')], { stdio: 'inherit' });
  execFileSync(exe, [], { stdio: 'inherit' });
} finally {
  rmSync(out, { recursive: true, force: true });
}
