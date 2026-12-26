// Offline self-check of outfitidxsync (mods/ts3fixes/src/OutfitIdxSyncCore.cs, docs/2110): when the post-CAS outfit info
// is re-read (index == count, EA's own index > count, valid index, pending swap) and the household gate.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/outfitidxsync/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'outfitidxsync-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'OutfitIdxSyncTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'OutfitIdxSyncCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
