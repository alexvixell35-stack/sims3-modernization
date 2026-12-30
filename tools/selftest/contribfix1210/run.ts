// Offline self-check of the 2026-12-10 contributor-PR fixes (FixGateCore, plus the retargeted autonomyfailcooldown and
// situwatch checks) with a mutation review: each mutant of the changed decision code must make its check fail.
//   node tools/selftest/contribfix1210/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { spawn } from 'node:child_process';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'contribfix1210');
mkdirSync(out, { recursive: true });

const suites: Record<string, { test: string; cores: string[] }> = {
  gate: { test: join(import.meta.dirname, 'FixGateTest.cs'), cores: ['FixGateCore.cs'] },
  afc: { test: join(ROOT, 'tools', 'selftest', 'autonomyfailcooldown', 'AutonomyFailCooldownTest.cs'), cores: ['AutonomyFailCooldownCore.cs'] },
  inuse: { test: join(ROOT, 'tools', 'selftest', 'inusesweep', 'InUseSweepTest.cs'), cores: ['InUseSweepCore.cs', 'InUseDirectCore.cs', 'HhSharedCore.cs'] },
  pask: { test: join(ROOT, 'tools', 'selftest', 'portalask', 'PortalAskTest.cs'), cores: ['PortalAskCore.cs'] },
  fgl: { test: join(ROOT, 'tools', 'selftest', 'fglfamily', 'FglFamilyTest.cs'), cores: ['FglFamilyCore.cs'] },
  bath: { test: join(ROOT, 'tools', 'selftest', 'bathtwin', 'BathTwinTest.cs'), cores: ['BathTwinCore.cs'] },
  epc: { test: join(ROOT, 'tools', 'selftest', 'epcareer', 'EpCareerTest.cs'), cores: ['EpCareerCore.cs'] },
  car2: { test: join(ROOT, 'tools', 'selftest', 'career2', 'Career2Test.cs'), cores: ['Career2Core.cs'] },
  sib: { test: join(ROOT, 'tools', 'selftest', 'sibhits', 'SibHitsTest.cs'), cores: ['SibHitsCore.cs'] },
  sib12: { test: join(ROOT, 'tools', 'selftest', 'sib1205', 'Sib1205Test.cs'), cores: ['Sib1205Core.cs'] },
  sch: { test: join(ROOT, 'tools', 'selftest', 'stairchain', 'StairChainTest.cs'), cores: ['StairChainCore.cs'] },
  snr: { test: join(ROOT, 'tools', 'selftest', 'stairnear', 'StairNearTest.cs'), cores: ['StairNearCore.cs'] },
  stab: { test: join(ROOT, 'tools', 'selftest', 'stab1205', 'Stab1205Test.cs'), cores: ['Stab1205Core.cs'] },
  lst: { test: join(ROOT, 'tools', 'selftest', 'linestale', 'LineStaleTest.cs'), cores: ['LineStaleCore.cs'] },
  situ: { test: join(ROOT, 'tools', 'selftest', 'situwatch', 'SituWatchTest.cs'), cores: ['SituWatchCore.cs'] },
};

// the mutants run in SHARDS child processes (--shard=k): one csc per mutant in turn went past the 120 s limit under load
const SHARDS = 4;
const shard = process.argv.find(a => a.startsWith('--shard='))?.slice(8);

