// DT-1 offline replay of the far-Sim machine (docs/920, docs/340 §6): the farrec lines a run with ts3fixes farsimrecord
// writes to ts3native.log in, per-Sim and total trace hashes out; 2 runs in recorded order + shuffled Sim order, exit 1 on
// any mismatch. Compiles Replay.cs with mods/ts3fixes/src/FarSimModel.cs + FarSimRecord.cs. Windows (.NET Framework csc).
//   node tools/selftest/farreplay/run.ts                    self-check: synthetic records, a mutant the shuffle must catch
//   node tools/selftest/farreplay/run.ts <ts3native.log> [--shuffle <seed>] [--runs N]
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farreplay.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'Replay.cs'),
  join(SRC, 'FarSimModel.cs'), join(SRC, 'FarSimRecord.cs')], { stdio: 'inherit' });
const args = process.argv.slice(2);
try {
  execFileSync(exe, args.length ? args : ['--self-check'], { stdio: 'inherit' });
} catch (e: any) {
  process.exit(typeof e.status === 'number' ? e.status : 1);
}
