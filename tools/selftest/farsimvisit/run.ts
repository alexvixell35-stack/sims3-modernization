// Offline self-check of FS-12's visit caps, draw order, prebuilt set and due table (mods/ts3fixes/src/FarSimVisitCore.cs,
// docs/355 §8.7), with FarSimModel's draw. Windows (.NET Framework csc).
//   node tools/selftest/farsimvisit/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimvisit-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimVisitTest.cs'),
  join(SRC, 'FarSimVisitCore.cs'), join(SRC, 'FarSimModel.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
