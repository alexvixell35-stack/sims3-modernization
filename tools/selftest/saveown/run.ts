// Offline self-check of the queue swap around EA's save write (mods/ts3fixes/src/SaveOwnCore.cs) and of its place in the
// save barrier. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/saveown/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'saveown-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
if (!/raw = delegate \{ SoOut\(\); try \{ return inner\(\); \} finally \{ SoBack\(\); \} \};/.test(readFileSync(src('CloudedSaveBarrier.cs'), 'utf8')))
  throw new Error('saveown: CloudedSaveBarrier.cs no longer wraps the EA write in SoOut and a finally SoBack');
// Rodney 2026-12-28: no household, selected or unknown-scope exemption here; a clouded lot's trip is left out and logged.
// SaveOwn.cs needs game types, so its cases (bind before the drop, priority and cancel flag, switch) are source checks.
const own = readFileSync(src('SaveOwn.cs'), 'utf8').replace(/\/\/.*$/gm, '');
if (/IsPlayerSim|HouseholdExempt|HhExempt|IsSelectable|SelectedActor/.test(own)) throw new Error('saveown: SaveOwn.cs exempts some Sims');
if (!/RhHhBind\(job\.OwnerDescription\);\s*if \(RhHhParkedOcc\(job\)\)\s*\{\s*if \(SoLotIsOut\(job\)\)/.test(own)) throw new Error('saveown: SaveOwn.cs no longer binds before the lot-out drop');
for (const need of ['{ sSoLotOut++; return SaveOwnCore.LeaveOut; }', 'i.SetPriority(w.GetPriority());', 'i.CancellableByPlayer = w.CancellableByPlayer;', 'if (!ShortcutOn("saveown"))', 'if (sSoTaken.Count > 0 || left > 0 || sSoKept > 0) DiagLine("save-own: out="', '" kept=" + sSoKept'])
  if (!own.includes(need)) throw new Error('saveown: SaveOwn.cs lost ' + need);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SaveOwnTest.cs'), src('SaveOwnCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
