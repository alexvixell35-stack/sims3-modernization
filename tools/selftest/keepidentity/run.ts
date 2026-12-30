// Offline self-check of the keep identity (docs/370 sec. 56.5): CloudedCore helpers over a model of a keep lot's page-in (rabbit
// hole, role giver, generic kept object), core mutants, and the managed / native sites pinned by text (game DLLs not loadable here).
// The native half (ClKeptAdd / ClKeptLive / ClGateAct) is asserted in native/ts3native/clouded-test.h (build.cmd selftest).
//   node tools/selftest/keepidentity/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'KeepIdentityTest.cs');
const deps = [join(SRC, 'UnloadDesimCore.cs'), join(SRC, 'CloudedRhLiveCore.cs')];
const build = (core: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core, ...deps], { stdio });
const corePath = join(SRC, 'CloudedCore.cs');
const exe = join(out, 'keepidentity-test.exe');
build(corePath, exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

let fails = 0;
const must = (ok: boolean, what: string) => { if (!ok) { fails++; console.log('FAIL ' + what); } };
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8');
const native = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded.cpp'), 'utf8');
const ntest = readFileSync(join(ROOT, 'native', 'ts3native', 'clouded-test.h'), 'utf8');
// managed sites
must(/bool kept = keeps && CloudedIc\.IsKept\(lot\.LotId, g\.ObjectId\.Value\);/.test(born), 'CbSpawns asks the identity set');
must(/if \(!CloudedCore\.SpawnCandidate\(CloudedCore\.Has\(h, CloudedCore\.kRuleEnsure\) \|\| CloudedCore\.Has\(h, CloudedCore\.kRuleEng\), kept\)\) continue;/.test(born), 'CbSpawns filters by SpawnCandidate');
must(/int nk = CloudedCore\.BesideKept\(n, CloudedIc\.KeptOn\(id\)\);/.test(born) && /KeepBeside\(nk, e\.Count/.test(born) && /int hidden = nk - e\.Count/.test(born), 'CbClearEnsure counts beside the kept objects');
must(/CloudedCore\.KeptHint\(sp\.Count, CloudedIc\.KeptOn\(id\), CloudedIc\.LotCount/.test(born), 'CbSpawnHint counts kept objects in the hint');
must(/if \(CbKeptIdAssert\(id, g\.ObjectId, "late"\)\) return false;/.test(born), 'late spawn guard');
must(/!CbKeptIdAssert\(id, o, "settle"\)/.test(born), 'kept-settle never moves a kept object');
must(/spKept\.FindAll\(g => !jigs\.ContainsKey\(g\.ObjectId\.Value\) && !CbKeptIdAssert\(id, g\.ObjectId, "note"\)\)/.test(born), 'kept note guard');
must(/PatchCounters\(\)\[6246\]\+\+;/.test(born) && /PatchCounters\(\)\[6245\]\+\+;/.test(born), 'counters 6245 / 6246');
must(!/" kept=" \+ \(st\.Count - ok\)/.test(born), 'mark diag no longer prints census count minus cloud list');
// every kept kind: the rabbit hole is a kept kind again (both bugs fixed at the source)
must(/if \(g is RabbitHole \|\| g is Sims3\.Gameplay\.Abstracts\.RabbitHoleDoorJig\)/.test(born) && /return "rabbit hole";/.test(born) && /KeepRoleKind\(CbKeepSetsOn\(\), g is Sims3\.Gameplay\.Interfaces\.IRoleGiver/.test(born), 'rabbit hole and role giver are kept kinds');   // merge 1208z: CbKeepKind returns the kind name
// native sites
must(!/\(int\)g_clSet\[k\]\.count - ClCloudCount\(id\)/.test(native), 'page-in no longer derives kept from row count minus cloud list');
must(/const int kept = keeps && before > 0 \? \(rck >= 0 \? rck : ClKeptOn\(lot, id\)\) : 0;/.test(native), 'page-in kept = identity count live on the lot');   // merge 1208z: a §217.6 keep re-cloud names its own count
must(/if \(g_clGate == 1 && !act && obj\) ClKeptAdd\(g_clGateLot, id\);/.test(native), 'born keep load records each kept object');
must(/const bool kept = g_clGate == 2 && !clouds && !live && \(g_clKeptFull \|\| ClKept\(g_clGateLot, id\)\);/.test(native) && /act = ClGateAct\(g_clGate, clouds, live, kept\);/.test(native), 'page-in twin rule by identity / live / full');   // merge 1208z: 4-arg gate (§219.3)
must(/if \(op == 12\) return ClKept\(/.test(native) && /if \(op == 13\) return ClKeptOn\(ClFindLot\(id\), id\);/.test(native), 'Mark ops 12 / 13');
must(/CL_IC_VERSION = (1[3-9]|2[0-9]),/.test(native) && /Version\(\) >= 12/.test(born) && /if \(op == 14\)/.test(native), 'IC version 13+ native (14: rabbit-hole ops 15 / 16 and the carry-save icall, merge 1212; 15: carry-save lot format); managed keep ops floor 12 (Mark op 14 is the hbsail H0 probe)');
must(/ClKeptReset\(\)[;,]/.test(native) && /ClKeptReset\(\);/.test(ntest), 'identity reset at quit, asserted in the native selftest');
must(/ClGateAct\(2, true, false, false\) == 0/.test(ntest) && /ClKeptLive\(lot, live, 5\)/.test(ntest), 'native selftest covers the gate and the live count');

const core = readFileSync(corePath, 'utf8');
const mutants: [string, string, string][] = [
  ['kept object is a spawn (bug 1)', 'return !ensureOrPond && !keptId;', 'return !ensureOrPond;'],
  ['ensure objects are spawns', 'return !ensureOrPond && !keptId;', 'return !keptId;'],
  ['beside = raw count', 'return kept <= 0 ? objects : kept >= objects ? 0 : objects - kept;', 'return objects;'],
  ['beside may go negative (bug 2)', 'return kept <= 0 ? objects : kept >= objects ? 0 : objects - kept;', 'return objects - kept;'],
  ['beside clamps to zero always', 'return kept <= 0 ? objects : kept >= objects ? 0 : objects - kept;', 'return kept <= 0 ? objects : 0;'],
  ['hint without kept', 'return spawns > 0 && kept >= 0 && spawns + kept == lotCount ? spawns + kept : -1;', 'return spawns > 0 && spawns == lotCount ? spawns : -1;'],
  ['hint takes negative kept', 'return spawns > 0 && kept >= 0 && spawns + kept == lotCount ? spawns + kept : -1;', 'return spawns > 0 && spawns + kept == lotCount ? spawns + kept : -1;'],
  ['hint with no spawn', 'return spawns > 0 && kept >= 0 && spawns + kept == lotCount ? spawns + kept : -1;', 'return kept >= 0 && spawns + kept == lotCount ? spawns + kept : -1;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { must(false, `mutant "${name}": source text not found`); continue; }
  const mp = join(out, 'keepidentity-mutant.cs'), mx = join(out, 'keepidentity-mutant.exe');
  writeFileSync(mp, core.replace(from, to));
  let dead = false;
  try { build(mp, mx, 'ignore'); execFileSync(mx, [], { stdio: 'ignore' }); } catch { dead = true; }
  if (dead) killed++; else must(false, `mutant "${name}" survived`);
}
console.log(`keepidentity: mutants ${killed}/${mutants.length} killed, pins ${fails === 0 ? 'ok' : fails + ' FAIL'}`);
process.exit(fails ? 1 : 0);
