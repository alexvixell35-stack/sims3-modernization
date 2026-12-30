// Household properties (deeds) in the clouding rules: EA's PropertyData.RabbitHole.LotId is 0, so a partnership was never seen as the
// household's lot. Rules of CloudedCore.DeedLot / DeedHolds, their mutants, and a source scan that keeps every site on the helper (FarObj.cs asks HhDeedLot itself).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudeddeeds/run.ts            rules + sites
//   node tools/selftest/cloudeddeeds/run.ts --mutate   each mutation of a scratch copy of the core must make the rules FAIL
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const OUT = join(ROOT, 'build', 'selftest');
mkdirSync(OUT, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedCore.cs');

function run(src: string, tag: string): boolean {
  const c = join(OUT, `cloudeddeeds-core${tag}.cs`), exe = join(OUT, `cloudeddeeds${tag}.exe`);
  writeFileSync(c, src);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'DeedsTest.cs'), c, join(SRC, 'UnloadDesimCore.cs')], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill
}

const MUT: [string, string, string][] = [
  ['unresolved deed holds no lot', 'return !known || at == lot;', 'return known && at == lot;'],
  ['every known deed holds every lot', 'return !known || at == lot;', 'return true;'],
  ['EA lot id ignored', 'if (lotId != 0) return lotId;', ''],
  ['deed of another world unresolved', 'if (otherWorld) return 0;', ''],
  ['live object ignored', 'if (liveLot != 0) return liveLot;', ''],
  ['record ignored', 'known = recordLot != 0;', 'known = false;'],
  ['missing record taken as known', 'known = recordLot != 0;', ''],
];

// the only reader of AllProperties is the helper file; each rule asks it
function shape(): [string, boolean][] {
  const readers = readdirSync(SRC).filter(f => f.endsWith('.cs') && /\.AllProperties\b/.test(rd(f)));
  const body = (f: string, sig: string) => { const t = rd(f), i = t.indexOf(sig); return i < 0 ? '' : t.slice(i, i + 2600); };
  const help = readdirSync(SRC).includes("HouseholdDeeds.cs") ? rd("HouseholdDeeds.cs") : "";
  return [
    [`AllProperties is read only in HouseholdDeeds.cs and, for X6, FarObj.cs (found: ${readers.join(", ")})`, readers.sort().join() === "FarObj.cs,HouseholdDeeds.cs"],
    ['census and re-cloud facts', /f\.HouseholdProperty = CldB\(HhDeedHolds\(hh, lot\.LotId\)\);/.test(body('CloudedCensus.cs', 'static void CldFacts('))],
    ['first mark', /hhLot = hh != null \? \([^;]*\|\| HhDeedHolds\(hh, lot\.LotId\)\) : AnyHhDeedHolds\(lot\.LotId\);/.test(body('CloudedBorn.cs', 'static int CbHomeGate('))],
    ['second mark', /hhLot = [^;]*\|\| HhDeedHolds\(hh, lot\.LotId\);/.test(body('CloudedSecondMark.cs', 'static int Cb2HomeGate('))],
    ['keep re-cloud', /if \([^\n]*HhDeedHolds\(hh, lot\.LotId\)\) return true;/.test(body('CloudedRecloudKeep.cs', 'static bool RkHouseholdLot('))],
    ['carry-save', /if \(HhDeedHolds\(hh, lot\.LotId\)\) return true;/.test(body('CloudedCarry.cs', 'static bool CarryExempt('))],
    ['save-load household check', /if \(hhLots\.ContainsKey\(id\) \|\| HhDeedHolds\(hh, id\)\)/.test(body('CloudedSaveLoad.cs', 'static string CslHouseholdCheck('))],
    ['far objects: an unresolved deed makes the scope unknown', /HhDeedLot\(p, out known\);\s*if \(!known\) sFoX8 = true;[^\n]*\s*else FoMark\(LotManager\.GetLot\(at\), FarObjModel\.X6\);/.test(rd('FarObj.cs'))],
    ['helper: no household or a throw counts as the household\'s lot', /if \(hh == null\) return true;/.test(help) && /catch \(Exception\) \{ return true; \}/.test(help)],
    ['helper: another world only when EA names one', /p\.World != WorldName\.Undefined && p\.World != GameUtils\.GetCurrentWorld\(\)/.test(help)],
    ['helper: the live object first, then the record of a clouded rabbit hole', /ObjectFromId<GameObject>\(\)[^]*CloudedIc\.RhRec\(i, 2\)[^]*CloudedCore\.DeedLot\(/.test(help)],
  ];
}

if (process.argv.includes('--mutate')) {
  const survivors: string[] = [];
  for (const [i, [name, a, b]] of MUT.entries()) {
    if (!isKilled(name, () => run(once(core, a, b), `-m${i}`))) survivors.push(name);
  }
  console.log(`cloudeddeeds mutation: ${MUT.length - survivors.length}/${MUT.length} killed` + (survivors.length ? '; SURVIVED: ' + survivors.join(', ') : ''));
  process.exit(survivors.length ? 1 : 0);
}
let bad = 0;
const sh = shape();
for (const [name, ok] of sh) if (!ok) { bad++; console.log('FAIL shape: ' + name); }
console.log(`cloudeddeeds shape: ${sh.length - bad}/${sh.length}`);
if (!run(core, '')) bad++;
process.exit(bad ? 1 : 0);
