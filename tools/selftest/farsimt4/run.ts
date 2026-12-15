// Offline self-check of FS-16's T4 placeholder rules (mods/ts3fixes/src/FarSimT4Core.cs, docs/355 §8.7): eligibility,
// wake first, P4, the save flush, and a mutation (a rebuild that leaves no Sim must count a conflict). Windows (.NET csc).
//   node tools/selftest/farsimt4/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farsimt4-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'FarSimT4Test.cs'),
  join(SRC, 'FarSimT4Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// Order check on the game side (not compiled offline): the demote must take the reserved vehicle off the Sim before the one
// Sim.Destroy, or EA's Sim.Dispose parks or sells it (2026-12-05: two held cars destroyed, the sale pays the active household).
const t4 = readFileSync(join(SRC, 'FarSimT4.cs'), 'utf8').replace(/\r\n/g, '\n');
const clear = t4.indexOf('s.SetReservedVehicle(null);'), destroy = t4.indexOf('s.Destroy();');
if (clear < 0 || destroy < 0 || clear > destroy || t4.indexOf('s.Destroy();', destroy + 1) >= 0) {
  console.error('FAIL farsimt4: FarSimT4.cs must clear the reserved vehicle before its single s.Destroy()');
  process.exit(1);
}
// G3 (docs/handoff/far-gap-fix-1213.md): both flushes drop a placeholder record with no home first; a take or an unreadable one is kept.
const dsv = readFileSync(join(SRC, 'DesimSave.cs'), 'utf8').replace(/\r\n/g, '\n');
for (const [src, part] of [[t4, 'else { Ft4DropHomeLost(); left = sFt4.Flush(sFt4Ops, save,'], [dsv, 'if (sFt4.Count > 0) { Ft4DropHomeLost(); placeholders = sFt4.Flush(sFt4Ops, true, sUhNoPh); }'],
  [t4, '!T4.HomeLost(!sUhNoPh.ContainsKey(id), d.Household != null, DsHome(d) != null)) return false;'], [t4, 'catch (Exception) { return false; }\n            });']] as [string, string][]) {
  if (!src.includes(part)) { console.error('FAIL farsimt4: G3 home-lost drop: ' + part); process.exit(1); }
}
// K4 rest (docs/handoff/cand-review-1213.md): the approach wake rebuilt a record of an evicted household (a take, or a placeholder
// between two flushes). The frame drops such records first, once a second; a take is evicted only when its household is in the bin.
for (const part of ['if (T4.NearMay(us, sFt4LostUs)) { sFt4LostUs = us; Ft4DropHomeLost(); }', '|| d == null || !Ft4Evicted(d)) return false;',
  'return EventCrowdCore.Evicted(d.Household != null, home, !home && EcInBin(d.Household));', 'if (IsPlayerDesc(d)) return false;   // household, selected or unknown scope']) {
  if (!t4.includes(part)) { console.error('FAIL farsimt4: FarSimT4.cs evicted record before the approach wake: ' + part); process.exit(1); }
}
if (t4.indexOf('sFt4LostUs = us; Ft4DropHomeLost(); }') > t4.indexOf('foreach (ulong id in sFt4.Ids())', t4.indexOf('static void Ft4Frame('))) { console.error('FAIL farsimt4: the evicted drop must come before the wake loop of Ft4Frame'); process.exit(1); }
// F4 (docs/handoff/far-household-1212.md): approach wakes go through the one-per-second rule; scope wakes do not.
for (const part of ['bool near = T4.NearMay(us, sFt4NearUs);', 'if (k < 0 || (k == T4.KNear && !near)) continue;', 'if (k == T4.KNear) { near = false; sFt4NearUs = us; }']) {
  if (!t4.includes(part)) { console.error('FAIL farsimt4: FarSimT4.cs approach wake rate limit: ' + part); process.exit(1); }
}
