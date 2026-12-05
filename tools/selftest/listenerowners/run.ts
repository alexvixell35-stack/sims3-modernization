// Offline self-check of the listener-owner decisions (mods/ts3fixes/src/ListenerOwnersCore.cs, docs/990 §5d): household gate,
// old-listener drop, task-field restore, stale Medical listener, trait re-add, our hooks dropping dead owners.
// Windows (.NET Framework csc).
//   node tools/selftest/listenerowners/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'listenerowners-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ListenerOwnersTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ListenerOwnersCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
