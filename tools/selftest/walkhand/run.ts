// Offline model of the walk-style hand-over of GoHomeHook / VirtualHomeHook under savestackmap (mods/ts3fixes/src/WalkHandCore.cs,
// WalkHand.cs, docs/1016 §15): the request EA's Run added is released exactly once on every path (normal end, cancel, reset,
// Sim destroyed, a stack mapped or not, a load with the mod or without it), and the walk never changes at the hand-over.
// Mutants: node tools/harness/run-mutants.ts mods/ts3fixes/src/WalkHandCore.cs --check "node tools/selftest/walkhand/run.ts"
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/walkhand/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'walkhand-test.exe');
const src = join(ROOT, 'mods', 'ts3fixes', 'src');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'WalkHandTest.cs'), join(src, 'WalkHandCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
