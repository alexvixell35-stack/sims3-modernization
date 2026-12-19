// Offline self-check of burglarfightspot (docs/2162): the game-independent rule (mods/ts3fixes/src/BurglarFightSpotCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/burglarfightspot/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'BurglarFightSpotTest.cs');
const core = 'BurglarFightSpotCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'burglarfightspot-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('BurglarFightSpot.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kBurglarFightSpot = false;')) fail('kBurglarFightSpot must exist, default off');
if (!fixes.includes('case "burglarfightspot": return Instantiator.kBurglarFightSpot;')) fail('switch burglarfightspot not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyBurglarFightSpot();')) fail('the swap must be installed from ApplyTuned');
const apply = glue.slice(glue.indexOf('static void ApplyBurglarFightSpot()'), glue.indexOf('static void BfsLog('));
if (apply.indexOf('if (!Instantiator.kBurglarFightSpot) return;') < 0 || apply.indexOf('if (!Instantiator.kBurglarFightSpot) return;') > apply.indexOf('Patch(')) fail('swap only when the switch is on at load');
const hook = glue.slice(glue.indexOf('public class BfsHook'));
if (!/catch \(Exception\) \{ PatchCounters\(\)\[11108\]\+\+; wait = false; \}/.test(hook) || !hook.includes('if (!wait) AssessOrig();')) fail('any error runs EA\'s DoAssessment');
const before = glue.slice(glue.indexOf('static bool BfsBeforeRetry('), glue.indexOf('public class BfsHook'));
if (!before.includes('BfsCore.Decide(ShortcutOn("burglarfightspot")')) fail('runtime switch read in Decide');
if (before.indexOf('IsPlayerSim(burglar)') < 0) fail('household burglar left to EA');
if (before.indexOf('BfsRearm(fb, cop)') < 0 || before.lastIndexOf('return true;') < before.indexOf('BfsRearm(fb, cop)')) fail('waits only after EA\'s alarm is re-armed');
if (/Teleport|SetPosition\(/.test(before) || /Teleport/.test(glue)) fail('no teleports: the burglar only walks');
if (!glue.includes('Terrain.GoHere')) fail('the walk is EA\'s GoHere route');
if (!glue.includes('"Police delay alrm"') || !glue.includes('AddAlarm(1f, TimeUnit.Minutes, fb.DoAssessment')) fail('EA\'s own retry alarm (same delay, name)');
if (/kMaxNumFightFailures\s*=|NumFightsAttempted\s*[-+]?=|NumFightsAttempted\+\+/.test(glue)) fail('EA\'s retry count is never changed');
if (!glue.includes('BuSimAt(end, burglar, lot), CcCrib(lot, end), BfsEaFits(jig, end, fwd, offset)')) fail('end checks: no Sim, no crib, EA jig test');
if (!glue.includes('finally { jig.Destroy(); }')) fail('the test jig is always destroyed');
if (/\b(Load|Save|Import|Export|Persist)\w*\(/.test(glue)) fail('no save/load hooks');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kBurglarFightSpot value="False" />')) fail('build-fixes.ts: kBurglarFightSpot must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['ignore switch', 'if (!on || !current', 'if (!current'],
  ['ignore state', '!on || !current || ', '!on || '],
  ['ignore waiting', '|| !waiting ', ''],
  ['household too', ' || burglarPlayer) return Pass;', ') return Pass;'],
  ['no cap', ' && ticks < kMaxWaitTicks', ''],
  ['wait after walk', 'phase == 1 && walkLive &&', 'phase == 1 &&'],
  ['other lot', 'return sameLot && sameLevel', 'return sameLevel'],
  ['other level', 'sameLot && sameLevel && distance', 'sameLot && distance'],
  ['no min move', 'distance >= kMinMove && ', ''],
  ['no max', ' && distance <= kMaxSpotDistance', ''],
  ['end on Sim', ' && !simAtEnd', ''],
  ['crib', ' && !cribNear', ''],
  ['no EA test', ' && eaFitsThere;', ';'],
  ['walk when fits', 'return !eaFitsHere && spotOk;', 'return spotOk;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'BurglarFightSpotCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'burglarfightspot-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
