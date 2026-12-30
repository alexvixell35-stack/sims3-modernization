// Offline self-check of clouded lever 3, the world-type rules (mods/ts3fixes/src/CloudedWorldTypesCore.cs, docs/370 §45, §46).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedworldtypes/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'CloudedWorldTypesTest.cs');
const exe = join(out, 'cloudedworldtypes-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, join(SRC, 'CloudedWorldTypesCore.cs')], { windowsHide: true, stdio: 'inherit' });
execFileSync(exe, [], { windowsHide: true, stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here): mark, live scan, pin, replay and the switch
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const born = readFileSync(join(SRC, 'CloudedBorn.cs'), 'utf8'), cen = readFileSync(join(SRC, 'CloudedCensus.cs'), 'utf8');
const glue = readFileSync(join(SRC, 'CloudedWorldTypes.cs'), 'utf8'), inst = readFileSync(join(SRC, 'Instantiator.cs'), 'utf8');
if (!inst.includes('[Tunable] public static bool kCloudedWorldTypes = true;')) fail('kCloudedWorldTypes must exist, default on');
if (!glue.includes('ShortcutOn("cloudedborn") && Instantiator.kCloudedWorldTypes')) fail('lever must need cloudedborn');
if (!born.includes('bool spawnerQuiet = CwtSpawnerQuiet(future);')) fail('mark spawner rule not from CloudedWorldTypes');
if (!(born.indexOf('CwtMarkStart(future);') >= 0 && born.indexOf('CwtMarkStart(future);') < born.indexOf('CwtFutureRefuses(future, lot)'))) fail('mark must read the cause-effect dirty flag before the lot loop');
if (!born.includes('Patch(typeof(Lot), "MoveOut", new Type[] { typeof(Household) }, typeof(CbLotHook), "MoveOutHook", "MoveOutOrig");') || !born.includes('CbFirst((Lot)(object)this, "move-out");')) fail('Lot.MoveOut must page a born lot in first');
if (!glue.includes('Patch(typeof(FutureDescendantService), "BuildAvailableLotLists", null, typeof(CwtHook), "PickHook", "PickOrig")')) fail('descendant pick hook missing');
const pick = glue.slice(glue.indexOf('public void PickHook()'), glue.indexOf('public void PickOrig()'));
if (!pick.includes('lot.Household.IsFutureDescendantHousehold') || !pick.includes('ResidentialLotSubType.kResidentialUndefined') || !pick.includes('lot.UpdateCachedCost();') || !pick.includes('CbIndex(lot.LotId) >= 0')) fail('pick copy must keep EA filters and read live lots live');
if (!glue.includes('cc.SetValue(sd, keep);')) fail('mark must restore the cached cost it computed');
if (!born.includes('CldFacts(f, lot, null, active, cam, sims, refs, refsKnown, CwtFutureRefuses(future, lot))')) fail('mark rule 12 not per lot');
if (!born.includes('CloudedWorldTypes.FutureRefuses(future, CwtOn(), sCwtHooked, lot.IsResidentialLot, CwtLivePickServed(lot.LotId))')) fail('live scan rule 12 must read the row record (would page every future lot in)');
if (!born.includes('uint rowExt = CwtRow(future, lot.LotId)') || !born.includes('if (rowExt != 0) CloudedIc.MarkExt(Lo(lot.LotId), Hi(lot.LotId), rowExt);')) fail('mark row ext word must carry the lever bits (pick record, spawner, docs/370 §55)');
if (!glue.includes('static uint CwtRowOf(ulong id) { return CloudedIc.Expect(Lo(id), Hi(id), 5); }')) fail('lever bits must be read from the ext word (docs/370 §55)');
if (!(glue.indexOf('PassPageIn(pass != 0') < glue.lastIndexOf('sCwtBornAtPass.Clear();'))) fail('spawner lots page in before the born set is taken');
if (!pick.includes('CloudedWorldTypes.RowPick(row)') || pick.includes('sCwtPick.')) fail('pick must serve the persisted row, not mark-session memory');
if (!born.includes('CbWorldStartReplay(lot, k.Flags); CwtReplay(lot);')) fail('arrival-pass replay must follow the world-start replay');
if (!born.includes('ApplyCloudedWorldTypes();')) fail('hook not applied');
if (!cen.includes('string cwt = CwtPin(g);')) fail('mark pin must ask CwtPin first');
const hook = glue.slice(glue.indexOf('public void PassHook()'));
if (!(hook.indexOf('WorldStateDirty') < hook.indexOf('PassOrig();'))) fail('dirty flag must be read before EA clears it');
if (!(hook.indexOf('sCwtBornAtPass[') < hook.indexOf('PassOrig();'))) fail('born set must be taken before the pass');
const rep = glue.slice(glue.indexOf('static void CwtReplay('), glue.indexOf('public class CwtHook'));
if (!(rep.indexOf('"meteor"') < rep.indexOf('lot.CleanUpForMoving()'))) fail('replay order: meteor dispose before CleanUpForMoving (EA order)');
if (!rep.includes('m.LotCurrent == lot') || !rep.includes('r.LotCurrent == lot') || !rep.includes('!r.Collected')) fail('replay must stay on the paged lot, uncollected rocks only');

// mutations: each must turn the selftest red
const core = readFileSync(join(SRC, 'CloudedWorldTypesCore.cs'), 'utf8');
const mutants: [string, string, string][] = [
  ['residential lifted without the pick hook', 'return !FutureOn(future, on, hooked) || (residential && !pickServed);', 'return !FutureOn(future, on, hooked);'],
  ['residential kept with the pick hook', '(residential && !pickServed)', 'residential'],
  ['statue lifted', 'return futureOn && timeStatue ? kPinTimeStatue : null;', 'return null;'],
  ['row cost range unchecked', 'if (!recorded || cost < 0 || cost > kRowCostMax) return r;', 'if (!recorded) return r;'],
  ['row drops not-empty', '(notEmpty ? kRowNotEmpty : 0u)', '0u'],
  ['dirty pass leaves spawner lots born', '|| (row & kRowCeSpawner) != 0);', ');'],
  ['dirty pass trusts old rows', '(row == ~0u || (row & kRowCwt) == 0 ||', '('],
  ['clean pass pages in', 'return dirty && (row', 'return (row'],
  ['bucket off by one', 'if (cost < thr[idx[2]]) return 1;', 'if (cost <= thr[idx[2]]) return 1;'],
  ['vacation quiet', 'return !vacation && !warnings &&', 'return !warnings &&'],
  ['future quiet without lever', '(!future || FutureOn(future, on, hooked))', 'true'],
  
  ['replay ignores page-in before pass', 'if (!bornAtPass || pass < 1) return 0;', 'if (pass < 1) return 0;'],
  ['dystopia disposes meteors', 'return pass == 1 ? kReplayClean | kReplayMeteor : kReplayClean;', 'return kReplayClean | kReplayMeteor;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) fail('mutant anchor missing: ' + name);
  const mf = join(out, 'CloudedWorldTypesCore.mutant.cs'), me = join(out, 'cloudedworldtypes-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf], { windowsHide: true, stdio: 'ignore' });
    return testPasses(me, name, 120_000);
  })) killed++;
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
