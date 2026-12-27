// Offline self-check of the decision which stack frames a save gets (mods/ts3fixes/src/SaveStackMapCore.cs, docs/1016 §9): shapes,
// every reason for "as today", and random stacks against a small model of the game's load check. Mutants are marker lines in the core:
//   node tools/harness/run-mutants.ts mods/ts3fixes/src/SaveStackMapCore.cs --check "node tools/selftest/savestackmap/run.ts"
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/savestackmap/run.ts [seeds]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'savestackmap-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/nowarn:649', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SaveStackMapTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SaveStackMapCore.cs')], { stdio: 'inherit' });
execFileSync(exe, process.argv.slice(2), { stdio: 'inherit' });
