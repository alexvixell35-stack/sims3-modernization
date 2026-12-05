// Offline self-check of the game-independent rules of alarmquitremove
// (mods/ts3fixes/src/AlarmQuitCore.cs, docs/358 §17.7) on a model of the game's alarm managers. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/alarmquit/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'alarmquit-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AlarmQuitTest.cs'), src('AlarmQuitCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