function build(suite: string, mutate?: { file: string; from: string; to: string }): number {
  const s = suites[suite];
  const files = [s.test];
  for (const c of s.cores) {
    let text = readFileSync(join(SRC, c), 'utf8');
    if (mutate && mutate.file === c) {
      if (!text.includes(mutate.from)) throw new Error(`mutant source not found in ${c}: ${mutate.from}`);
      text = text.replace(mutate.from, mutate.to);
    }
    const p = join(out, (mutate ? `m${shard}-` : '') + c);
    writeFileSync(p, text);
    files.push(p);
  }
  const exe = join(out, `${suite}${mutate ? `-mutant${shard}` : ''}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, ...files], { stdio: 'pipe' });
  try { execFileSync(exe, [], { stdio: mutate ? 'pipe' : 'inherit' }); return 0; } catch { return 1; }
}

let bad = 0;
if (shard === undefined) for (const s of Object.keys(suites)) if (build(s) !== 0) bad++;

const mutants: { suite: string; file: string; from: string; to: string; what: string }[] = [
  { suite: 'gate', file: 'FixGateCore.cs', from: 'switchOn && !exempt', to: 'switchOn && exempt', what: 'Cap: household check inverted (#901/#908)' },
  { suite: 'gate', file: 'FixGateCore.cs', from: 'switchOn && !exempt', to: 'switchOn', what: 'Cap: household check dropped (#901/#908)' },
  { suite: 'gate', file: 'FixGateCore.cs', from: 'switchOn && !exempt', to: '!exempt', what: 'Cap: switch ignored' },
  { suite: 'gate', file: 'FixGateCore.cs', from: 'switchOn && !exempt', to: 'switchOn || !exempt', what: 'Cap: and -> or' },
  { suite: 'gate', file: 'FixGateCore.cs', from: 'catch (System.Exception) { if (onError != null) onError(); return false; }', to: 'catch (System.Exception) { throw; }', what: 'Guard: exception escapes (#857)' },
  { suite: 'gate', file: 'FixGateCore.cs', from: 'catch (System.Exception) { if (onError != null) onError(); return false; }', to: 'catch (System.Exception) { return false; }', what: 'Guard: error not counted' },
  { suite: 'gate', file: 'FixGateCore.cs', from: 'catch (System.Exception) { if (onError != null) onError(); return false; }', to: 'catch (System.Exception) { if (onError != null) onError(); return true; }', what: 'Guard: failure reported as success' },
  { suite: 'afc', file: 'AutonomyFailCooldownCore.cs', from: 'if (household) return on ? kRefuseHh : kWouldHh;', to: 'if (household) return kWouldHh;', what: 'Verdict: household never refused again (docs/1024 skip applies to all)' },
  { suite: 'afc', file: 'AutonomyFailCooldownCore.cs', from: 'if (household) return on ? kRefuseHh : kWouldHh;', to: 'if (household) return on ? kRefuse : kWouldHh;', what: 'Verdict: household refusal not counted apart (docs/1024)' },
  { suite: 'situ', file: 'SituWatchCore.cs', from: 'return d == kAct && keySimIsPlayer ? kStop : d;', to: 'return d;', what: 'Guard: player key Sim acted on (#917)' },
  { suite: 'situ', file: 'SituWatchCore.cs', from: 'return d == kAct && keySimIsPlayer ? kStop : d;', to: 'return d == kAct && !keySimIsPlayer ? kStop : d;', what: 'Guard: inverted (#917)' },
  { suite: 'situ', file: 'SituWatchCore.cs', from: 'return d == kAct && keySimIsPlayer ? kStop : d;', to: 'return keySimIsPlayer ? kStop : d;', what: 'Guard: also drops wait/idle (#917)' },
  { suite: 'inuse', file: 'InUseDirectCore.cs', from: 'return isKeep || queuedTeleport || otherField;', to: 'return isKeep || queuedTeleport;', what: 'TileHeld: other interaction field ignored (#918)' },
  { suite: 'inuse', file: 'InUseDirectCore.cs', from: 'return isKeep || queuedTeleport || otherField;', to: 'return queuedTeleport || otherField;', what: 'TileHeld: keep tile ignored (#918)' },
  { suite: 'inuse', file: 'InUseDirectCore.cs', from: 'return isKeep || queuedTeleport || otherField;', to: 'return isKeep || otherField;', what: 'TileHeld: queued teleport ignored (#918)' },
  { suite: 'pask', file: 'PortalAskCore.cs', from: 'return onWorker ? playerSim : householdExempt;', to: 'return householdExempt;', what: 'ExemptFor: worker asks HouseholdExempt (#923)' },
  { suite: 'pask', file: 'PortalAskCore.cs', from: 'return onWorker ? playerSim : householdExempt;', to: 'return playerSim;', what: 'ExemptFor: sim thread ignores HouseholdExempt (#923)' },
  { suite: 'pask', file: 'PortalAskCore.cs', from: 'return onWorker ? playerSim : householdExempt;', to: 'return onWorker ? false : householdExempt;', what: 'ExemptFor: worker never exempt (#923)' },
  { suite: 'fgl', file: 'FglFamilyCore.cs', from: 'return kAnywhere | (s & kOutdoors);', to: 'return kAnywhere;', what: 'AnywhereFallback: Outdoors dropped (#911)' },
  { suite: 'fgl', file: 'FglFamilyCore.cs', from: 'return kAnywhere | (s & kOutdoors);', to: 'return kAnywhere | s;', what: 'AnywhereFallback: every flag kept (#911)' },
  { suite: 'fgl', file: 'FglFamilyCore.cs', from: 'return kAnywhere | (s & kOutdoors);', to: 'return kAnywhere | (s & kIndoors);', what: 'AnywhereFallback: wrong flag (#911)' },
  { suite: 'bath', file: 'BathTwinCore.cs', from: 'return !inLockedRoom;', to: 'return inLockedRoom;', what: 'Candidate: inverted (#914)' },
  { suite: 'bath', file: 'BathTwinCore.cs', from: 'return !inLockedRoom;', to: 'return true;', what: 'Candidate: locked room kept as candidate (#914)' },
  { suite: 'bath', file: 'BathTwinCore.cs', from: 'return !inLockedRoom;', to: 'return false;', what: 'Candidate: nothing eligible (#914)' },
  { suite: 'epc', file: 'EpCareerCore.cs', from: 'return !heldByAnyone && !other;', to: 'return !other;', what: 'NormalEnd: held ignored (#929)' },
  { suite: 'epc', file: 'EpCareerCore.cs', from: 'return !heldByAnyone && !other;', to: 'return !heldByAnyone;', what: 'NormalEnd: other show ignored (#929)' },
  { suite: 'epc', file: 'EpCareerCore.cs', from: 'return !heldByAnyone && !other;', to: 'return !heldByAnyone || !other;', what: 'NormalEnd: and -> or (#929)' },
  { suite: 'car2', file: 'Career2Core.cs', from: 'return !hasSim || playerSim;', to: 'return hasSim && playerSim;', what: 'HouseholdScope: unknown scope as NPC (#934)' },
  { suite: 'car2', file: 'Career2Core.cs', from: 'return !hasSim || playerSim;', to: 'return !hasSim;', what: 'HouseholdScope: player Sim ignored (#934)' },
  { suite: 'car2', file: 'Career2Core.cs', from: 'return !hasSim || playerSim;', to: 'return playerSim;', what: 'HouseholdScope: no-Sim case dropped (#934)' },
  { suite: 'sib', file: 'SibHitsCore.cs', from: 'return !ownerOn;', to: 'return ownerOn;', what: 'Free: inverted (#916)' },
  { suite: 'sib', file: 'SibHitsCore.cs', from: 'return !ownerOn;', to: 'return true;', what: 'Free: never stands down (#916)' },
  { suite: 'sib', file: 'SibHitsCore.cs', from: 'return !ownerOn;', to: 'return false;', what: 'Free: always stands down (#916)' },
  { suite: 'gate', file: 'FixGateCore.cs', from: 'd.Clear();', to: 'n = n + 0;', what: 'Forget: table kept (leaks of #925 #927 #941 #784 ...)' },
  { suite: 'sib12', file: 'Sib1205Core.cs', from: 'return !otherDrinkRunning;', to: 'return otherDrinkRunning;', what: 'WjDrop: inverted (#944)' },
  { suite: 'sib12', file: 'Sib1205Core.cs', from: 'return !otherDrinkRunning;', to: 'return true;', what: 'WjDrop: running Drink ignored (#944)' },
  { suite: 'sib12', file: 'Sib1205Core.cs', from: 'return !otherDrinkRunning;', to: 'return false;', what: 'WjDrop: never drops (#944)' },
  { suite: 'sch', file: 'StairChainCore.cs', from: 'return simAlive;', to: 'return true;', what: 'KeepRecord: dead Sim kept (#957)' },
  { suite: 'sch', file: 'StairChainCore.cs', from: 'return simAlive;', to: 'return !simAlive;', what: 'KeepRecord: inverted (#957)' },
  { suite: 'snr', file: 'StairNearCore.cs', from: 'return stairresetOn;', to: 'return true;', what: 'ArmResetWatch: armed with the switch off (#955)' },
  { suite: 'snr', file: 'StairNearCore.cs', from: 'return stairresetOn;', to: 'return !stairresetOn;', what: 'ArmResetWatch: inverted (#955)' },
  { suite: 'stab', file: 'Stab1205Core.cs', from: 'if (innerType != null) s +=', to: 'if (innerMsg != null) s +=', what: 'EfLine: inner keyed on the message (#941)' },
  { suite: 'lst', file: 'LineStaleCore.cs', from: 'return on || hhOn || logOn;', to: 'return true;', what: 'Track: always tracks (#784)' },
  { suite: 'lst', file: 'LineStaleCore.cs', from: 'return on || hhOn || logOn;', to: 'return on;', what: 'Track: hh / log switch ignored (#784)' },
  { suite: 'lst', file: 'LineStaleCore.cs', from: 'return simAlive;', to: 'return true;', what: 'KeepHead: gone Sim kept (#784)' },
];
if (shard === undefined) {
  const codes = await Promise.all(Array.from({ length: SHARDS }, (_, k) => new Promise<number>(done =>
    spawn(process.execPath, [...process.execArgv, import.meta.filename, `--shard=${k}`], { stdio: 'inherit', windowsHide: true }).on('error', () => done(-1)).on('close', c => done(c ?? -1)))));
  if (codes.some(c => c !== 0)) { bad++; console.log('FAIL mutant shards exit ' + codes.join(',')); }
  else console.log(`contribfix1210 mutations killed ${mutants.length}/${mutants.length}`);
  process.exit(bad === 0 ? 0 : 1);
}
let killed = 0, survivors = 0;
for (const [i, m] of mutants.entries()) {
  if (i % SHARDS !== Number(shard)) continue;
  if (build(m.suite, m) === 0) { survivors++; console.log(`SURVIVED: ${m.what}`); } else killed++;
}
console.log(`contribfix1210 shard ${shard}: ${killed} killed, ${survivors} survived`);
process.exit(survivors === 0 ? 0 : 1);
