// Offline self-check of the far-rh L1 completion (mods/ts3fixes/src/FarCareerL1Core.cs + FarCareerL1.cs, docs/406 §9.6).
// Windows (.NET Framework csc).
//   node tools/selftest/farrhl1/run.ts            rules (FarRhL1Test.cs) + game-side source shape
//   node tools/selftest/farrhl1/run.ts --mutate   each mutation of the core must make the rules FAIL (prints survivors)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const OUT = join(ROOT, 'build', 'selftest');
mkdirSync(OUT, { recursive: true });
const nl = (t: string) => t.replace(/\r\n/g, '\n');
const core = nl(readFileSync(join(SRC, 'FarCareerL1Core.cs'), 'utf8'));

function run(src: string, tag: string): boolean {
  const c = join(OUT, `farrhl1-core${tag}.cs`), exe = join(OUT, `farrhl1-test${tag}.exe`);
  writeFileSync(c, src);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
    join(import.meta.dirname, 'FarRhL1Test.cs'), c, join(SRC, 'FarCareerCore.cs')], { stdio: tag ? 'ignore' : 'inherit' });
  return testPasses(exe, tag, 60000);   // a compile error, start failure, crash or hang throws: never a kill (tools/selftest/mutant.ts)
}

// mutants: each one alone must make FarRhL1Test fail
const MUT: [string, string, string][] = [
  ['player stripped', 'bool carpool)\n        {\n            if (playerOrUnknown) return 0;\n', 'bool carpool)\n        {\n'],   // StripMask; RepairMask has the same line
  ['player repaired', 'int demotionTimers)\n        {\n            if (playerOrUnknown) return 0;\n', 'int demotionTimers)\n        {\n'],
  ['game days not recorded', 'if (gameDayArmed) m |= KGameDay;', ''],
  ['demotion not recorded', 'if (demotionArmed) m |= KDemotion;', ''],
  ['carpool not recorded', 'if (carpool) m |= KCarpool;', ''],
  ['game days re-armed when armed (double)', 'winLoss && !endArmed && hasSim', 'winLoss && hasSim'],
  ['game days without a Sim', 'winLoss && !endArmed && hasSim', 'winLoss && !endArmed'],
  ['game days without win-loss', '(mask & KGameDay) != 0 && winLoss && !endArmed', '(mask & KGameDay) != 0 && !endArmed'],   // GameDayRearm; SaveMask has the same test
  ['save: game days without win-loss', '(mask & KGameDay) != 0 && winLoss && !gameDayArmed', '(mask & KGameDay) != 0 && !gameDayArmed'],
  ['game days not stripped re-armed', 'return (mask & KGameDay) != 0 && winLoss', 'return winLoss'],
  ['demotion after a level change', 'return (mask & KDemotion) != 0 && imminentNow;', 'return (mask & KDemotion) != 0;'],
  ['demotion not stripped re-armed', 'return (mask & KDemotion) != 0 && imminentNow;', 'return imminentNow;'],
  ['carpool second', 'enabled && pickUpNone;', 'enabled;'],
  ['carpool disabled', 'levelHasCarpool && enabled', 'levelHasCarpool'],
  ['carpool level none', '(mask & KCarpool) != 0 && levelHasCarpool', '(mask & KCarpool) != 0'],
  ['carpool not stripped', 'return (mask & KCarpool) != 0 && levelHasCarpool', 'return levelHasCarpool'],
  ['go-to-work at exactly 2 h', 'h >= 2.0', 'h > 2.0'],
  ['go-to-work at start', 'if (h <= 0.0 ||', 'if (h < 0.0 ||'],
  ['go-to-work window 3 h', 'h >= 2.0', 'h >= 3.0'],
  ['go-to-work without a Sim', 'if (!hasSim || atWork', 'if (atWork'],
  ['go-to-work at work', 'if (!hasSim || atWork) return false;', 'if (!hasSim) return false;'],
  ['go-to-work ignores the day', 'return FarCareerCore.WorksOn(daysMask, day);', 'return true;'],
  ['go-to-work uses today for a night start', '+ (hod + h >= 24.0 ? 1 : 0)', ''],
  ['rearm allows a double', 'if (maxPerKind > 1) return false;', ''],
  ['rearm game days unchecked', 'if (wantGameDay && gameDayN != 5) return false;', ''],
  ['rearm demotion unchecked', 'if (wantDemotion && demotionN != 1) return false;', ''],
  ['rearm wants game days without a Sim', '(mask & KGameDay) != 0 && hasSim && winLoss', '(mask & KGameDay) != 0 && winLoss'],
  ['rearm wants demotion after a level change', '(mask & KDemotion) != 0 && imminent;', '(mask & KDemotion) != 0;'],
  ['demotion left ignores far time', 'double left = leftAtDetachH - (nowAbsH - detachAbsH);', 'double left = leftAtDetachH;'],
  ['demotion left floor 0', 'DemotionMinH = 1.0;', 'DemotionMinH = 0.0;'],
  ['demotion left no floor', 'return left < DemotionMinH ? DemotionMinH : left;', 'return left;'],
  ['demotion left restarts at 48 h', 'return left < DemotionMinH ? DemotionMinH : left;', 'return 48.0;'],
  ['demotion left adds far time', 'leftAtDetachH - (nowAbsH - detachAbsH)', 'leftAtDetachH + (nowAbsH - detachAbsH)'],
  ['gamepush when over', 'hod >= startH + lenH) return false;', 'hod >= startH + lenH + 24.0) return false;'],
  ['gamepush before the hour-before', 'hod < startH - 1.0 ||', 'hod < startH - 7.0 ||'],
  ['gamepush not on a game day', 'return FarCareerCore.WorksOn(gameDaysMask, (long)Math.Floor(nowAbsH / 24.0));', 'return true;'],
  ['gamepush not stripped', '(mask & KGameDay) == 0 || !hasSim) return false;', '!hasSim) return false;'],
  ['gamepush without a Sim', '(mask & KGameDay) == 0 || !hasSim) return false;', '(mask & KGameDay) == 0) return false;'],
  ['gamepush start one hour late', 'hod < startH - 1.0 ||', 'hod < startH ||'],
  ['gamepush midnight window', 'if (startH < 1f || startH + lenH > 24f) return false;', ''],
  ['mask name order', 's += "+gameday";', 's += "+gd";'],
];

