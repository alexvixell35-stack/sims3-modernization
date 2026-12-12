// Offline self-check of the game-independent rules of slotwait
// (mods/ts3fixes/src/SlotWaitCore.cs, docs/703 §8). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/slotwait/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'slotwait-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SlotWaitTest.cs'), src('SlotWaitCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// hand mutants: each must turn the self-test red
const core = readFileSync(src('SlotWaitCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['no end read still acts', 'if (!hasEnd || endToGoal', 'if (endToGoal'],
  ['end near the goal acts', '|| endToGoal <= kDestRadius ||', '||'],
  ['strict radius flipped', 'endToGoal <= kDestRadius', 'endToGoal < kDestRadius - 0.05f'],
  ['nobody on the slot acts', '|| occupants <= 0) return kKeep;', ') return kKeep;'],
  ['switch off acts', 'if (!fixOn) return kWould;\n            return inScope ? kUse', 'return inScope ? kUse'],
  ['household acts without slotwaithh', 'return inScope ? kUse : kExempt;', 'return kUse;'],
  ['kept end used when off', 'if (keptEnd && fixOn && inScope) return 1;', 'if (keptEnd && inScope) return 1;'],
  ['kept end used for household without slotwaithh', 'if (keptEnd && fixOn && inScope) return 1;', 'if (keptEnd && fixOn) return 1;'],
  ['kept end over a good plan', 'if (planOk && planEndRead) return 0;\n            if (keptEnd && fixOn && inScope) return 1;', 'if (keptEnd && fixOn && inScope) return 1;\n            if (planOk && planEndRead) return 0;'],
  ['end checked when off', 'return fixOn && inScope;', 'return inScope;'],
  ['end checked for household without slotwaithh', 'return fixOn && inScope;', 'return fixOn;'],
  ['unread plan end used', 'if (planOk && planEndRead) return 0;', 'if (planOk) return 0;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const nl = core.includes('\r\n') ? '\r\n' : '\n';
  const f = from.split('\n').join(nl), t = to.split('\n').join(nl);
  if (core.split(f).length !== 2) { console.log('FAIL mutant anchor missing or not unique: ' + name); process.exit(1); }
  const mf = join(out, 'SlotWaitCore.mutant.cs'), me = join(out, 'slotwait-mutant.exe');
  writeFileSync(mf, core.replace(f, t));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, join(import.meta.dirname, 'SlotWaitTest.cs'), mf], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`slotwait mutations killed ${killed}/${mutants.length}`);
