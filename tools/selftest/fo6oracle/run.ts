// Offline self-check of the FO-6 page-in oracle (mods/ts3fixes/src/FarFo6OracleCore.cs, FarFo6Oracle.cs, docs/385 §9).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/fo6oracle/run.ts [--self-check]
// 1. unit cases (agree, known deltas, unchecked classes, trace restored); 2. wiring (switch default off, XML, hook after
// the CxRun scope exits and before the replay, post in CxEnd, the runtime file writes nothing to EA); 3. core mutants fail.
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'Fo6OracleTest.cs');
const corePath = join(SRC, 'FarFo6OracleCore.cs');
const deps = ['FarObjClasses.cs', 'FarObjApply.cs', 'FarObjFire.cs', 'FarObjExposure.cs', 'FarObjModel.cs', 'FarHoldCore.cs', 'FarSeedCore.cs', 'FarTrafficCore.cs', 'FarWorldLotCore.cs'].map(f => join(SRC, f));
const rd = (p: string) => readFileSync(join(ROOT, p), 'utf8');
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const build = (core: string, exe: string, stdio: 'inherit' | 'ignore') =>
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, core, ...deps], { stdio });

const exe = join(out, 'fo6oracle-test.exe');
build(corePath, exe, 'inherit');
execFileSync(exe, [], { stdio: 'inherit' });

// 2. wiring
if (!rd('mods/ts3fixes/src/Instantiator.cs').includes('[Tunable] public static bool kFarFo6Oracle = false;')) fail('switch must default off');
if (!rd('tools/setup/build-fixes.ts').includes('<kFarFo6Oracle value="False" />')) fail('tuning XML must be False');
if (!rd('mods/ts3fixes/src/Fixes.cs').includes('case "fo6oracle": return Instantiator.kFarFo6Oracle;')) fail('switch name fo6oracle');
const cu = rd('mods/ts3fixes/src/CloudedCatchUp.cs');
const at = (s: string) => { const i = cu.indexOf(s); if (i < 0) fail('missing in CloudedCatchUp.cs: ' + s); return i; };
const hh = at('if (lot.Household != null && lot.Household == Household.ActiveHousehold) { CeExempt(lot); return');
const unk = at('if (Household.ActiveHousehold == null) { CeExempt(lot); return');
const pre = at('Fo6Pre(job, mgr, now);');
const begin = at('CloudedCore.CatchUpBegin(job.St, snap);');
if (!(unk < pre && hh < pre && pre < begin)) fail('Fo6Pre must sit after the household / unknown-scope exits and before the replay');
const end = at('static string CxEnd(CxJob j)');
const post = at('Fo6Post(j);');
if (post < end) fail('Fo6Post must run in CxEnd (after the replay)');
const rt = rd('mods/ts3fixes/src/FarFo6Oracle.cs');
for (const w of ['RemoveAlarm', 'UpdateAlarmTime', 'AddAlarm', '.Destroy(', 'FadeOut', 'IsDirty =', 'Quality =', 'TrashPileAge =', 'ForceSpoil'])
  if (rt.includes(w)) fail('runtime oracle must only read: found ' + w);
if (!rt.includes('if (GcHeldByPlayer(owner)) { refused++; continue; }')) fail('player-held objects skipped');
if (rd('mods/ts3fixes/src/FarFo6OracleCore.cs').includes('HouseholdToo') || rt.includes('HouseholdToo')) fail('HouseholdToo must stay unread');
console.log('wiring: switch off, XML, hook after scope exits and before replay, post in CxEnd, read-only, player-held skipped');

// 3. mutants: each must make the unit cases fail
const core = readFileSync(corePath, 'utf8');
const mutants: [string, string, string][] = [
  ['equal hides diffs', 'if (ours == far) return null;', 'return null;'],
  ['diff sign', '" diff=" + (ours - far)', '" diff=" + (far - ours)'],
  ['food stage dropped', 'return f.Stage; }', 'return 0; }'],
  ['dish never dirty', 'return d.Dirty ? 1 : 0;', 'return 0;'],
  ['trash age off by one', 'return t.Age; }', 'return t.Age + 1; }'],
  ['litter checked', 't == null || t.Litter', 't == null'],
  ['trace not restored', 'finally { FarObjClasses.Hash = h; FarObjClasses.Edges = e; }', 'finally { }'],
  ['dish unchecked', '|| cls == FarObjClasses.CDish ||', '||'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) fail('mutant anchor missing: ' + name);
  const p = join(out, 'fo6oracle-mut.cs');
  writeFileSync(p, core.replace(from, to));
  const mexe = join(out, 'fo6oracle-mut.exe');
  build(p, mexe, 'ignore');
  let survived = true;
  try { execFileSync(mexe, [], { stdio: 'ignore' }); } catch { survived = false; }
  if (survived) fail('mutant survived: ' + name);
  killed++;
}
console.log(`mutants: ${killed}/${mutants.length} killed`);
console.log('fo6oracle selftest PASS');
