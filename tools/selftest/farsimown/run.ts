// Offline self-check of FS-6 (mods/ts3fixes/src/FarSimOwnCore.cs, docs/340 §6.3, docs/355 §2.3-2.5, §2.9). Windows (.NET Framework csc).
//   node tools/selftest/farsimown/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimown-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarSimOwnTest.cs'), join(SRC, 'FarSimOwnCore.cs'), join(SRC, 'FarSimModel.cs'), join(SRC, 'FarHoldCore.cs'), join(SRC, 'FarSimShadowCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// shape: the game side reads the setting live inside FsExcl (no field, no cache)
const sh = readFileSync(join(SRC, 'FarSimShadow.cs'), 'utf8');
if (!/case FarSimShadowCore\.FSituation: return FarSimOwnCore\.SituationFact\(AutonomyRestrictions\.IsTotallyOffForAllSims, /.test(sh)) { console.log('FAIL shape: FsExcl free-will read'); process.exit(1); }
// mutants of the core: each one alone must make the rules FAIL
if (process.argv.includes('--mutate')) {
  const core = readFileSync(join(SRC, 'FarSimOwnCore.cs'), 'utf8').replace(/\r\n/g, '\n');
  const MUT: [string, string, string][] = [
    ['free will ignored', 'return freeWillOffForAll || situations > 0;', 'return situations > 0;'],
    ['free will only', 'return freeWillOffForAll || situations > 0;', 'return freeWillOffForAll;'],
    ['inverted', 'return freeWillOffForAll || situations > 0;', 'return !freeWillOffForAll || situations > 0;'],
    ['situation > 1', 'return freeWillOffForAll || situations > 0;', 'return freeWillOffForAll || situations > 1;'],
  ];
  let surv = 0;
  for (const [name, a, b] of MUT) {
    if (!core.includes(a)) { console.log('mutant text not found: ' + name); surv++; continue; }
    const c = join(out, 'farsimown-mut.cs'), x = join(out, 'farsimown-mut.exe');
    writeFileSync(c, core.replace(a, b));
    execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${x}`, join(import.meta.dirname, 'FarSimOwnTest.cs'), c, join(SRC, 'FarSimModel.cs'), join(SRC, 'FarHoldCore.cs'), join(SRC, 'FarSimShadowCore.cs')], { stdio: 'ignore' });
    try { execFileSync(x, [], { stdio: 'ignore' }); console.log('SURVIVED: ' + name); surv++; } catch { /* killed */ }
  }
  console.log('farsimown mutation: ' + (MUT.length - surv) + '/' + MUT.length + ' killed');
  if (surv) process.exit(1);
}
