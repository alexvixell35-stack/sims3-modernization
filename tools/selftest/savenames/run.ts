// Offline self-check of the names of hooked methods in saves (mods/ts3fixes/src/SaveNames.cs + SaveNamesCore.cs, docs/1016 §5):
// both files compiled with small fakes of the game's save reader and writer. Saves are written and read back with the mod and
// with a stand-in game that knows none of our classes. The mutants are marker lines in the two source files:
//   node tools/harness/run-mutants.ts mods/ts3fixes/src/SaveNames.cs --check "node tools/selftest/savenames/run.ts"
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/savenames/run.ts
//   node tools/selftest/savenames/run.ts --mutants   test-side mutants of SaveNames.cs's retired-hook table (the product file keeps
//     no marker for them): each one must make a case of its own name fail; the other checks are left to the plain run
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
// In the game a Precreate or Write stub receives EA's body at the swap; here it calls the fake formatter.
let n = 0, w = 0;
const hooks = readFileSync(join(SRC, 'SaveNames.cs'), 'utf8').replace(/(object PrecreateOrig\([^)]*\) \{ return )null;/g,
  (_, a) => `${a}ScriptCore.${['DelegateFormatter', 'MulticastDelegateFormatter'][n++]}.Ea(reader, pr, type);`)
  .replace(/(public void WriteOrig\(object obj, FastStreamWriter writer, IPersistWriter pw\) \{) \}/g,
  (_, a) => `${a} ${['DelegateFormatter.EaWrite(obj, pw)', 'MulticastDelegateFormatter.EaWrite(obj, writer, pw)'][w++].replace(/^/, 'ScriptCore.')}; }`);
if (n !== 2 || w !== 2) throw new Error(`expected 2 PrecreateOrig and 2 WriteOrig stubs, found ${n} and ${w}`);
const compile = (text: string, tag: string): string => {
  const copy = join(out, `SaveNames.${tag}.cs`), exe = join(out, `savenames-${tag}.exe`);
  writeFileSync(copy, text);
  execFileSync(CSC, ['/nologo', '/optimize+', '/define:SELFTEST', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'SaveNamesTest.cs'), join(import.meta.dirname, 'Fakes.cs'), copy, join(SRC, 'SaveNamesCore.cs'), join(SRC, 'DelegateBind.cs')], { stdio: 'inherit' });
  return exe;
};
if (!process.argv.includes('--mutants')) execFileSync(compile(hooks, 'stubbed'), [], { stdio: 'inherit' });
else {
  // [what, from, to, the case name whose FAIL lines must appear]
  const MUTANTS: [string, string, string, string][] = [
    ['UfFinishActionHook not retired', 'SnRetired(typeof(Sims3.Gameplay.Routing.FollowSubPathRouteAction), "PerformAction", "UfFinishActionHook");', '', 'UfFinishActionHook'],
    ['UfFinishActionHook retired under another name', '"PerformAction", "UfFinishActionHook");', '"PerformAction", "UfFinishHook");', 'UfFinishActionHook'],
    ['UfFinishActionHook retired on another method', 'FollowSubPathRouteAction), "PerformAction", "UfFinishActionHook"', 'FollowSubPathRouteAction), "Perform", "UfFinishActionHook"', 'UfFinishActionHook'],
    ['BurntTileHook not retired', '"GetMoppableLocations", "BurntTileHook");', '"GetMoppableLocations", "BurntTileHook2");', 'BurntTileHook'],
  ];
  const run = (text: string, tag: string): string => { try { return String(execFileSync(compile(text, tag), [], { stdio: 'pipe' })); } catch (e: any) { return String(e.stdout ?? ''); } };
  const fails = (o: string, name: string) => o.split(/\r?\n/).filter(l => l.startsWith(`FAIL ${name}`));
  let bad = 0, killed = 0;
  for (const name of new Set(MUTANTS.map(m => m[3]))) {
    const f = fails(run(hooks, 'stubbed'), name);
    if (f.length) { bad = 1; console.log(`baseline: ${name} fails already: ${f[0]}`); }
  }
  for (const [what, from, to, name] of MUTANTS) {
    if (!hooks.includes(from)) { bad = 1; console.log(`INVALID mutant (source not found): ${what}`); continue; }
    const f = fails(run(hooks.replace(from, to), 'mutant'), name);
    if (f.length) { killed++; console.log(`  KILLED   ${what} (${f.length} checks fail)`); } else { bad = 1; console.log(`  SURVIVED ${what}`); }
  }
  console.log(`savenames mutants: ${killed}/${MUTANTS.length} killed`);
  process.exit(bad);
}
