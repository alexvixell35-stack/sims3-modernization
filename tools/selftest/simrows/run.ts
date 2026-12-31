// Offline self-check of the managed row store (mods/ts3fixes/src/SimRowsCore.cs, SimRows.cs). Windows (.NET Framework csc).
//   node tools/selftest/simrows/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const SRC = join(resolve(import.meta.dirname, '..', '..', '..'), 'mods', 'ts3fixes', 'src');
const out = resolve(import.meta.dirname, '..', '..', '..', 'build', 'selftest');
mkdirSync(out, { recursive: true });
const src = (f: string) => readFileSync(join(SRC, f), 'latin1').replace(/\r/g, '');
const test = join(import.meta.dirname, 'SimRowsTest.cs');
const run = (core: string, exe: string, stdio: 'inherit' | 'ignore') => {
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core], { stdio });
  execFileSync(exe, [], { stdio });
};
run(join(SRC, 'SimRowsCore.cs'), join(out, 'simrows-test.exe'), 'inherit');

const wired: [string, string][] = [
  ['PlayedHouseholds.cs', 'try { RowsOpened(sPlayedStoreReady); }'],
  ['PlayedHouseholds.cs', 'sRows.Quit();'],
  ['PlayedHouseholds.cs', 'try { RowsSave(); }'],
  ['LostSim.cs', 'sRows.Noted(sLsTravel, sLsMoving);'],
];
let bad = 0;
for (const [f, a] of wired) if (!src(f).includes(a)) { bad++; console.log(`FAIL ${f}: ${a}`); }

const mutants: [string, string][] = [
  ['if (stored && !string.IsNullOrEmpty(world))', 'if (!string.IsNullOrEmpty(world))'],
  ['travelling && !moving ? "1" : "0"', 'travelling ? "1" : "0"'],
  ['if (mSent || mWorld == null', 'if (mWorld == null'],
  ['mWorld == null || mKeep == null', 'mWorld == null'],
  ['mReady = Done(', 'mReady = true; Done('],
  ['mSent = mReady = false;', 'mReady = false;'],
  ['return mSend(line) && mAsk(0);', 'mSend(line); return mAsk(0);'],
  ['owner.Length > 15', 'owner.Length > 16'],
  ["|| c == '-')) return false;", "|| c == '-' || c == ' ')) return false;"],
  ['return mReady && Done("rowsave");', 'return Done("rowsave");'],
  ['|| (values != null && values.Length > kVals)', ''],
  ['|| !mSend("rowget " + owner + " " + key)) return RowState.NotReady;', ') return RowState.NotReady; mSend("rowget " + owner + " " + key);'],
  ['if (!mAsk(0)) return RowState.Missing;', ''],
  ['got != key || n > kVals', 'n > kVals'],
  ['got != key || n > kVals', 'got != key'],
  ['if (!mAsk(0)) return RowState.Damaged;', ''],
  ['if (!mSend("rowat " + owner + " " + i)) return null;', 'mSend("rowat " + owner + " " + i);'],
  ['b < 64', 'b < 63'],
];
const mutated = join(out, 'SimRowsCore.mutant.cs');
let killed = 0;
for (const [a, b] of mutants) {
  const t = src('SimRowsCore.cs');
  if (!t.includes(a)) { console.log(`FAIL mutant text gone: ${a}`); continue; }
  writeFileSync(mutated, t.replace(a, b));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${join(out, 'simrows-mutant.exe')}`, test, mutated], { stdio: 'ignore' });
  try { execFileSync(join(out, 'simrows-mutant.exe'), [], { stdio: 'ignore' }); console.log(`FAIL mutant lives: ${a}`); } catch { killed++; }
}
console.log(`simrows mutants killed ${killed}/${mutants.length}`);
process.exit(bad || killed < mutants.length ? 1 : 0);
