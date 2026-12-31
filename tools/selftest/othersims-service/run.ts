// docs/12392 section 4: service Sims on duty, every hold condition. Windows (.NET Framework csc).
//   node tools/selftest/othersims-service/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsServiceCore.cs'), game = rd('CloudedOtherSimsService.cs');
const rules = (text: string, tag: string): 'ok' | 'fail' | 'no build' => {
  const c = join(out, `othersims-service-core${tag}.cs`), exe = join(out, `othersims-service-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  try { execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'ServiceTest.cs'), c], { stdio }); } catch { return 'no build'; }
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return 'ok'; } catch { return 'fail'; } // selftest-pure-ok: a hang limit only
};
// the game side: the reads behind each condition; a line that must be there
const WIRE = [
  '? OtherServiceCore.kFirefighter : OtherServiceCore.kOther;', // an unknown service type holds
  'if (OsServiceAsk(s, lot).Act != OtherSimsCore.kLeave) return false;',
  'FindServiceSituationInvolving(s).SetToLeave();',
  'if (f.Kind == OtherServiceCore.kOther) return f;',
  'f.Body = ss.Worker == s && !s.HasBeenDestroyed && s.Motives != null',
  'f.Npc = s.Household != null && s.Household == Household.NpcHousehold;',
  'f.Alive = s.SimDescription.DeathStyle == SimDescription.DeathType.None;',
  'f.Here = ss.Lot == lot && s.LotCurrent == lot;',
  'f.Socializing = ss.IsSocializing;',
  'f.Leaving = OsServiceLeaving(ss);',
  'f.PlayerLot = h != null && (Household.ActiveHousehold == null || h == Household.ActiveHousehold);',
  'f.Scenario = lot.MoveInScenario != null;',
  'f.Requested = v.IsServiceRequested(lot);',
  'f.Workers = v.NumSimsAssignedToLot(lot);',
  'c.SimDescription.ChildOrBelow)) { f.ChildHere = true;',
  'lot.FireManager.FireCount > 0 || FirefighterSituation.DoesFireExistOnLot(lot);',
  'i.HasBeenRequestedOnce && !i.FirefightersActiveOnLot.Contains(s));',
  'f.BoxGone = p != null && !p.DeliveredPizza',
];
const wired = (g: string) => WIRE.every(w => g.includes(w)) && !/\bEndService\(|MakeSimGoHome\(|is (Maid|Butler)Situation\b|RcQueue|RcBegin/.test(g);
// The direct SetToLeave calls can sleep. No save writes those frames only because every way to them starts in CbTask, a plain
// Task (docs/handoff/follow-up-fold-step2-1225.md: Gameplay OneShotFunction is the one task whose stack is saved). A second
// caller could root on a Sim: then run SetToLeave as CloudedResortStaff RsfEndShift does.
const all = readdirSync(SRC).filter(f => f.endsWith('.cs')).map(f => [f, rd(f).replace(/\/\/.*$/gm, '')] as const);
const callers = (name: string, src = all) => src.flatMap(([f, t]) => t.split('\n')
  .filter(l => new RegExp('\\b' + name + '\\(').test(l) && !new RegExp('static [\\w<>]+ ' + name + '\\(').test(l)).map(() => f)).join();
const ROOTS = [['CbStep', 'CloudedBorn.cs'], ['OsStep', 'CloudedBorn.cs'], ['OsPass', 'CloudedOtherSims.cs'], ['OsLeave', 'CloudedOtherSims.cs'],
  ['OsServiceLeave', 'CloudedOtherSims.cs'], ['OsHeldLeave', 'CloudedOtherSimsService.cs']];
const rooted = (src = all) => ROOTS.every(([n, f]) => callers(n, src) === f) && src.some(([, t]) => /\bclass CbTask : Task\b/.test(t));
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
check('rules', rules(core, '') === 'ok');
check('game side reads', wired(game));
check('exits start in the plain task only', rooted());
if (process.argv.includes('--mutate')) {
  let n = 0;
  const lines = core.split('\n');
  lines.forEach((l, i) => {
    if (!/^ {12}if \(.*\) return "/.test(l)) return;
    n++; check('SURVIVED without: ' + l.trim(), rules(lines.filter((_, k) => k !== i).join('\n'), '-m') === 'fail');
  });
  for (const [a, b] of [['f.Requested && f.Kind != kMaid', 'f.Requested'], ['f.Kind == kMaid && f.Workers', 'f.Workers'], ['f.Kind == kBabysitter && ', ''],
    ['f.Kind == kFirefighter && f.Fire)', 'f.Fire)'], ['f.Kind == kFirefighter && f.FireAsked', 'f.FireAsked'], ['f.Kind == kPizza && ', '']]) {
    check('mutation text is there: ' + a, core.includes(a)); n++;
    check('SURVIVED: ' + a, rules(core.replace(a, b), '-m') === 'fail');
  }
  for (const w of WIRE) { n++; check('SURVIVED wire: ' + w, !wired(game.replace(w, ''))); }
  n++; check('SURVIVED unknown type as maid', !wired(game.replace('? OtherServiceCore.kFirefighter : OtherServiceCore.kOther;', '? OtherServiceCore.kFirefighter : OtherServiceCore.kMaid;')));
  n++; check('SURVIVED unknown type goes', rules(core.replace('f.Kind <= kOther || ', ''), '-m') === 'fail');
  n++; check('SURVIVED EndService', !wired(game.replace('.SetToLeave();', '.EndService();')));
  n++; check('SURVIVED second way to the exit', !rooted([...all, ['X.cs', 'OsServiceLeave(s, lot);']]));
  console.log(`othersims-service mutations: ${n} tried`);
}
console.log(bad ? `othersims-service: ${bad} FAIL` : 'othersims-service ok');
process.exit(bad ? 1 : 0);
