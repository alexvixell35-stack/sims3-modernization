// Offline self-check of the household plan rules (mods/ts3fixes/src/CloudedHouseholdCore.cs + CloudedHousehold.cs, docs/376 §11.8).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedhousehold/run.ts            rules + source shape
//   node tools/selftest/cloudedhousehold/run.ts --mutate   each mutation must FAIL (prints which survived)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });

function run(core: string, tag: string): boolean {
  const c = join(out, `cloudedhousehold-core${tag}.cs`), exe = join(out, `cloudedhousehold-test${tag}.exe`);
  writeFileSync(c, core);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'HouseholdTest.cs'), c], { stdio: tag ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: tag ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

const core = readFileSync(join(SRC, 'CloudedHouseholdCore.cs'), 'utf8');
const hp = readFileSync(join(SRC, 'CloudedHousehold.cs'), 'utf8');
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'latin1');
const census = readFileSync(join(SRC, 'CloudedCensus.cs'), 'latin1');
const inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
const rcl = readFileSync(join(SRC, 'CloudedRecloud.cs'), 'utf8');
const cpn = readFileSync(join(SRC, '..', '..', '..', 'native', 'ts3native', 'compaction.cpp'), 'utf8');
const shape: [string, boolean][] = [
  ['switch default off', /kCloudedHouseholdPlan = false;/.test(inst)],
  ['switch gate + cloudedborn', /Instantiator\.kCloudedHouseholdPlan && ShortcutOn\("cloudedborn"\)/.test(hp)],
  ['household scope = IsPlayerSim (unknown = household)', /if \(s == null \|\| !IsPlayerSim\(s\)\) continue;/.test(hp)],
  ['route read from EA segments', /GetNumSegments\(\)/.test(hp) && /GetSegmentStartPoint\(i, out a\)/.test(hp) && /GetSegmentEndPoint\(i, out b\)/.test(hp)],
  ['unreadable route holds (blind list)', /sHpBlind\.Add\(s\.Position\)/.test(hp) && /why = "route unreadable"/.test(hp)],
  ['unreadable lot box holds', /why = "lot box unreadable"/.test(hp)],
  ['camera eye', /CameraController\.GetPosition\(\)/.test(hp)],
  ['page-in log line', /clouded-household: pagein lot=0x/.test(hp)],
  ['live scan computes routes once', /HpScanBegin\(sims\);/.test(born)],
  ['live scan asks HpMust after the proxy rules', /r = CbProxyMust\(lot, id\);[^\n]*\n\s*if \(r == CloudedCore\.kCloudable\) r = HpMust\(lot, id\);/.test(born)],
  ['GC-12 NPC car not picked', /d == null \|\| !HpCarPins\(d\) \? null : d\.GetPreferredVehicle\(\)/.test(census)],
  ['GC-12 reserved cars still pin', /GameObject r = s == null \? null : s\.GetReservedVehicle\(\);/.test(census)],
  ['memory gate op 0x20000 before the Compaction mode gate', /if \(lo == 0x20000\) return CpTightOp\(\);[^\n]*\n\s*if \(!g_cpMode\) return 0;/.test(cpn)],
  ['memory gate asks op 7 lo 0x20000, no answer = loose', /t = DiagSend\(7, 0x20000u\); \} catch \(Exception\) \{ t = false; \}/.test(hp)],
  ['wishes walked apart only under the gate', /bool forget = HpForgetGate\(\);\s*complete = RcReach\(roots, 6, 60000, false, lots, forget\);/.test(rcl) && /if \(skipWishes && e\.Key is DreamsAndPromisesManager\) continue;/.test(rcl)],
  ['wish lots held unless verdict forget', /if \(HpVerdict\(hh, l, false\) != CloudedHouseholdCore\.kForget\) lots\[l\] = true;/.test(hp)],
  ['unknown household Sim position = near', /if \(s == null \|\| CldNear\(s\.Position, l\)\) \{ near = true; break; \}/.test(hp)],
  ['promised wishes never dropped', /n\.IsPromised \|\|/.test(hp) && /if \(!w\.N\.IsPromised\) \{ w\.M\.CancelDream\(w\.N\);/.test(hp)],
  ['wishes cancelled only after the row is written', /\(lot untouched\)"; \}\s*\n(?:\s*string hullWhy = RcHullsOut\(vector\);[^\n]*\n\s*if \(hullWhy != null\)[^\n]*\n)?\s*HpCancelWishes\(wishes, id\);/.test(rcl)],  // B3's hull check may fail first (1205c merge)
  ['NPC car cleanup: non-household, unseen, generated cars only', /if \(UdPlayer\(s\) \|\| !HpClouded\(s\.LotHome\.LotId\) \|\| UdOdd\(s, carriers\) \|\| !TownieUnseen\(s, null\)\) continue;/.test(hp) && /c == null \|\| !c\.GeneratedOwnableForNpc/.test(hp)],
  ['GC-12 unknown description = household', /HpCarPins\(SimDescription d\) \{ return CloudedHouseholdCore\.CarPins\(HpOn\(\), d == null \|\| IsPlayerDesc\(d\), false\); \}/.test(hp)],
];
let bad = 0;
for (const [n, ok] of shape) if (!ok) { console.log(`FAIL source shape: ${n}`); bad++; }

if (process.argv.includes('--mutate')) {
  const muts: [string, string, string][] = [
    ['unknown scope = near', 'if (!scopeKnown || near', 'if (near'],
    ['memory gate', 'if (!memTight) return kHold;', ''],
    ['active home kept', '|| planned || activeHome)', '|| planned)'],
    ['NPC keeps route-around', 'return !(planOn && householdScope);', 'return !planOn;'],
    ['reserved car pins', '|| ownerPlayer || reservedNow;', '|| ownerPlayer;'],
    ['eye counts', 'return eyeDist < farM || targetDist < farM;', 'return targetDist < farM;'],
    ['segment clip', 'if (t > t1) return false;', ''],
  ];
  let survived = 0;
  muts.forEach(([n, a, b], i) => {
    const c2 = core.replace(a, b);
    if (c2 === core) { console.log(`FAIL mutation anchor missing: ${n}`); survived++; return; }
    const ok = run(c2, `-m${i}`);
    console.log(`${ok ? 'SURVIVED' : 'killed'} mutation: ${n}`);
    if (ok) survived++;
  });
  process.exit(survived ? 1 : 0);
}

if (!run(core, '') || bad) process.exit(1);
console.log(`cloudedhousehold source shape ok (${shape.length} checks)`);
