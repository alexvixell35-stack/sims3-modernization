// Offline self-check of the game-independent rules of inusesweep
// (mods/ts3fixes/src/InUseSweepCore.cs, docs/961). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/inusesweep/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'inusesweep-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'InUseSweepTest.cs'), src('InUseSweepCore.cs'), src('InUseDirectCore.cs'), src('HhSharedCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// game side: release only for a Sim with no interaction (guarded EA adds), coffin skipped, version checked
const game = readFileSync(src('InUseSweep.cs'), 'utf8');
if (!game.includes('!forced && IusActing(s)') || !game.includes('InUseSweepCore.SkipType(o.GetType().Name)') || !game.includes('InUseSweepCore.Retaken(old.Ver, ver)'))
  throw new Error('inusesweep: the sweep must require an idle Sim, skip deliberate holds and compare the use list version');
// a part (seat, bed) keeps no trace of when it was taken, so the sweep must not release it
if (/SetContainedSim\(null|PartDataList/.test(game.replace(/\/\/.*/g, ''))) throw new Error('inusesweep: part holds are EA\'s');
if (!/users == null \|\| sIusListVersion == null \? -1/.test(game)) throw new Error('inusesweep: an unreadable version must read as -1');
