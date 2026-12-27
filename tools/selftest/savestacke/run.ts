// Offline model of the group E save-stack fixes (CpExitWait, BkRoute, OjsRhHook.WaitHook; docs/1016 section 20) over SaveHold and the real cores.
// Every mutant (-define:MUT1..3) must make the model FAIL.
//   node tools/selftest/savestacke/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const src = ['SaveStackETest.cs'].map(f => join(import.meta.dirname, f)).concat(['SaveHold.cs', 'CrowdPortCore.cs', 'BunkMakeBedCore.cs'].map(f => join(ROOT, 'mods', 'ts3fixes', 'src', f)));
function build(name: string, def?: string) {
  const exe = join(out, name + '.exe');
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', ...(def ? [`/define:${def}`] : []), `/out:${exe}`, ...src], { stdio: 'inherit' });
  return exe;
}
execFileSync(build('savestacke-test'), [], { stdio: 'inherit' });
let bad = 0;
for (const m of ['MUT1', 'MUT2', 'MUT3']) {
  try { execFileSync(build('savestacke-' + m, m), [], { stdio: 'pipe' }); console.log(`mutant ${m} SURVIVED`); bad++; }
  catch { console.log(`mutant ${m} killed`); }
}
if (bad) process.exit(1);
