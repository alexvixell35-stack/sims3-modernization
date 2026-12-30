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
  join(SRC, 'FarSimT4Core.cs'), join(SRC, 'UnloadDesimCore.cs'), join(SRC, 'CloudedCore.cs')], { stdio: 'inherit' });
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
// A failed rebuild is claimed on every path (wake, flush, save): Ft4Ops.Lost has the claim and the reinstate, the save does not call it odd.
const lost = t4.slice(t4.indexOf('public void Lost(ulong id)'), t4.indexOf('public void Forget(ulong id)'));
for (const [src, part] of [[lost, 'DsClaim(d, null);'], [lost, 'r.Lost = true;'], [lost, 'UdReinstateLater(d, d.LotHome);'], [dsv, 'FarSimT4Core.OddAtSave(lost, d != null && (home == null ||'],
  [dsv, 'if (lotOut) noSpot = true; else at = c.At;']] as [string, string][]) {
  if (!src.includes(part)) { console.error('FAIL farsimt4: lost rebuild claim: ' + part); process.exit(1); }
}
if (t4.split('DsClaim(d, null);').length !== 2) { console.error('FAIL farsimt4: one claim site in FarSimT4.cs (Ft4Ops.Lost)'); process.exit(1); }
// A demote that threw (rules: DemoteThrew in the core test): the game side asks whether the Sim goes, then gives back through UdUndo.
if (!/bool going = d\.CreatedSim != s \|\| DsDoomed\(d\);[\s\S]*?if \(sFt4\.DemoteThrew\(id, going, sFt4Ops\)\)[^\n]*\n\s*\{\n\s*sUdFading\[s\] = [^\n]*\n\s*UdUndo\(s, "demote threw "/.test(t4)) { console.error('FAIL farsimt4: Ft4Demote catch must undo a demote whose Sim stays'); process.exit(1); }
// The Sim a demote destroyed keeps CreatedSim until the next script tick: the core's Going rule needs DsDoomed, and the demote itself wakes nothing.
if (!/public bool Going\(ulong id\) \{[^\n]*&& DsDoomed\(d\); \}/.test(t4) || t4.slice(t4.indexOf('static void Ft4Demote('), t4.indexOf('static void Ft4Counters(')).includes('Ft4Wake(')) { console.error('FAIL farsimt4: a wake in the tick of the demote must keep the record'); process.exit(1); }
// One Sim that throws must not end the frame: both loops of Ft4Frame skip a resting id and catch per id; a demote that threw rests too.
const frame = t4.slice(t4.indexOf('static void Ft4Frame('), t4.indexOf('static T4.Facts Ft4Facts('));
for (const [loop, what] of [['sFt4', 'wake'], ['Fp', 'park']])
  if (!new RegExp('foreach \\(ulong id in ' + loop + '\\.Ids\\(\\)\\)\\n( +)\\{\\n +if \\(sFt4\\.Skips\\(id, us\\)\\) continue;\\n +try\\n[\\s\\S]*?catch \\(Exception e\\) \\{ Ft4Threw\\("' + what + '", id, us, e\\); \\}[^\\n]*\\n\\1\\}\\n').test(frame)) { console.error('FAIL farsimt4: Ft4Frame must catch per id: ' + what); process.exit(1); }
if (!t4.includes('sFt4.Errors++; sFt4.Threw(id, us);') || !t4.includes('if (!going) sFt4.Threw(id, CbNowUs());')) { console.error('FAIL farsimt4: an id that threw must rest'); process.exit(1); }
// K4 rest (docs/handoff/cand-review-1213.md): the approach wake rebuilt a record of an evicted household (a take, or a placeholder
// between two flushes). The frame drops such records first, once a second; a take is evicted only when its household is in the bin.
for (const part of ['if (T4.NearMay(us, sFt4LostUs)) { sFt4LostUs = us; Ft4DropHomeLost(); UhStale(us); }', '|| d == null || !Ft4Evicted(d)) return false;',
  'return EventCrowdCore.Evicted(d.Household != null, home, !home && EcInBin(d.Household));', 'if (IsPlayerDesc(d)) return false;   // household, selected or unknown scope']) {
  if (!t4.includes(part)) { console.error('FAIL farsimt4: FarSimT4.cs evicted record before the approach wake: ' + part); process.exit(1); }
}
if (t4.indexOf('sFt4LostUs = us; Ft4DropHomeLost(); UhStale(us); }') > t4.indexOf('foreach (ulong id in sFt4.Ids())', t4.indexOf('static void Ft4Frame('))) { console.error('FAIL farsimt4: the evicted drop must come before the wake loop of Ft4Frame'); process.exit(1); }
// F4 (docs/handoff/far-household-1212.md): approach wakes go through the one-per-second rule; scope wakes do not.
for (const part of ['bool near = T4.NearMay(us, sFt4NearUs);', 'if (k < 0 || (k == T4.KNear && !near)) continue;', 'if (k == T4.KNear) { near = false; sFt4NearUs = us; }']) {
  if (!t4.includes(part)) { console.error('FAIL farsimt4: FarSimT4.cs approach wake rate limit: ' + part); process.exit(1); }
}
// proof line: clouding takes kept through a flush reach the log without the ds trace
if (!t4.includes('flush (unloaddesimfarsave)"; ShortcutLog(l); DiagLine(l); }')) { console.error('FAIL farsimt4: FarSimT4.cs unloaddesimfarsave proof line'); process.exit(1); }
