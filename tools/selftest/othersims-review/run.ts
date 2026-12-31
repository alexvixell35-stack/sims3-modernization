// Review fixes of the other-Sims lanes (switch off does nothing, held types, hold list spelling). Source checks only.
//   node tools/selftest/othersims-review/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const rd = (...f: string[]) => readFileSync(join(ROOT, ...f), 'utf8').replace(/\r\n/g, '\n');
const src = (f: string) => rd('mods', 'ts3fixes', 'src', f);
// EA's enum Sims3.Gameplay.Services.ServiceType, read from the 1.67 and 1.69 metadata (names only; 1.69 lacks none used here)
const SERVICE = ('None,Maid,PizzaDelivery,Babysitter,Repairman,Burglar,FakeMetaAutonomy,NewspaperDelivery,MailCarrier,GrimReaper,Police,Repoman,Firefighter,' +
  'SocialWorkerChildProtection,SocialWorkerAdoption,Magician,ScienceGeek,TutorialNpcFisherman,TutorialNpcBugCollector,TutorialNpcSeedCollector,TutorialNpcGemCollector,' +
  'Butler,Bartender,Dancer,SocialWorkerPetPutUp,SocialWorkerPetAdoption,SingAGram,Singer,PerformanceArtist,DJ,UniversityMascot,Resortworker,ResortMaintenanceLow,' +
  'ResortMaintenanceMedium,ResortMaintenanceHigh,ResortworkerBar,TimeTraveler,ChildCareServices,CleaningServices').toLowerCase().split(',');
// HeldBy ignores case
const unknown = (t: string): string[] => {
  const list = /kCloudedOtherSimsHold(?: = | value=)"([^"]*)"/.exec(t)?.[1];
  if (list === undefined) return ['no hold list'];
  return list.split(',').map((p) => p.trim()).filter((p) => /^service\./i.test(p) && !SERVICE.includes(p.slice(8).toLowerCase()));
};
let bad = 0;
const check = (ok: boolean, what: string) => { if (!ok) { bad++; console.log(`FAIL ${what}`); } };
const mutate = process.argv.includes('--mutate');

for (const [name, text] of [['Instantiator.cs', src('Instantiator.cs')], ['build-fixes.ts', rd('tools', 'setup', 'build-fixes.ts')]]) {
  check(unknown(text).length === 0, `${name}: hold entries matching no ServiceType: ${unknown(text)}`);
  if (mutate) check(unknown(text.replace('service.Repoman', 'service.RepoMen')).length > 0, `mutant survived: ${name} misspelt hold entry`);
}

// file, line that must be there, what it was before
const rows: [string, string, string][] = [
  ['Butler', 'bool hasRow = st != RowState.Missing && (st != RowState.NotReady || Instantiator.kCloudedOtherSims);', 'bool hasRow = st != RowState.Missing;'],
  ['RoleHours', 'return Instantiator.kCloudedOtherSims && OtherSimsRoleHoursCore.Keep(', 'return OtherSimsRoleHoursCore.Keep('],
  ['Mummy', 'try { keys = RowKeys(kMuOwner); }\n            catch (Exception x) { DiagLine(', 'keys = RowKeys(kMuOwner);'],
  ['Role', 'lot != null && !OsAnimalHeld(this) && OsLotOut(lot) ? 0f', 'lot != null && OsLotOut(lot) ? 0f'],
  ['Role', 'pick != null && !OsAnimalHeld(this) && OsLotOut(pick) ? null', 'pick != null && OsLotOut(pick) ? null'],
  ['Role', 'HeldBack(role is Sims3.Gameplay.Roles.Deer ? OtherSimsCore.kDeer : OtherSimsCore.kRaccoon, Instantiator.kCloudedOtherSimsHold)', 'HeldBack(OtherSimsCore.kDeer, Instantiator.kCloudedOtherSimsHold)'],
];
for (const [file, now, before] of rows) {
  const text = src(`CloudedOtherSims${file}.cs`);
  check(text.includes(now), `${file}: ${now}`);
  if (mutate) check(!text.replace(now, before).includes(now), `mutant survived: ${file}: ${before}`);
}
console.log(bad ? `othersims-review: ${bad} FAIL` : 'othersims-review: ok');
process.exit(bad ? 1 : 0);
