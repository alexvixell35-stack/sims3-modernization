// Offline self-check of npcstallend (mods/ts3fixes/src/NpcStallEndCore.cs, docs/649).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/npcstallend/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'npcstallend-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'NpcStallEndTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'NpcStallEndCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// docs/2002 §3: hand mutants of the exempt split and npcstallendorphan; each must turn the selftest red
const coreFile = join(ROOT, 'mods', 'ts3fixes', 'src', 'NpcStallEndCore.cs');
const text = readFileSync(coreFile, 'utf8');
const mutants: [string, string, string][] = [
  ['household loses the split', 'if (household) return kExHousehold;', ''],
  ['doubt counted as pushed', 'if (playerJoint || !aboveAutonomous) return kExPlayerJoint;', 'if (playerJoint) return kExPlayerJoint;'],
  ['situation ignored', 'return hasSituation ? kExPushed : kExOrphan;', 'return kExOrphan;'],
  ['switch off ends', 'if (!on || exemptKind != kExOrphan) return kExempt;', 'if (exemptKind != kExOrphan) return kExempt;'],
  ['any exempt kind ends', 'if (!on || exemptKind != kExOrphan) return kExempt;', 'if (!on) return kExempt;'],
  ['orphan skips the kind rules', 'return Decide(false, stillHours, limitHours, kind, busy, outfitWait, tried);', 'return stillHours > Limit(limitHours) ? kEnd : kWait;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (text.split(from).length !== 2) { console.log('FAIL mutant anchor missing or not unique: ' + name); process.exit(1); }
  const mf = join(out, 'NpcStallEndCore.mutant.cs'), me = join(out, 'npcstallend-mutant.exe');
  writeFileSync(mf, text.replace(from, to));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, join(import.meta.dirname, 'NpcStallEndTest.cs'), mf], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`npcstallend mutations killed ${killed}/${mutants.length}`);
