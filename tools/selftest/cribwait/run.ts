// Offline self-check of the game-independent rules of cribwait
// (mods/ts3fixes/src/CribWaitCore.cs, docs/703). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/cribwait/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cribwait-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CribWaitTest.cs'), src('CribWaitCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// hand mutants (fix/leadsC-1211): each must turn the self-test red
const core = readFileSync(src('CribWaitCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['emptied crib ends a Sim carrying a child', 'if (!isHold || cribHasChild) return kKeep;', 'if (cribHasChild) return kKeep;'],
  ['crib with a child ends the Hold', 'if (!isHold || cribHasChild) return kKeep;', 'if (!isHold) return kKeep;'],
  ['switch off acts (empty crib)', 'if (!fixOn) return kWould;\n            return inScope ? kEnd', 'return inScope ? kEnd'],
  ['household ends without cribwaithh', 'return inScope ? kEnd : kExempt;', 'return kEnd;'],
  ['no held child tries', 'if (held <= 0 || tried) return kKeep;', 'if (tried) return kKeep;'],
  ['second try per wait', 'if (held <= 0 || tried) return kKeep;', 'if (held <= 0) return kKeep;'],
  ['any NoPath tries', 'if (!noDest && !(noPath && blockerIsHeld)) return kKeep;', 'if (!noDest && !noPath) return kKeep;'],
  ['household tries without cribwaithh', 'return inScope ? kTry : kExempt;', 'return kTry;'],
  ['the waiter counts as held', '&& toddlerOrBelow && !isWaiter;', '&& toddlerOrBelow;'],
  ['a routing posture counts as held', 'containerIsDest && !postureRoutes &&', 'containerIsDest &&'],
  ['an adult counts as held', '&& !postureRoutes && toddlerOrBelow &&', '&& !postureRoutes &&'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const f = from.includes('\n') ? from.replace('\n', core.includes('\r\n') ? '\r\n' : '\n') : from;
  if (core.split(f).length !== 2) { console.log('FAIL mutant anchor missing or not unique: ' + name); process.exit(1); }
  const mf = join(out, 'CribWaitCore.mutant.cs'), me = join(out, 'cribwait-mutant.exe');
  writeFileSync(mf, core.replace(f, to));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, join(import.meta.dirname, 'CribWaitTest.cs'), mf], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`cribwait mutations killed ${killed}/${mutants.length}`);
