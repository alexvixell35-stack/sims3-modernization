// Offline self-check of the game-independent rules of npcpop
// (mods/ts3fixes/src/NpcPopCore.cs, docs/997). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/npcpop/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'npcpop-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);

// Source gate (docs/997): every swap in NpcPop.cs / NpcPop2.cs goes in only when one of its own switches is True in the
// package, so a build with every switch off patches nothing. Each Patch( line must carry its gate on the same line.
const GATES: Record<string, string[]> = {
  '"SendSimHome"': ['kSendHomeNull', 'kSendHomeNullHousehold'],
  '"CreateRole"': ['kNpcPopCensus'],
  '"RemoveSimFromRole"': ['kNpcPopCensus'],
  '"AddMoreInWorldSims"': ['kNpcPopCensus'],
  '"Instantiate"': ['kNpcPopCensus', 'kInstNullGuard'],
  'sNpRoommateType, "Execute"': ['kInstNullGuard'],
  '"GhostSpawn"': ['kInstNullGuard'],
  'typeof(Services), "Simulate"': ['kServicesLoopGuard'],
  '"CreateOrUpdateServiceNpc"': ['kServiceRobotNull'],
};
let gateFail = 0, gateRun = 0;
const seen = new Set<string>();
for (const f of ['NpcPop.cs', 'NpcPop2.cs']) {
  for (const line of readFileSync(src(f), 'utf8').split('\n')) {
    const i = line.indexOf('Patch(');
    if (i < 0 || line.trim().startsWith('//') || /static\s/.test(line)) continue;
    gateRun++;
    const key = Object.keys(GATES).find(k => line.includes(k));
    const cond = line.slice(0, i);
    const ok = key !== undefined && cond.includes('if (') && GATES[key].every(g => cond.includes('Instantiator.' + g))
      && [...cond.matchAll(/Instantiator\.(k\w+)/g)].every(m => GATES[key!].includes(m[1]));
    if (key) seen.add(key);
    if (!ok) { gateFail++; console.log('FAIL source gate: ' + f + ': ' + line.trim().slice(0, 120)); }
  }
}
for (const k of Object.keys(GATES)) if (!seen.has(k)) { gateFail++; console.log('FAIL source gate: no gated Patch for ' + k); }
// the DoorGen dedup reads run only with sNpDedupWork (kDoorBumpDedup or kNpcPopCensus in the package)
const dg = readFileSync(src('DoorGen.cs'), 'utf8');
for (const call of ['NpGreetState(', 'NpAddBump(', 'NpFillBump(', 'NpFireBuffBump(', 'NpOccultBump(']) {
  gateRun++;
  const bad = dg.split('\n').filter(l => l.includes(call) && !l.includes('sNpDedupWork') && !/NpGreetState\(\(Household\)\(object\)this, lot, out l1/.test(l));
  if (bad.length) { gateFail++; console.log('FAIL DoorGen ' + call + ' not behind sNpDedupWork: ' + bad[0].trim().slice(0, 100)); }
}
if (!/sNpDedupWork = Instantiator\.kDoorBumpDedup \|\| Instantiator\.kNpcPopCensus;/.test(readFileSync(src('NpcPop.cs'), 'utf8'))) { gateFail++; console.log('FAIL sNpDedupWork not set from the package switches'); }
console.log((gateFail === 0 ? 'ok ' : 'FAILED ') + 'source gate ' + (gateRun - gateFail) + '/' + gateRun);
if (gateFail) process.exit(1);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'NpcPopTest.cs'), src('NpcPopCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
