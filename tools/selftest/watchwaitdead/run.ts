// Offline self-check of mods/ts3fixes/src/WatchWaitDeadCore.cs with a mutation review: each hand mutant of the decision
// code must make the check fail. Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/watchwaitdead/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src', 'WatchWaitDeadCore.cs');
const out = join(ROOT, 'build', 'selftest', 'watchwaitdead');
mkdirSync(out, { recursive: true });

function build(mutate?: { from: string; to: string }): number {
  let text = readFileSync(SRC, 'utf8');
  if (mutate) {
    if (!text.includes(mutate.from)) throw new Error(`mutant source not found: ${mutate.from}`);
    text = text.replace(mutate.from, mutate.to);
  }
  const p = join(out, (mutate ? 'm-' : '') + 'WatchWaitDeadCore.cs');
  writeFileSync(p, text);
  const exe = join(out, `watchwaitdead${mutate ? '-mutant' : ''}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'WatchWaitDeadTest.cs'), p], { stdio: 'pipe' });
  try { execFileSync(exe, [], { stdio: mutate ? 'pipe' : 'inherit' }); return 0; } catch { return 1; }
}

let bad = build() === 0 ? 0 : 1;
const mutants: { from: string; to: string; what: string }[] = [
  { from: 'return instrument && !playing && !stopPending && listeners > 0;', to: 'return instrument && !stopPending && listeners > 0;', what: 'InWait: acts while playing' },
  { from: 'return instrument && !playing && !stopPending && listeners > 0;', to: 'return instrument && !playing && listeners > 0;', what: 'InWait: acts in the jam leave wait' },
  { from: 'return instrument && !playing && !stopPending && listeners > 0;', to: 'return instrument && !playing && !stopPending;', what: 'InWait: no listeners counted' },
  { from: 'return instrument && !playing && !stopPending && listeners > 0;', to: 'return !playing && !stopPending && listeners > 0;', what: 'InWait: any interaction' },
  { from: 'if (!watcher) return false;', to: '', what: 'Dead: unknown listener removed' },
  { from: 'return simGone || !queued;', to: 'return simGone;', what: 'Dead: lost watcher kept' },
  { from: 'return simGone || !queued;', to: 'return !queued;', what: 'Dead: destroyed Sim kept' },
  { from: 'return simGone || !queued;', to: 'return true;', what: 'Dead: live watcher removed' },
  { from: 'if (!on) return kWould;', to: '', what: 'Scope: hh acts without the base' },
  { from: 'if (player) return hhOn ? kGo : kNone;', to: '', what: 'Scope: household without hh' },
  { from: 'if (player) return hhOn ? kGo : kNone;', to: 'if (player) return kNone;', what: 'Scope: hh never acts' },
];
let killed = 0;
for (const m of mutants) {
  if (build(m) === 0) { bad = 1; console.log(`SURVIVED mutant: ${m.what}`); } else killed++;
}
console.log(`watchwaitdead: ${killed}/${mutants.length} mutants killed`);
process.exit(bad);
