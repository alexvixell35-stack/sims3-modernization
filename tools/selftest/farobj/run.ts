// Offline self-check of the far-object lot machine, FarLight part (mods/ts3fixes/src/FarObjModel.cs, docs/350 §4-§5, docs/358). Windows (.NET Framework csc).
// FO-6: the named models (FarObjClasses.cs, FarObjClassTest.cs) and the docs/350 D9 static check on their source.
// FO-7: apply at promote and D12 (FarObjApply.cs, FarObjApplyTest.cs).
// FO-9: exposure tables (FarObjExposure.cs, FarObjExposureTest.cs). FO-10: park and wake guards (FarObjGuardTest.cs).
// FO-12: wake before EA's nightly clean-up, X5 vehicles, block kinds (FarTrafficCore.cs, FarTrafficTest.cs).
// FO-15: world-lot census rules (FarWorldLotCore.cs, FarWorldLotTest.cs).
//   node tools/selftest/farobj/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readdirSync, readFileSync } from 'node:fs';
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

// 2026-12-05 (farstack4b-1204c): a getter ts3fixes swaps (Patch(..., "get_X", ...)) answers a reflection call with the hook's
// declaring type, so PropertyInfo.GetValue on the game's object throws TargetException. No reflection read of such a property.
// The match is by property name; a hit stays a hit until the read's receiver was looked up in EA's code (OTHER) or its fix has its
// own branch (PENDING). OTHER names the types whose getter of that name is swapped: a swap on one more type brings the hit back.
const all = readdirSync(SRC).filter(f => f.endsWith('.cs')).map(f => [f, readFileSync(join(SRC, f), 'utf8')] as [string, string]);
const OTHER = [{ file: 'CloudedBornScript.cs', prop: 'Item', read: 'r.GetType()', is: 'ScriptCore.PersistReader (LoadSaveManager.mObjectGroupReader)', swappedIn: ['RefTable.cs'] }];   // RefTable.cs: ScriptCore.ReferenceHashtable
const PENDING = [{ file: 'CloudedCatchUp.cs', prop: 'YieldRequired', read: 'tt', fix: 'fix/cloudyield1223 (docs/12284)' }];
function swappedReads(files: [string, string][]) {
  const swapped = new Map<string, Set<string>>();   // property -> files that swap a getter of that name
  for (const [f, s] of files) for (const m of s.matchAll(/Patch\([^,]+,\s*"get_(\w+)"/g)) swapped.set(m[1], (swapped.get(m[1]) ?? new Set()).add(f));
  const bad: string[] = [], pending: string[] = [];
  for (const [f, s] of files) for (const l of s.split(/\r?\n/)) {
    if (l.trim().startsWith('//') || l.includes('swapinvoke-ok')) continue;   // the marker of tools/selftest/swapinvoke: reviewed on that line
    for (const m of l.matchAll(/(?:([\w.]+(?:\([^()]*\))?)\.GetProperty|FaMember)\([^"]*?"(\w+)"/g)) {
      const by = swapped.get(m[2]);
      if (!by || /^[^)]*\)\s*==\s*null/.test(l.slice(m.index! + m[0].length))) continue;
      const same = (e: { file: string; prop: string; read: string }) => e.file === f && e.prop === m[2] && e.read === m[1];
      if (OTHER.some(e => same(e) && [...by].every(x => e.swappedIn.includes(x)))) continue;
      (PENDING.some(same) ? pending : bad).push(`${f}: ${m[2]}: ${l.trim()}`);
    }
  }
  return { swapped, bad, pending };
}
const YR = 'Patch(sT, "get_YieldRequired", a);\n', IT = 'Patch(t, "get_Item", a);', RD = 'PropertyInfo cnt = r.GetType().GetProperty("Count"), item = r.GetType().GetProperty("Item");';
const hits1 = (...fs: [string, string][]) => swappedReads(fs).bad.length;
if (hits1(['A.cs', YR + 'x = FaMember(tm, "YieldRequired");']) !== 1 || hits1(['A.cs', YR + 'a = t.GetProperty("Other"); b = t.GetProperty("YieldRequired");']) !== 1
  || hits1(['A.cs', YR + 'bool gone = t.GetProperty("YieldRequired") == null;']) !== 0 || hits1(['A.cs', YR + '// t.GetProperty("YieldRequired")']) !== 0
  || hits1(['RefTable.cs', IT], ['CloudedBornScript.cs', RD]) !== 0            // the reviewed read, on another type
  || hits1(['RefTable.cs', IT], ['New.cs', IT], ['CloudedBornScript.cs', RD]) !== 1   // get_Item swapped in one more place
  || hits1(['RefTable.cs', IT], ['B.cs', RD]) !== 1)                           // the same line elsewhere is not reviewed
  throw new Error('swapped-getter guard self-case failed');
const { swapped, bad, pending } = swappedReads(all);
if (!swapped.has('YieldRequired')) throw new Error('swapped-getter guard: get_YieldRequired not seen as swapped');
if (pending.length) console.log('farobj swapped getters, known and fixed on ' + PENDING[0].fix + ':\n' + pending.join('\n'));
if (bad.length) { console.log('farobj swapped getters read by reflection:\n' + bad.join('\n')); process.exit(1); }
console.log(`farobj swapped getters: ${swapped.size}, ${pending.length ? pending.length + ' known read, no other' : 'none'} read by reflection`);
