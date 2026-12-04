// DT-1 offline replay of the far-Sim machine (docs/921, docs/340 §6): the farrec lines a run with ts3fixes farsimrecord
// writes to ts3native.log in, per-Sim and total trace hashes out; 2 runs in recorded order + shuffled Sim order, exit 1 on
// any mismatch. Compiles Replay.cs with mods/ts3fixes/src/FarSimModel.cs + FarSimRecord.cs. Windows (.NET Framework csc).
//   node tools/selftest/farreplay/run.ts                    self-check: synthetic records, a mutant the shuffle must catch
//   node tools/selftest/farreplay/run.ts <ts3native.log> [--shuffle <seed>] [--runs N]
//   node tools/selftest/farreplay/run.ts <save key>.rec ...  a DT-2 record file (ts3native/far, docs/921 §8.4)
// The self-check also replays a synthetic record through RecMachine's replay mode and runs fartrace-pair.ts on the hour lines.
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
if (!args.length) {
  // DT-2 replay mode (docs/921 §8.4): the self-check's run 1 / replayed run 2 hour lines through the pair compare: PASS with every
  // hour compared; the mutant replay (one answer dropped) must not compare every hour
  const pair = (b: string) => {
    try { return { code: 0, out: execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'fartrace-pair.ts'), join(out, 'farreplay-run1.log'), join(out, b)], { encoding: 'utf8' }) }; }
    catch (e: any) { return { code: e.status ?? 1, out: String(e.stdout ?? '') }; }
  };
  const n = (o: string) => +(/(\d+) hours compared/.exec(o)?.[1] ?? -1);
  const r2 = pair('farreplay-run2.log'), mu = pair('farreplay-mutant.log');
  const all = +(/fartrace-pair: (\d+) \//.exec(r2.out)?.[1] ?? -2);  // run 1's hour lines
  const ok = r2.code === 0 && n(r2.out) === all && all > 0 && n(mu.out) >= 0 && n(mu.out) < all;
  console.log(`farreplay: fartrace-pair run 1 / replay ${r2.code === 0 ? 'PASS' : `exit ${r2.code}`} (${n(r2.out)} of ${all} hours compared), mutant ${n(mu.out)} hours compared (exit ${mu.code}): ${ok ? 'PASS' : 'FAIL'}`);
  if (!ok) process.exit(1);
}
