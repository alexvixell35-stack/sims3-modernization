// Offline self-check of the generic object catch-up G0 (mods/ts3fixes/src/GenericCatchUpCore.cs, docs/403 §4).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/genericcatchup/run.ts
// 1. unit cases (GenericCatchUpTest.cs); 2. every non-leave P/R/D/T/H row of docs/data/generic-catchup-families.csv is a
// kRows row with the same family and policy, and back; 3. wiring (switch default, tuning XML, hook before the scope exits);
// 4. core mutants must fail the unit cases.
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'GenericCatchUpTest.cs');
const corePath = join(ROOT, 'mods', 'ts3fixes', 'src', 'GenericCatchUpCore.cs');
const rd = (p: string) => readFileSync(join(ROOT, p), 'utf8');
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const build = (src: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio });

const exe = join(out, 'genericcatchup-test.exe');
build(corePath, exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

// 2. CSV <-> table
const core = readFileSync(corePath, 'utf8');
const norm = (p: string) => p.replace(/ \(.*$/, '').replace(/ /g, '-');
const want = new Set<string>();
for (const line of rd('docs/data/generic-catchup-families.csv').split(/\r?\n/).slice(1)) {
  const c = line.split(',');
  if (c.length < 7 || !'PRDTH'.includes(c[0]) || c[0] === '' || c[6] === 'leave') continue;
  want.add(`${c[0]}|${norm(c[6])}|${c[2]}`);
}
const rows = new Set([...core.matchAll(/^\s*"([PRDTH]\|[a-z-]+\|[^"]+)",\s*$/gm)].map(m => m[1]));
for (const w of want) if (!rows.has(w)) fail('CSV row missing in kRows: ' + w);
for (const r of rows) if (!want.has(r)) fail('kRows row not in the CSV (or leave): ' + r);
if (rows.size < 90) fail('kRows parse found only ' + rows.size + ' rows');
const nevers = [...rows].filter(r => r.split('|')[1] === 'never').length;
console.log(`CSV <-> kRows: ${rows.size} rows match, ${nevers} never`);

// 3. wiring
const cu = rd('mods/ts3fixes/src/CloudedCatchUp.cs');
const hook = cu.indexOf('if (Instantiator.kCloudedGenericCatchUp) GcClassify(lot, id, objs, dt);');
const exit1 = cu.indexOf('if (dt <= 0) return "mechanisms=none " + head;');
const exitHh = cu.indexOf('if (Household.ActiveHousehold == null) { CeExempt(lot); return "mechanisms=none " + head + " unknown-scope"; }');
if (hook < 0 || exit1 < 0 || exitHh < 0 || !(hook < exit1 && exit1 < exitHh)) fail('GcClassify not hooked before the CxRun exits');
if (!rd('mods/ts3fixes/src/Instantiator.cs').includes('[Tunable] public static bool kCloudedGenericCatchUp = true;')) fail('switch default');
if (!rd('tools/setup/build-fixes.ts').includes('<kCloudedGenericCatchUp value="True" />')) fail('tuning XML');
const gc = rd('mods/ts3fixes/src/GenericCatchUp.cs');
if (!/static int GcApply\(int kind, GameObject o, double dtH\) \{ return 0; \}/.test(gc)) fail('G0 must apply nothing (GcApply returns 0)');
if (!gc.includes('k = lotExempt || GcHeldByPlayer(o) ? GenericCatchUpCore.kHousehold : GcKind(o);')) fail('household exemption before the table');
if (!gc.includes('bool lotExempt = act == null || (lot.Household != null && lot.Household == act);')) fail('lot scope exemption');
if (!gc.includes('if (s != null) return IsPlayerSim(s);')) fail('holder Sim exemption');
for (const [piece, k] of [['" fam P="', 'kPlant'], ['" R="', 'kProducer'], ['" D="', 'kDecay'], ['" T="', 'kProcess'], ['" H="', 'kHazard'], ['" never="', 'kNever'], ['" never-hh="', 'kHousehold'], ['" none="', 'kNone']])
  if (!gc.includes(`${piece} + n[GenericCatchUpCore.${k}]`)) fail('line field ' + piece + ' is not ' + k);
if (!cu.includes('ApOnce(cb, owner, lot) && !GcOnceSkip(job, owner)')) fail('never skip not before the once-fire');
if (!gc.includes('GcKind(o) != GenericCatchUpCore.kNever')) fail('GcOnceSkip must test never');
console.log('wiring: hook before exits, switch ON, XML, apply nothing, household checks');

// 4. mutants
const mutants: [string, string, string][] = [
  ['exempt ignored', 'if (exempt) return kHousehold;', ''],
  ['never does not win', 'if (f == kNever) return kNever;', ''],
  ['least derived wins', 'if (fam == kNone) fam = f;', 'fam = f;'],
  ['never row as family', 'int f = p[1] == "never" ? kNever : kFams.IndexOf(p[0][0]) + 1;', 'int f = kFams.IndexOf(p[0][0]) + 1;'],
  ['priority inverted', '(old != kNever && f < old)', '(old != kNever && f > old)'],
  ['first row only', 'if (!d.TryGetValue(ty, out old) || f == kNever', 'if (!d.TryGetValue(ty, out old)'],
  ['policy suffix unanchored', 'r.EndsWith("|" + key, StringComparison.Ordinal)', 'r.EndsWith(key, StringComparison.Ordinal)'],
  ['not due counted', 'if (nextH > dtH) return 0;', ''],
  ['missed off by one', 'return (int)Math.Floor((dtH - nextH) / periodH) + 1;', 'return (int)Math.Floor((dtH - nextH) / periodH);'],
  ['one-shot as zero', 'if (periodH <= 0) return 1;', 'if (periodH <= 0) return 0;'],
  ['negative missed', 'if (missed < 0) missed = 0;', ''],
  ['steps uncapped', 'case "steps": return Math.Min(steps, missed);', 'case "steps": return missed;'],
  ['damp ignored', 'Math.Min(steps, (int)Math.Floor(missed * damp))', 'Math.Min(steps, missed)'],
  ['finish always', 'case "finish-once": return missed > 0 ? 1 : 0;', 'case "finish-once": return 1;'],
  ['never fires once', 'case "never": return 0;', 'case "never": return 1;'],
  ['skip ignores never', 'Classify(chain, false) == kNever; }', 'Classify(chain, false) != kNever; }'],
  ['skip scope-bound', 'Classify(chain, false) == kNever; }', 'Classify(chain, true) == kNever; }'],
  ['default fires', 'default: return -1;', 'default: return 0;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) fail('mutant anchor missing: ' + name);
  const mf = join(out, 'GenericCatchUpCore.mutant.cs'), me = join(out, 'genericcatchup-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    build(mf, me, 'ignore');
    return testPasses(me, name, 120_000);
  })) killed++;
}
// the seed alone keeps fish and the cow plant never: their CSV never rows dropped must still pass, and then the seed dropped must fail
const seedRows = ['FishTank.OnHungryFishShouldDie', 'FishTank.OnFilthyFishShouldDie', 'FishBowlBase.KillFish', 'FishBowlBase.SetFishUnfed', 'CowPlant.OnStarvationAlarm'];
let noRows = core;
for (const k of seedRows) { const re = new RegExp(`^[ \\t]*"D\\|never\\|${k.replace('.', '\\.')}",\\r?\\n`, 'm'); if (!re.test(noRows)) fail('seed row missing: ' + k); noRows = noRows.replace(re, ''); }
const sf = join(out, 'GenericCatchUpCore.seed.cs'), se = join(out, 'genericcatchup-seed.exe');
writeFileSync(sf, noRows); build(sf, se, 'ignore');
try { execFileSync(se, [], { stdio: 'ignore' }); } catch { fail('never seed does not hold without the CSV never rows'); }
const noSeed = noRows.replace('foreach (string s in kNeverSeed) d[s] = kNever;', '');
if (noSeed === noRows) fail('mutant anchor missing: seed dropped');
writeFileSync(sf, noSeed);
if (kill('seed dropped', () => { build(sf, se, 'ignore'); return testPasses(se, 'seed dropped', 120_000); })) killed++;
if (killed !== mutants.length + 1) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length + 1}`);
console.log('genericcatchup selftest: PASS');