function sL1GdOrder(g: string): boolean { return /kL1GdM = \{ "GameDayEarlyWarningBeforeStartAlarmHandler", "GameDayHourBeforeStartAlarmHandler"/.test(g); }
// game side: pinned by text (the game DLLs are not loadable here)
function shape(): [string, boolean][] {
  const g = readFileSync(join(SRC, 'FarCareerL1.cs'), 'utf8'), fc = readFileSync(join(SRC, 'FarCareer.cs'), 'utf8');
  const fx = readFileSync(join(SRC, 'Fixes.cs'), 'utf8'), inst = readFileSync(join(SRC, 'Instantiator.cs'), 'latin1');
  const reg = readFileSync(join(ROOT, 'docs', 'registry.md'), 'utf8');
  return [
    ['switch farrhl1 default ON (clouding fold, kill switch kept) and read', /\[Tunable\] public static bool kFarRhL1 = true;/.test(inst) && /case "farrhl1": return Instantiator\.kFarRhL1;/.test(fx)],
    ['strip reuses the step detach (one call, after its work-day strip)', (fc.match(/FcL1Strip\(id, d, c\);/g) ?? []).length === 1
      && fc.indexOf('FcL1Strip(id, d, c);') > fc.indexOf('f.SetValue(c, AlarmHandle.kInvalidHandle);')],
    ['re-arm reuses the step reattach (after OnSetupWorkDayAlarms), job-gone path forgets', /sFcSetupM\.Invoke\(c, new object\[\] \{ false \}\);\s*else FcHCount\(FcKept\);\s*\}\s*\}\s*finally \{ FcL1Rearm\(id, d, c, armed\); \}/.test(fc) && /FcL1Rearm\(id, d, c, false\);/.test(fc)],
    ['reset with the step', /FcL1Reset\(\);/.test(fc)],
    ['strip gated by the switch, re-arm is not (restores what was stripped)', /static void FcL1Strip[^]{0,120}if \(!L1On\(\)\) return;/.test(g) && !/static void FcL1Rearm[^]{0,200}L1On\(\)\) return/.test(g)],
    ['household rule: shared predicate FcPlayer + active household = must-be-0', /if \(FcPlayer\(d\) \|\| \(d\.Household != null && d\.Household == Household\.ActiveHousehold\)\) \{ L1Count\(L1Must0, 1\); return; \}/.test(g)],
    ['no L2: CareerLoc, Workers, locations never written', !/CareerLoc\s*=|mCareerLoc|Workers\.|\.Locations|RabbitHole/.test(g.replace(/\/\/.*$/gm, ''))],
    ['carpool through EA public RemoveCarpool / ScheduleCarpool', /c\.RemoveCarpool\(\);/.test(g) && /c\.ScheduleCarpool\(false\);/.test(g)],
    ['demotion: remove old handle, then EA AddDemotionAlarm', /RemoveAlarm\(\(AlarmHandle\)sL1DemH\.GetValue\(c\)\);\s*sL1AddDem\.Invoke\(c, null\)/.test(g)],
    ['game days: old handles removed first, AlwaysPersisted like EA', /static void L1ArmGameDays[^]{0,200}g\.RemoveAlarm\(/.test(g) && /AlarmType\.AlwaysPersisted, ps\.OwnerDescription/.test(g)],
    ['go-to-work: old one-shot removed, then EA two-hours-before handler', /L1RemoveByCallback\(c, sL1GoToWorkH\.Name\);\s*(?:\/\/[^\n]*\s*)?\(\(L1HandlerFn\)Bind\(typeof\(L1HandlerFn\), c, BodyOn\(c\.GetType\(\), sL1TwoHour\)\)\)\(\);/.test(g)],
    ['five game-day handles and handlers', /"mGameDayEarlyWarningBeforeStartHandle", "mGameDayHourBeforeStartHandle", "mGameDayEndHandle", "mGameDayStartHandle", "mGameDayHourAfterStartHandle"/.test(g)
      && /sL1Gd\[2\]/.test(g)],
    ['demotion: saved left at detach, re-armed cut to what is left', /sFcL1Dem\[id\] = new double\[\] \{ AlarmManager\.Global\.GetTimeLeft\(/.test(g) && /sL1AddDem\.Invoke\(c, null\);[^]{0,300}SetNewAlarmTime\([^]{0,80}L1\.DemotionLeftH\(dem0\[0\], dem0\[1\], FcNowH\(\)\)/.test(g) && /FcL1Reset\(\) \{ sFcL1\.Clear\(\); sFcL1Dem\.Clear\(\);|static void FcL1Reset\(\) \{ sFcL1\.Clear\(\); sFcL1Dem\.Clear\(\);/.test(g)],
    ['game-day push: EA hour-before handler after the re-arm, rule-gated', /L1ArmGameDays\(ps\);[^]{0,300}L1\.GameDayPushDue\(m, FcNowH\(\)[^]{0,200}sL1GdM\[1\]\.Invoke\(ps, null\)/.test(g) && sL1GdOrder(g)],
    ['strip: record before the first removal', /if \(m != 0\) sFcL1\[id\] = sFcL1\.TryGetValue\(id, out had\) \? m \| had : m;[^]*?if \(gd\)\s*for \(/.test(g) && (g.match(/sFcL1\[id\] = /g) ?? []).length === 1],
    ['save write goes through the put-back, repair before the first detach and at a creation', /delegate \{ return FcL1SaveWrite\(ea\); \}/.test(readFileSync(join(SRC, 'CloudedSaveBarrier.cs'), 'utf8'))
      && /FcL1LoadRepair\(\);[^\n]*\s*UdTick\(\);/.test(readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8')) && /FcOnCreation\(s\.SimDescription\);[^\n]*\s*FcL1Repair\(s\.SimDescription\);/.test(readFileSync(join(SRC, 'CloudedRhGate.cs'), 'utf8'))],
    ['no save path of ours', !/SaveGame|Persistable|ISaveable/.test(g)],
    ['counters 6490-6497 in registry', /kL1 = 6490/.test(g) && /kL1N = 8/.test(g) && /\| 6490-6497 \|/.test(reg)],
  ];
}

const args = process.argv.slice(2);
if (args.includes('--mutate')) {
  const survivors: string[] = [];
  for (const [i, [name, a, b]] of MUT.entries()) {
    if (!isKilled(name, () => run(once(core, a, b), `-m${i}`))) survivors.push(name);
  }
  console.log(`farrhl1 mutation: ${MUT.length - survivors.length}/${MUT.length} killed` + (survivors.length ? '; SURVIVED: ' + survivors.join(', ') : ''));
  process.exit(survivors.length ? 1 : 0);
}
let bad = 0;
const sh = shape();
for (const [name, ok] of sh) if (!ok) { bad++; console.log('FAIL shape: ' + name); }
console.log(`farrhl1 shape: ${sh.length - bad}/${sh.length}`);
if (!run(core, '')) bad++;
process.exit(bad ? 1 : 0);
