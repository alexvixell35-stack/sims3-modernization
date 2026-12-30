// Offline self-check of save_watch's Saver-made save count (mods/ts3agent/src/plugin/WorldView.cs).
// Windows (.NET Framework csc).
//   node tools/selftest/worldview/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'worldview-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'WorldViewTest.cs'), join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'WorldView.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
