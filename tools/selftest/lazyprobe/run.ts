// Offline self-check of the lazyprobe aggregation and budget (mods/ts3fixes/src/LazyProbeCore.cs, LZ-1 of docs/340,
// docs/920): sampler cycle, far table, MB range, far hits per family, report lines. Windows (.NET Framework csc).
//   node tools/selftest/lazyprobe/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'lazyprobe-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LazyProbeTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'LazyProbeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
