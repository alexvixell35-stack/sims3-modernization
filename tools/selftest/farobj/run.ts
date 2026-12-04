// Offline self-check of the far-object lot machine, FarLight part (mods/ts3fixes/src/FarObjModel.cs, docs/350 §4-§5, docs/358). Windows (.NET Framework csc).
// FO-6: the named models (FarObjClasses.cs, FarObjClassTest.cs) and the docs/350 D9 static check on their source.
// FO-7: apply at promote and D12 (FarObjApply.cs, FarObjApplyTest.cs).
// FO-9: exposure tables (FarObjExposure.cs, FarObjExposureTest.cs). FO-10: park and wake guards (FarObjGuardTest.cs).
// FO-12: wake before EA's nightly clean-up, X5 vehicles, block kinds (FarTrafficCore.cs, FarTrafficTest.cs).
// FO-15: world-lot census rules (FarWorldLotCore.cs, FarWorldLotTest.cs).
//   node tools/selftest/farobj/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farobj-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarObjTest.cs'), join(import.meta.dirname, 'FarObjClassTest.cs'), join(import.meta.dirname, 'FarObjApplyTest.cs'), join(import.meta.dirname, 'FarObjExposureTest.cs'), join(import.meta.dirname, 'FarObjGuardTest.cs'), join(import.meta.dirname, 'FarTrafficTest.cs'), join(import.meta.dirname, 'FarWorldLotTest.cs'), join(SRC, 'FarObjClasses.cs'), join(SRC, 'FarObjApply.cs'), join(SRC, 'FarObjFire.cs'), join(SRC, 'FarObjExposure.cs'), join(SRC, 'FarObjModel.cs'), join(SRC, 'FarHoldCore.cs'), join(SRC, 'FarSeedCore.cs'), join(SRC, 'FarTrafficCore.cs'), join(SRC, 'FarWorldLotCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// docs/350 D9 on the named models: no EA or wall-clock randomness, no object-keyed table, no float state.
const D9 = /RandomUtil|RandomGen|new Random|DateTime|Stopwatch|Dictionary<|Hashtable|\bfloat\b|\bdouble\b/;
const d9cases: [string, boolean][] = [['int x = RandomUtil.GetInt(3);', true], ['float w;', true], ['long due = 4;', false], ['// floats', false]];
for (const [line, hit] of d9cases) if (D9.test(line) !== hit) throw new Error(`D9 regex case failed: ${line}`);
const hits = readFileSync(join(SRC, 'FarObjClasses.cs'), 'utf8').split('\n').filter(l => !l.trim().startsWith('//') && D9.test(l));
if (hits.length) { console.log('farobj D9: ' + hits.length + ' hits\n' + hits.join('\n')); process.exit(1); }
console.log('farobj D9: 0 hits');

// docs/350 D11: the class-machine CSV covers the census (1,339 sites), and each named-model class (machine N-*) is mapped
// by FarObjClasses.ClassOf.
const rows = readFileSync(join(ROOT, 'docs', 'data', 'far-object-class-machines.csv'), 'utf8').trim().split(/\r?\n/).slice(1);
const sites = rows.reduce((s, l) => s + Number(l.slice(l.lastIndexOf(',') + 1)), 0);
const src = readFileSync(join(SRC, 'FarObjClasses.cs'), 'utf8');
const unmapped = rows.filter(l => /,N-[A-Za-z]+,/.test(l)).map(l => l.slice(0, l.indexOf(','))).filter(c => !src.includes(`case "${c}":`));
if (sites !== 1339 || unmapped.length) { console.log(`farobj D11: sites ${sites} (want 1339), unmapped named classes: ${unmapped.join(' ')}`); process.exit(1); }
console.log('farobj D11: 1339 sites, every named class mapped');
