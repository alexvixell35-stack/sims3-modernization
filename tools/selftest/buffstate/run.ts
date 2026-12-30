// Offline self-check of buffstate's per-Sim tables (mods/ts3fixes/src/BuffSharedStateCore.cs): entries of removed Sims are
// dropped in the hourly pass, live and unreadable Sims stay; mutants of the core must fail; the glue is pinned by text
// (the game DLLs are not loadable here). Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/buffstate/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'BuffStateTest.cs');
// a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
const run = (core: string, exe: string, quiet: boolean): boolean => {
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core], { stdio: quiet ? 'ignore' : 'inherit' });
  return testPasses(exe, quiet ? '-mut' : '', 60000);
};
let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const corePath = join(SRC, 'BuffSharedStateCore.cs');
const core = readFileSync(corePath, 'utf8').replace(/\r\n/g, '\n').replace(/^ *\/\/ mutant:.*\n/gm, '');   // LF anchors; a marker line is no code
must(run(corePath, join(out, 'buffstate-test.exe'), false), 'scenarios on the real core');
const mutants: [string, string, string][] = [
  ['removed Sims never dropped', 'foreach (K k in dead) table.Remove(k);', ''],
  ['every Sim dropped', 'if (g) { if (dead == null)', 'if (true) { if (dead == null)'],
  ['unreadable Sim dropped', 'catch (Exception) { g = false; }', 'catch (Exception) { g = true; }'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const m = join(out, 'buffstate-mutant.cs');
  if (isKilled(name, () => { writeFileSync(m, once(core, from, to)); return run(m, join(out, 'buffstate-mutant.exe'), true); })) killed++; else fails++;
}
console.log(`buffstate mutants killed ${killed}/${mutants.length}`);
const bs = readFileSync(join(SRC, 'BuffSharedState.cs'), 'utf8');
must(/static void BuffStatePass\(\)\s*\{\s*if \(!ShortcutOn\("buffstate"\)\) return;\s*BsDropGone\(\);/.test(bs), 'the hourly pass drops removed Sims first, also when the Downtrodden patch is missing');
for (const t of ['sBsVoodoo', 'sBsDragon', 'sBsHyp', 'sBsQueasy'])
  must(bs.includes(`BuffSharedStateCore.DropGone(${t}, sBsGone)`), `${t} drops removed Sims`);
must(bs.includes('static readonly Predicate<Sim> sBsGone = delegate (Sim s) { return s == null || s.HasBeenDestroyed; };'), 'gone = destroyed, nothing else');
console.log(fails === 0 ? 'buffstate: OK' : `buffstate: ${fails} FAIL`);
process.exit(fails === 0 ? 0 : 1);
