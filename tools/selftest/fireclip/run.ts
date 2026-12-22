// Offline self-check of the fireclip rules (mods/ts3fixes/src/FireClipCore.cs, docs/629): when a failed put-out is
// the fix's case, scope, the grace, the order of the places and the last-resort snap point.
// Windows (.NET Framework csc); Linux with TS3_CSC set (csc-shim).
//   node tools/selftest/fireclip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'fireclip-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FireClipTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FireClipCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// mutant: ["emergency fire lets a brave Sim put out", "if (emergency) return activeFf && selectable;", "if (emergency) return activeFf && selectable || brave;"]
// mutant: ["a repoman may put out", "if (noPutOut) return false;", "if (false) return false;"]
// mutant: ["a plain Sim puts out", "return brave || activeFf || protector || power || iceBlast;", "return true;"]
// mutant: ["protector ignored", "return brave || activeFf || protector || power || iceBlast;", "return brave || activeFf || power || iceBlast;"]
// mutant: ["tile beside the start rejects", "if (px * px + pz * pz < r * r) continue;", ""]
// mutant: ["line not clamped to the segment", "u = u < 0f ? 0f : (u > 1f ? 1f : u);", ""]
// mutant: ["line radius ignored", "if (qx * qx + qz * qz < r * r) return true;", "if (qx * qx + qz * qz < 0.01f) return true;"]
// mutant: ["ice blast ignored", "return brave || activeFf || protector || power || iceBlast;", "return brave || activeFf || protector || power;"]
// mutant: ["a power Sim helps a burning Sim", "if (!isFire) return (brave || activeFf || protector) && burningSim;", "if (!isFire) return (brave || activeFf || protector || power) && burningSim;"]
// mutant: ["helping needs no burning Sim", "if (!isFire) return (brave || activeFf || protector) && burningSim;", "if (!isFire) return (brave || activeFf || protector);"]
// mutant: ["EA's place beyond the radius still probed", "return eaDestFlat + kFleeSlack < min;", "return true;"]
// mutant: ["slack dropped", "return eaDestFlat + kFleeSlack < min;", "return eaDestFlat < min;"]
// mutant: ["failed re-plan in ea mode not restored", "return replanOk ? kReplanFled : (ea ? kReplanRestore : kReplanKeep);", "return replanOk ? kReplanFled : kReplanKeep;"]
// mutant: ["failed re-plan counted as fled", "return replanOk ? kReplanFled : (ea ? kReplanRestore : kReplanKeep);", "return kReplanFled;"]
