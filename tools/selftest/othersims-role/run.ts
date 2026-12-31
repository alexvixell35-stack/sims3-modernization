// docs/12392 package R: role Sims, deer, raccoon. Windows (.NET Framework csc).
//   node tools/selftest/othersims-role/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), SRC = join(ROOT, 'mods', 'ts3fixes', 'src'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n');
const core = rd('CloudedOtherSimsRoleCore.cs'), game = rd('CloudedOtherSimsRole.cs');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-role-core${tag}.cs`), exe = join(out, `othersims-role${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'RoleTest.cs'), c], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
// game side: [name, text that must be there]; each one is also its own mutant (text removed)
const need: [string, string][] = [
  ['genie holds', 'if (type == OtherSimsCore.kGenie) return OsHold('],
  ['no role holds', 'if (role == null) return OsHold('],
  ['tourist holds', 'role.Type != Role.RoleType.Tourist'],
  ['pianist holds', 'role.Type != Role.RoleType.Pianist'],
  ['time traveler holds', 'role.Type != Role.RoleType.TimeTraveler'],
  ['own hours of the giver', 'inHours = inHours || SimClock.IsTimeBetweenTimes(a, b);'],
  ['pending start holds', 'role.IsActive || role.IsTryingToStartRole'],
  ['giver in world', 'giver == null || giver.InWorld'],
  ['age', 'OsAgesOut(d, data)'],
  ['items hold', '!OsOnlyInitialItems(s)'],
  ['birthday queued or running', 'if (q is AgeUp) return true;'],
  ['birthday situation', 'return Ft4AgeUpNamed(s.SimDescription);'],
  ['staff asks for a birthday', 'ScPlayerBusy(s), OsBirthday(s));'],
  ['animal asks for a birthday', 'role.IsActive, ScPlayerBusy(s), OsBirthday(s))'],
  ['count rule asked', 'return OtherSimsRoleCore.GivenAgain(kinds, OtherSimsRoleCore.Given(OsItemFacts(s, journal != null)));'],
  ['no inventory holds', 'if (s.Inventory == null) return false;'],
  ['unread inventory holds', 'if (all == null || all.Count == 0) return false;'],
  ['only the present journal', 'journal != null && j.Data == journal'],
  ['asked again at the exit', 'if (OsRoleAsk(s, lot, type).Act != OtherSimsCore.kLeave) return false;'],
  ['only an animal loses its role', 'if (animal != null) { animal.RemoveSimFromRole(); sOsAnimalsOut++; return true; }'],
  ['the reason names the role', '"role " + role.Type + ": " + no'],
  ['no swap while the switch is off', 'static void ApplyOtherSimsRole()\n        {\n            if (!Instantiator.kCloudedOtherSims) return;'],
  ['both hooks needed', 'sOsRoleHooked = sCbNpcPickHooked && score && visit && sOsRoleSim != null && sOsRoleShot != null;'],
  ['body on a loaded lot', 'OsRoleAsks() ? CbHooks.NpcPickOrig(OsLotIn) : null'],
  ['no animal to a clouded lot', 'lot != null && !OsAnimalHeld(this) && OsLotOut(lot) ? 0f : ScoreOrig(lot)'],
  ['loaded means not out', 'static bool OsLotIn(Lot l) { return !OsLotOut(l); }'],
  ['role pick off with the switch, null predicate only', 'if (!Instantiator.kCloudedOtherSims || predicate != null || CbCount() <= 0) return null;'],
  ['the start of this task only', '.ObjectId.Value != me.Value) continue;'],
  ['only a Sim this rule sent out', 'sOsStaffOut.Remove(d.SimDescriptionId)'],
  ['staff is noted at the exit', 'sOsStaffOut.Add(id);'],
  ['animal is noted at the exit', 'sOsAnimalsOut++;'],
  ['animal refill in the role task only', 'sOsAnimalsOut > 0 && Simulator.GetTask(me) is RoleManagerTask'],
  ['player and unknown keep EA\'s start', 'd.Household != null && d.Household != Household.ActiveHousehold'],
  ['no visit to a clouded lot when every weight is 0', 'pick != null && !OsAnimalHeld(this) && OsLotOut(pick) ? null : pick'],
];
const other: [string, string, string][] = [
  ['the pick asks the role rule before it pages in', 'CloudedBorn.cs', 'if (loaded != null) return loaded;\n                try { CbPageAll("npc move-in pick"'],
  ['no wild horse to a clouded lot', 'EpBatch4bLogic.cs', 'if (Instantiator.kCloudedOtherSims && OsLotOut(lot)) continue;'],
];
const code = (t: string) => t.replace(/\/\/.*$/gm, '');
const wrong = (t: string) => need.filter(([, x]) => !t.includes(x)).map(([n]) => n)
  .concat(code(t).split('RemoveSimFromRole(').length === 2 ? [] : ['one RemoveSimFromRole call'], /DsNote|UdFade\(/.test(code(t)) ? ['no note of our return'] : [])
  .concat(/typeof\(Role\), "/.test(code(t)) ? ['Role.StartRole and its sleeping callees stay unhooked'] : []);
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
check('rules', rules(core, ''));
for (const n of wrong(game)) check(n, false);
for (const [n, f, x] of other) check(n, rd(f).includes(x));
if (process.argv.includes('--mutate')) {
  const L = core.split('\n'), at = L.map((l, i) => ({ l, i })).filter(x => /^ {12,16}if \(/.test(x.l));
  for (const { l, i } of at) check('SURVIVED without: ' + l.trim(), !rules(L.filter((_, k) => k !== i).join('\n'), '-m'));
  // start items: each grant condition of Given() forced true (the count forced high), one at a time
  let conds = 0;
  L.forEach((l, i) => {
    if (!/^ {12}a\[k/.test(l)) return;
    for (const m of l.matchAll(/!?f\.\w+/g)) {
      const to = m[0] === 'f.FruitCount' ? '99' : 'true';
      conds++;
      check('SURVIVED condition: ' + m[0] + ' in ' + l.trim(), !rules(L.map((x, k) => k === i ? x.slice(0, m.index) + to + x.slice(m.index! + m[0].length) : x).join('\n'), '-m'));
    }
  });
  for (const [n, x] of need) check('SURVIVED without: ' + n, wrong(game.replace(x, '')).length > 0);
  check('SURVIVED: staff loses the role', wrong(game.replace('s.SetObjectToReset();', 'role.RemoveSimFromRole();')).length > 0);
  check('SURVIVED: StartRole hooked', wrong(game + 'Patch(typeof(Role), "StartRole"').length > 0);
  console.log(`othersims-role mutations: ${at.length} rules, ${conds} item conditions, ${need.length + 2} text`);
}
console.log(bad ? `othersims-role: ${bad} FAIL` : 'othersims-role ok');
process.exit(bad ? 1 : 0);
